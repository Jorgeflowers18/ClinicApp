using System.Net;
using System.Text;
using System.Text.Json.Nodes;
using ClinicApp.Api.Modules.Messaging;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ClinicApp.Api.Tests.Infrastructure;

/// <summary>Ayudas de las pruebas de WhatsApp y contingencia (MSG-03).</summary>
public static class WhatsAppKit
{
    public sealed record Booking(HttpClient Admin, JsonNode Patient, JsonNode Appointment, string Phone, string Email);

    /// <summary>Un celular distinto en cada llamada (<c>09XXXXXXXX</c>), para que las fallas a pedido no se crucen.</summary>
    public static string NewMobile() => $"09{TestData.Next() % 100_000_000:D8}";

    /// <summary><c>09XXXXXXXX</c> → <c>+5939XXXXXXXX</c>.</summary>
    public static string International(string mobile) => $"+593{mobile[1..]}";

    /// <summary>Paciente nuevo (con correo, salvo <paramref name="withEmail"/> = false) y una cita dentro de unos días.</summary>
    public static async Task<Booking> BookAsync(this ApiFactory api, string? phone = null, bool withEmail = true, int daysAhead = 20,
        DateOnly? date = null, string start = "09:00", string end = "09:30")
    {
        var admin = await api.As("admin");
        phone ??= NewMobile();
        var email = withEmail ? $"paciente{TestData.Next()}@correo.com" : "";
        var body = TestData.PatientBody(firstName: "Lucía", lastName: $"Vera {TestData.Next()}");
        body["phone"] = phone;
        body["email"] = email;
        var patient = await admin.PostJson("/api/patients", body, HttpStatusCode.Created);
        var appointment = await admin.PostJson("/api/appointments", new
        {
            patientId = patient.Str("id"), professionalId = (await admin.ProfessionalIdAsync()).ToString(), treatmentId = "", roomId = "",
            date = (date ?? TestData.TodayInClinic().AddDays(daysAhead)).Iso(), startTime = start, endTime = end, notes = "",
        }, HttpStatusCode.Created);
        return new Booking(admin, patient!, appointment!, phone, email);
    }

    public static async Task<List<OutboundMessage>> MessagesAsync(this ApiFactory api, Guid appointmentId)
    {
        await using var scope = api.Db();
        return await scope.Context.OutboundMessages.AsNoTracking()
            .Where(message => message.AppointmentId == appointmentId).OrderBy(message => message.CreatedAt).ToListAsync();
    }

    public static async Task<OutboundMessage> MessageAsync(this ApiFactory api, Guid id)
    {
        await using var scope = api.Db();
        return await scope.Context.OutboundMessages.AsNoTracking().SingleAsync(message => message.Id == id);
    }

    public static Task RunDispatcherAsync(this ApiFactory api) =>
        api.Services.GetRequiredService<MessageDispatcher>().RunOnceAsync(CancellationToken.None);

    /// <summary>Adelanta el próximo intento, para no esperar el minuto del reintento.</summary>
    public static async Task MakeDueAsync(this ApiFactory api, Guid id)
    {
        await using var scope = api.Db();
        await scope.Context.OutboundMessages.Where(message => message.Id == id)
            .ExecuteUpdateAsync(setters => setters.SetProperty(message => message.NextAttemptAt, DateTime.UtcNow.AddSeconds(-1)));
    }

    /// <summary>
    /// Deja aprobadas y activas las plantillas de WhatsApp de esos tipos, como si Meta las hubiera aprobado. Al
    /// terminar (<c>await using</c>) vuelven a como estaban.
    /// </summary>
    public static async Task<IAsyncDisposable> ApproveWhatsAppAsync(this ApiFactory api, params string[] types)
    {
        var restore = await api.SnapshotWhatsAppAsync();
        await using var scope = api.Db();
        await scope.Context.MessageTemplates.Where(template => template.Channel == MessageChannels.WhatsApp && types.Contains(template.Type))
            .ExecuteUpdateAsync(setters => setters
                .SetProperty(template => template.ProviderStatus, ProviderStatuses.Aprobada)
                .SetProperty(template => template.ProviderStatusReason, (string?)null)
                .SetProperty(template => template.Active, true));
        return restore;
    }

    /// <summary>Al terminar (<c>await using</c>), las plantillas de WhatsApp vuelven a como están ahora.</summary>
    public static async Task<IAsyncDisposable> SnapshotWhatsAppAsync(this ApiFactory api)
    {
        await using var scope = api.Db();
        var before = await scope.Context.MessageTemplates.AsNoTracking()
            .Where(template => template.Channel == MessageChannels.WhatsApp)
            .Select(template => new { template.Id, template.ProviderStatus, template.ProviderStatusReason, template.Active, template.Body })
            .ToListAsync();

        return new Restore(async () =>
        {
            await using var restore = api.Db();
            foreach (var template in before)
            {
                await restore.Context.MessageTemplates.Where(entry => entry.Id == template.Id)
                    .ExecuteUpdateAsync(setters => setters
                        .SetProperty(entry => entry.Active, template.Active)
                        .SetProperty(entry => entry.ProviderStatus, template.ProviderStatus)
                        .SetProperty(entry => entry.ProviderStatusReason, template.ProviderStatusReason)
                        .SetProperty(entry => entry.Body, template.Body));
            }
        });
    }

    private sealed class Restore(Func<Task> restore) : IAsyncDisposable
    {
        public async ValueTask DisposeAsync() => await restore();
    }

    /// <summary>Un evento de estado del webhook de Meta.</summary>
    public static JsonObject Status(string wamid, string status, DateTimeOffset? at = null, int? errorCode = null)
    {
        var entry = new JsonObject
        {
            ["id"] = wamid,
            ["status"] = status,
            ["timestamp"] = (at ?? DateTimeOffset.UtcNow).ToUnixTimeSeconds().ToString(),
            ["recipient_id"] = "593990000000",
        };
        if (errorCode is { } code)
            entry["errors"] = new JsonArray(new JsonObject { ["code"] = code, ["title"] = "Message undeliverable" });
        return entry;
    }

    /// <summary>El cuerpo de un webhook con esos estados (y, opcional, mensajes del paciente).</summary>
    public static JsonObject Webhook(IEnumerable<JsonObject> statuses, int incoming = 0) => new()
    {
        ["object"] = "whatsapp_business_account",
        ["entry"] = new JsonArray(new JsonObject
        {
            ["id"] = "222",
            ["changes"] = new JsonArray(new JsonObject
            {
                ["field"] = "messages",
                ["value"] = new JsonObject
                {
                    ["messaging_product"] = "whatsapp",
                    ["statuses"] = new JsonArray(statuses.Select(status => (JsonNode)status).ToArray()),
                    ["messages"] = new JsonArray(Enumerable.Range(0, incoming)
                        .Select(_ => (JsonNode)new JsonObject { ["from"] = "593990000000", ["type"] = "text", ["text"] = new JsonObject { ["body"] = "Gracias" } }).ToArray()),
                },
            }),
        }),
    };

    /// <summary>POST al webhook, firmado con el secreto de las pruebas (o con <paramref name="secret"/>).</summary>
    public static async Task<HttpResponseMessage> PostWebhookAsync(this ApiFactory api, JsonNode body, string? secret = null, string? key = null)
    {
        var bytes = Encoding.UTF8.GetBytes(body.ToJsonString());
        using var content = new ByteArrayContent(bytes);
        content.Headers.ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue("application/json");
        // MC-04 D3: con clave, el webhook de una clínica.
        using var request = new HttpRequestMessage(HttpMethod.Post, key is null ? "/api/messaging/webhooks/whatsapp" : $"/api/messaging/webhooks/whatsapp/{key}") { Content = content };
        request.Headers.Add(WhatsAppSignature.Header, WhatsAppSignature.Sign(bytes, secret ?? ApiFactory.WhatsAppAppSecret));
        return await api.Anonymous().SendAsync(request);
    }
}

using System.Net;
using System.Text.Json.Nodes;
using ClinicApp.Api.Modules.Messaging;
using ClinicApp.Api.Tests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ClinicApp.Api.Tests.Integration;

/// <summary>
/// MSG-02: las plantillas por tipo y canal (/api/messaging/templates), su catálogo de variables y cómo se usan al
/// enviar. Cada prueba que cambia una plantilla la deja como estaba.
/// </summary>
[Collection(ApiCollection.Name)]
public class MessageTemplatesTests(ApiFactory api)
{
    private const string Route = "/api/messaging/templates";

    private static string Url(Guid id) => $"{Route}/{id}";

    private Task RunAsync() => api.Services.GetRequiredService<MessageDispatcher>().RunOnceAsync(CancellationToken.None);

    private async Task<JsonNode> TemplateAsync(HttpClient client, Guid id) =>
        (await client.GetJson(Route))!["templates"]!.AsArray().Single(template => template.Str("id") == id.ToString())!;

    /// <summary>Cambia una plantilla y la devuelve a como estaba al terminar.</summary>
    private async Task WithTemplateAsync(Guid id, object change, Func<HttpClient, Task> test)
    {
        var admin = await api.As("admin");
        var original = await TemplateAsync(admin, id);
        await admin.PutJson(Url(id), change, HttpStatusCode.OK);
        try
        {
            await test(admin);
        }
        finally
        {
            await admin.PutJson(Url(id), new { subject = original.Str("subject"), body = original.Str("body"), active = true }, HttpStatusCode.OK);
        }
    }

    /// <summary>Un paciente nuevo con correo y una cita dentro de 20 días; devuelve los mensajes de esa cita.</summary>
    private async Task<(JsonNode Appointment, List<OutboundMessage> Messages)> BookAsync(HttpClient admin, string roomId = "")
    {
        var body = TestData.PatientBody(firstName: "Lucía", lastName: $"Vera {TestData.Next()}");
        body["email"] = $"paciente{TestData.Next()}@correo.com";
        var patient = await admin.PostJson("/api/patients", body, HttpStatusCode.Created);
        var appointment = await admin.PostJson("/api/appointments", new
        {
            patientId = patient.Str("id"), professionalId = (await admin.ProfessionalIdAsync()).ToString(), treatmentId = "", roomId,
            date = TestData.TodayInClinic().AddDays(20).Iso(), startTime = "09:00", endTime = "09:30", notes = "",
        }, HttpStatusCode.Created);
        return (appointment!, await MessagesAsync(appointment.Id()));
    }

    private async Task<List<OutboundMessage>> MessagesAsync(Guid appointmentId)
    {
        await using var scope = api.Db();
        return await scope.Context.OutboundMessages.AsNoTracking()
            .Where(message => message.AppointmentId == appointmentId).OrderBy(message => message.CreatedAt).ToListAsync();
    }

    // ───────────── GET ─────────────

    [Fact]
    public async Task Get_devuelve_las_6_plantillas_el_catalogo_de_variables_y_los_canales()
    {
        var result = await (await api.As("recepcion")).GetJson(Route);

        var all = result!["templates"]!.AsArray();
        Assert.Equal(10, all.Count); // MSG-03: más las 4 de WhatsApp
        var templates = all.Where(template => template.Str("channel") == "email").ToList();
        Assert.Equal(MessageTypes.All, templates.Select(template => template.Str("type")));
        Assert.False(string.IsNullOrEmpty(templates[0].Str("subject")));

        var recovery = templates.Single(template => template.Str("type") == MessageTypes.RecuperacionContrasena)!;
        Assert.False(recovery["editable"]!.GetValue<bool>());
        Assert.Equal(["[nombre del usuario]", "[vigencia]", "[enlace]"], recovery["variables"]!.AsArray().Select(variable => variable.Str("token")));
        Assert.Equal([1, 2, 3], recovery["variables"]!.AsArray().Select(variable => variable!["position"]!.GetValue<int>()));

        var variables = result["variables"]!.AsArray();
        Assert.Equal(15, variables.Count); // MC-02: [sede] y [dirección de la sede]
        var room = variables.Single(variable => variable.Str("token") == "[consultorio]")!;
        Assert.Equal("por confirmar", room.Str("fallback"));
        Assert.Equal("cita", room.Str("scope"));
        Assert.Contains(variables, variable => variable.Str("token") == "[sede]");

        Assert.Equal(["email", "whatsapp", "sms"], result["channels"]!.AsArray().Select(channel => channel.Str("code")));
    }

    [Fact]
    public async Task Sin_el_modulo_mensajeria_responde_403_y_un_id_inexistente_404()
    {
        var doctor = await api.As("medico");
        await doctor.GetJson(Route, HttpStatusCode.Forbidden);
        await doctor.PutJson(Url(ApiFactory.TemplateId(MessageTemplateSeed.ConfirmacionEmail)), new { subject = "Hola", body = "Hola, tu cita.", active = true }, HttpStatusCode.Forbidden);

        await (await api.As("admin")).PutJson(Url(Guid.NewGuid()), new { subject = "Hola", body = "Hola, tu cita.", active = true }, HttpStatusCode.NotFound);
    }

    // ───────────── PUT ─────────────

    [Fact]
    public async Task Guardar_convierte_las_llaves_y_recalcula_las_variables_en_orden() =>
        await WithTemplateAsync(ApiFactory.TemplateId(MessageTemplateSeed.ConfirmacionEmail), new
        {
            subject = "  Cita con {profesional}  ",
            body = "Hola {nombre_paciente}, te esperamos el [fecha de la cita] en [consultorio]. Saludos, [profesional].",
            active = true,
        }, async admin =>
        {
            var saved = await TemplateAsync(admin, ApiFactory.TemplateId(MessageTemplateSeed.ConfirmacionEmail));
            Assert.Equal("Cita con [profesional]", saved.Str("subject"));
            Assert.StartsWith("Hola [nombre del cliente], te esperamos", saved.Str("body"));
            Assert.Equal(["[profesional]", "[nombre del cliente]", "[fecha de la cita]", "[consultorio]"],
                saved["variables"]!.AsArray().Select(variable => variable.Str("token")));

            await using var scope = api.Db();
            var stored = await scope.Context.MessageTemplateVariables.AsNoTracking()
                .Where(entry => entry.TemplateId == ApiFactory.TemplateId(MessageTemplateSeed.ConfirmacionEmail)).OrderBy(entry => entry.Position).ToListAsync();
            Assert.Equal([1, 2, 3, 4], stored.Select(entry => entry.Position));
            Assert.Equal("[consultorio]", stored[^1].VariableToken);
        });

    [Theory]
    [InlineData("Hola [piso], tu cita.", "body", "La variable [piso] no existe. Usa las variables del editor.")]
    [InlineData("Hola [inventada], tu cita.", "body", "La variable [inventada] no existe. Usa las variables del editor.")]
    [InlineData("Abre [enlace] para tu cita.", "body", "La variable [enlace] no se puede usar en esta plantilla.")]
    [InlineData("Antes: [fecha anterior], tu cita.", "body", "La variable [fecha anterior] no se puede usar en esta plantilla.")]
    public async Task Una_variable_que_no_existe_o_no_corresponde_responde_400(string body, string field, string message)
    {
        var admin = await api.As("admin");
        var before = await TemplateAsync(admin, ApiFactory.TemplateId(MessageTemplateSeed.RecordatorioEmail));

        var error = await admin.PutJson(Url(ApiFactory.TemplateId(MessageTemplateSeed.RecordatorioEmail)), new { subject = "Recordatorio", body, active = true }, HttpStatusCode.BadRequest);

        Assert.Equal(message, error!["errors"]![field]![0]!.GetValue<string>());
        Assert.Equal(before.Str("body"), (await TemplateAsync(admin, ApiFactory.TemplateId(MessageTemplateSeed.RecordatorioEmail))).Str("body"));
    }

    [Fact]
    public async Task Asunto_vacio_o_cuerpo_corto_responde_400_en_su_campo()
    {
        var admin = await api.As("admin");

        var error = await admin.PutJson(Url(ApiFactory.TemplateId(MessageTemplateSeed.CancelacionEmail)), new { subject = "  ", body = "Corto", active = true }, HttpStatusCode.BadRequest);

        Assert.True(error.HasError("subject"));
        Assert.True(error.HasError("body"));
    }

    [Fact]
    public async Task Las_plantillas_del_personal_son_de_solo_lectura()
    {
        var admin = await api.As("admin");
        var before = await TemplateAsync(admin, ApiFactory.TemplateId(MessageTemplateSeed.RecuperacionEmail));

        var conflict = await admin.PutJson(Url(ApiFactory.TemplateId(MessageTemplateSeed.RecuperacionEmail)),
            new { subject = "Otro asunto", body = "Hola [nombre del usuario]: [enlace]", active = true }, HttpStatusCode.Conflict);

        Assert.Equal("Esta plantilla es de solo lectura.", conflict.Str("title"));
        var after = await TemplateAsync(admin, ApiFactory.TemplateId(MessageTemplateSeed.RecuperacionEmail));
        Assert.Equal(before.Str("body"), after.Str("body"));
        Assert.Equal(before.Str("subject"), after.Str("subject"));
    }

    // ───────────── Envío ─────────────

    [Fact]
    public async Task Cada_tipo_sale_con_su_plantilla_y_la_cancelacion_ya_no_dice_te_esperamos()
    {
        var admin = await api.As("admin");
        var (appointment, messages) = await BookAsync(admin);
        var confirmation = Assert.Single(messages);
        Assert.Equal(ApiFactory.TemplateId(MessageTemplateSeed.ConfirmacionEmail), confirmation.TemplateId);
        Assert.StartsWith("Tu cita en ", confirmation.Subject);
        Assert.DoesNotContain("[", confirmation.Subject);
        Assert.Contains("quedó agendada", confirmation.Message);

        await admin.PatchJson($"/api/appointments/{appointment.Id()}/status", new { status = "cancelada" }, HttpStatusCode.OK);

        var cancellation = Assert.Single(await MessagesAsync(appointment.Id()), message => message.Type == MessageTypes.Cancelacion);
        Assert.Equal(ApiFactory.TemplateId(MessageTemplateSeed.CancelacionEmail), cancellation.TemplateId);
        Assert.Equal("Tu cita fue cancelada", cancellation.Subject);
        Assert.Contains("fue cancelada", cancellation.Message);
        Assert.DoesNotContain("esperamos", cancellation.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Las_variables_nuevas_se_reemplazan_y_sin_consultorio_ni_tratamiento_va_por_confirmar() =>
        await WithTemplateAsync(ApiFactory.TemplateId(MessageTemplateSeed.ConfirmacionEmail), new
        {
            subject = "Tu cita con [profesional]",
            body = "Hola [nombre del cliente]: consultorio [consultorio], tratamiento [tratamiento].",
            active = true,
        }, async admin =>
        {
            var (_, withoutRoom) = await BookAsync(admin);
            Assert.EndsWith("consultorio por confirmar, tratamiento por confirmar.", Assert.Single(withoutRoom).Message);
            Assert.DoesNotContain("[", Assert.Single(withoutRoom).Subject);

            var roomName = $"Consultorio {TestData.Next()}";
            var room = await admin.PostJson("/api/rooms", new { name = roomName }, HttpStatusCode.Created);
            var (_, withRoom) = await BookAsync(admin, room.Str("id"));
            Assert.Contains($"consultorio {roomName},", Assert.Single(withRoom).Message);
        });

    [Fact]
    public async Task Una_variante_con_llaves_guardada_en_la_base_se_reemplaza_al_enviar()
    {
        var admin = await api.As("admin");
        var original = await TemplateAsync(admin, ApiFactory.TemplateId(MessageTemplateSeed.ConfirmacionEmail));
        await using (var scope = api.Db())
        {
            await scope.Context.MessageTemplates.Where(template => template.Id == ApiFactory.TemplateId(MessageTemplateSeed.ConfirmacionEmail))
                .ExecuteUpdateAsync(setters => setters.SetProperty(template => template.Body, "Hola {nombre_paciente}, cita a las {hora_cita}."));
        }
        try
        {
            var (_, messages) = await BookAsync(admin);
            Assert.Matches(@"^Hola Lucía Vera \d+, cita a las 9:00 am\.$", Assert.Single(messages).Message);
        }
        finally
        {
            await admin.PutJson(Url(ApiFactory.TemplateId(MessageTemplateSeed.ConfirmacionEmail)),
                new { subject = original.Str("subject"), body = original.Str("body"), active = true }, HttpStatusCode.OK);
        }
    }

    [Fact]
    public async Task Una_plantilla_inactiva_no_se_envia_pero_se_sigue_viendo() =>
        await WithTemplateAsync(ApiFactory.TemplateId(MessageTemplateSeed.ConfirmacionEmail), new
        {
            subject = "Tu cita en [nombre de la clínica]",
            body = "Hola [nombre del cliente], tu cita quedó agendada.",
            active = false,
        }, async admin =>
        {
            var listed = await TemplateAsync(admin, ApiFactory.TemplateId(MessageTemplateSeed.ConfirmacionEmail));
            Assert.False(listed["active"]!.GetValue<bool>());

            var (_, messages) = await BookAsync(admin);
            Assert.Empty(messages);
        });

    [Fact]
    public async Task Sin_plantilla_de_recordatorio_activa_no_se_crean_recordatorios() =>
        await WithTemplateAsync(ApiFactory.TemplateId(MessageTemplateSeed.RecordatorioEmail), new
        {
            subject = "Recordatorio de tu cita",
            body = "Hola [nombre del cliente], te recordamos tu cita.",
            active = false,
        }, async admin =>
        {
            var clock = api.Clock;
            var local = clock.LocalNow.AddHours(5);
            if (local.Hour == 23) local = local.AddHours(-1);
            var body = TestData.PatientBody(firstName: "Lucía", lastName: $"Vera {TestData.Next()}");
            body["email"] = $"paciente{TestData.Next()}@correo.com";
            var patient = await admin.PostJson("/api/patients", body, HttpStatusCode.Created);
            var appointment = await admin.PostJson("/api/appointments", new
            {
                patientId = patient.Str("id"), professionalId = (await admin.ProfessionalIdAsync()).ToString(), treatmentId = "", roomId = "",
                date = DateOnly.FromDateTime(local).Iso(), startTime = $"{local.Hour:D2}:00", endTime = $"{local.Hour:D2}:30", notes = "",
            }, HttpStatusCode.Created);
            await using (var scope = api.Db())
            {
                await scope.Context.OutboundMessages.Where(message => message.AppointmentId == appointment.Id())
                    .ExecuteUpdateAsync(setters => setters.SetProperty(message => message.CreatedAt, DateTime.UtcNow.AddDays(-2)));
            }

            await RunAsync();

            Assert.DoesNotContain(await MessagesAsync(appointment.Id()), message => message.Type == MessageTypes.Recordatorio);
        });
}

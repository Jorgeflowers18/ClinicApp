using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using ClinicApp.Api.Common;
using ClinicApp.Api.Data;
using Microsoft.EntityFrameworkCore;

namespace ClinicApp.Api.Modules.Messaging;

/// <summary>Firma del webhook de Meta: <c>X-Hub-Signature-256: sha256=&lt;hex&gt;</c> (MSG-03, W11).</summary>
public static class WhatsAppSignature
{
    public const string Header = "X-Hub-Signature-256";
    private const string Prefix = "sha256=";

    /// <summary>HMAC-SHA256 del cuerpo exacto con <paramref name="appSecret"/>, comparado en tiempo constante.</summary>
    public static bool IsValid(byte[] body, string? header, string appSecret)
    {
        if (string.IsNullOrEmpty(appSecret) || header is null || !header.StartsWith(Prefix, StringComparison.OrdinalIgnoreCase)) return false;
        byte[] received;
        try
        {
            received = Convert.FromHexString(header[Prefix.Length..]);
        }
        catch (FormatException)
        {
            return false;
        }
        var expected = HMACSHA256.HashData(Encoding.UTF8.GetBytes(appSecret), body);
        return CryptographicOperations.FixedTimeEquals(expected, received);
    }

    /// <summary>El encabezado para un cuerpo (lo usan las pruebas).</summary>
    public static string Sign(byte[] body, string appSecret) =>
        Prefix + Convert.ToHexStringLower(HMACSHA256.HashData(Encoding.UTF8.GetBytes(appSecret), body));
}

/// <summary>Cuándo llegó el último evento del webhook, para <c>GET /messaging/status</c>. En memoria del proceso.</summary>

/// <summary>
/// Aplica los estados que manda Meta (MSG-03, W10): <c>delivered</c> y <c>read</c> solo avanzan
/// (enviada → entregada → leida); <c>failed</c> deja el mensaje <c>fallida</c> aunque estuviera enviado, y lo pasa a
/// correo si hay regla (W7, <c>fallo_envio</c>). Ignora los ids desconocidos. Los mensajes del paciente solo se
/// cuentan en el log, sin su contenido (W12). El cuerpo no se guarda.
/// </summary>
public sealed class WhatsAppWebhookHandler(
    AppDbContext db, IMessagingService messaging, ClinicClock clock, Common.Tenancy.TenantContext tenant, ILogger<WhatsAppWebhookHandler> logger)
{
    private sealed record StatusEvent(string Id, string Status, DateTime At, string? ErrorCode, string? Error);

    /// <summary>Devuelve cuántos mensajes cambiaron.</summary>
    /// <remarks>
    /// Con <paramref name="institutionId"/> (el webhook de una clínica, MC-04 D3), solo cambia los mensajes de esa
    /// clínica: la firma es suya, y no puede tocar los de otra.
    /// </remarks>
    public async Task<int> HandleAsync(byte[] body, CancellationToken cancellationToken, Guid? institutionId = null)
    {
        var (events, incoming) = Parse(body);
        if (incoming > 0) logger.LogInformation("El webhook de WhatsApp trajo {Count} mensaje(s) de pacientes; se ignoran (MSG-03, W12).", incoming);
        if (events.Count == 0) return 0;

        // Sin sesión: se busca el mensaje en todas las clínicas, a propósito (MC-01 D10), y cada uno se trata con su clínica.
        var ids = events.Select(entry => entry.Id).Distinct().ToList();
        var messages = await db.OutboundMessages.IgnoreQueryFilters()
            .Where(message => message.Channel == MessageChannels.WhatsApp && message.ProviderMessageId != null && ids.Contains(message.ProviderMessageId)
                && (institutionId == null || message.InstitutionId == institutionId))
            .ToDictionaryAsync(message => message.ProviderMessageId!, cancellationToken);

        var changed = 0;
        foreach (var group in events.Where(entry => messages.ContainsKey(entry.Id)).GroupBy(entry => messages[entry.Id].InstitutionId))
        {
            tenant.Use(group.Key);
            foreach (var entry in group.OrderBy(entry => entry.At))
            {
                var message = messages[entry.Id];
                if (!Apply(message, entry)) continue;
                changed++;
                // Solo al pasar a fallida (un "failed" repetido no crea otra copia).
                if (message.Status == MessageStatuses.Fallida) await messaging.EnqueueFallbackAsync(message, cancellationToken);
            }
            await db.SaveChangesAsync(cancellationToken);
        }
        return changed;
    }

    private bool Apply(OutboundMessage message, StatusEvent entry)
    {
        switch (entry.Status)
        {
            case "delivered" when message.Status == MessageStatuses.Enviada:
                message.Status = MessageStatuses.Entregada;
                message.DeliveredAt = entry.At;
                return true;
            case "read" when message.Status is MessageStatuses.Enviada or MessageStatuses.Entregada:
                message.Status = MessageStatuses.Leida;
                message.DeliveredAt ??= entry.At;
                message.ReadAt = entry.At;
                return true;
            case "failed" when message.Status != MessageStatuses.Fallida:
                message.Status = MessageStatuses.Fallida;
                message.ErrorCode = entry.ErrorCode is { Length: > 20 } code ? code[..20] : entry.ErrorCode;
                var error = entry.Error ?? "WhatsApp no pudo entregar el mensaje.";
                message.Error = error.Length <= 500 ? error : error[..500];
                message.SentAt ??= clock.UtcNow;
                return true;
            default:
                return false;
        }
    }

    private (List<StatusEvent> Events, int Incoming) Parse(byte[] body)
    {
        var events = new List<StatusEvent>();
        var incoming = 0;
        try
        {
            using var json = JsonDocument.Parse(body);
            foreach (var entry in Array(json.RootElement, "entry"))
            foreach (var change in Array(entry, "changes"))
            {
                if (!change.TryGetProperty("value", out var value)) continue;
                incoming += Array(value, "messages").Count();
                foreach (var status in Array(value, "statuses"))
                {
                    var id = Text(status, "id");
                    var kind = Text(status, "status");
                    if (id is null || kind is null) continue;
                    var at = long.TryParse(Text(status, "timestamp"), out var seconds)
                        ? DateTimeOffset.FromUnixTimeSeconds(seconds).UtcDateTime
                        : clock.UtcNow;
                    var error = Array(status, "errors").FirstOrDefault();
                    string? code = null, message = null;
                    if (error.ValueKind == JsonValueKind.Object)
                    {
                        code = error.TryGetProperty("code", out var codeValue) ? codeValue.ToString() : null;
                        var title = Text(error, "title") ?? Text(error, "message");
                        var details = error.TryGetProperty("error_data", out var data) ? Text(data, "details") : null;
                        message = $"WhatsApp ({code}): {title}{(details is null ? "" : $" — {details}")}";
                    }
                    events.Add(new StatusEvent(id, kind, at, code, message));
                }
            }
        }
        catch (JsonException)
        {
            logger.LogWarning("El webhook de WhatsApp trajo un cuerpo que no es JSON; se ignora.");
        }
        return (events, incoming);
    }

    private static IEnumerable<JsonElement> Array(JsonElement element, string name) =>
        element.ValueKind == JsonValueKind.Object && element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.Array
            ? value.EnumerateArray()
            : [];

    private static string? Text(JsonElement element, string name) =>
        element.ValueKind == JsonValueKind.Object && element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;
}

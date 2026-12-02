using System.Security.Cryptography;
using System.Text;
using ClinicApp.Api.Common;
using ClinicApp.Api.Data;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace ClinicApp.Api.Modules.Messaging;

/// <summary>
/// El webhook de WhatsApp (MSG-03, W6): Meta avisa aquí los estados de los mensajes (entregado, leído, fallido). Sin
/// sesión; la seguridad es la firma <c>X-Hub-Signature-256</c> con la clave secreta de la app.
/// <list type="bullet">
/// <item><b>Una URL por clínica</b> (MC-04 D3): <c>/api/messaging/webhooks/whatsapp/{clave}</c>. La clave aleatoria
/// encuentra a la clínica, y la firma y el token de verificación se validan con los suyos antes de leer el contenido.
/// Clave desconocida: <c>404</c>. Solo cambia los mensajes de esa clínica.</item>
/// <item><b>La URL de antes</b> (sin clave, D7): sigue con <c>Messaging:WhatsApp:VerifyToken</c> y <c>AppSecret</c>
/// del servidor mientras estén, para la clínica que la tenía en Meta. Después de cambiar la URL en Meta, se pueden
/// borrar del <c>.env</c>.</item>
/// </list>
/// </summary>
[ApiController]
[Route("api/messaging/webhooks/whatsapp")]
[AllowAnonymous]
public class WhatsAppWebhookController(
    AppDbContext db, MessagingSettings settings, SecretProtector secrets, WhatsAppWebhookHandler handler, ClinicClock clock,
    ILogger<WhatsAppWebhookController> logger) : ControllerBase
{
    /// <summary>Meta manda lotes chicos; 1 MB es de sobra.</summary>
    public const int MaxBodyBytes = 1024 * 1024;

    /// <summary>GET ?hub.mode=subscribe&amp;hub.verify_token&amp;hub.challenge → el <c>challenge</c> si el token coincide; si no, 403.</summary>
    [HttpGet]
    public IActionResult Verify(
        [FromQuery(Name = "hub.mode")] string? mode, [FromQuery(Name = "hub.verify_token")] string? token, [FromQuery(Name = "hub.challenge")] string? challenge) =>
        VerifyWith(settings.WhatsApp.VerifyToken, mode, token, challenge);

    /// <summary>POST con los eventos. Firma inválida: 401 (Meta reintenta; un atacante no cambia nada).</summary>
    [HttpPost]
    [RequestSizeLimit(MaxBodyBytes)]
    public async Task<IActionResult> Receive(CancellationToken cancellationToken)
    {
        var body = await BodyAsync(cancellationToken);
        if (!WhatsAppSignature.IsValid(body, Request.Headers[WhatsAppSignature.Header].FirstOrDefault(), settings.WhatsApp.AppSecret))
        {
            logger.LogWarning("Webhook de WhatsApp con firma inválida: se ignora.");
            return Problem(statusCode: StatusCodes.Status401Unauthorized, title: "Firma inválida");
        }

        // La clínica que tenía el número del servidor (D7) registra el último evento.
        if (settings.WhatsApp.PhoneNumberId.Length > 0)
        {
            await db.Set<InstitutionWhatsAppSettings>().IgnoreQueryFilters().Where(entry => entry.PhoneNumberId == settings.WhatsApp.PhoneNumberId)
                .ExecuteUpdateAsync(set => set.SetProperty(entry => entry.LastWebhookAt, clock.UtcNow), cancellationToken);
        }
        await handler.HandleAsync(body, cancellationToken);
        return Ok();
    }

    /// <summary>La verificación del webhook de una clínica (D3).</summary>
    [HttpGet("{key}")]
    public async Task<IActionResult> VerifyClinic(
        string key, [FromQuery(Name = "hub.mode")] string? mode, [FromQuery(Name = "hub.verify_token")] string? token,
        [FromQuery(Name = "hub.challenge")] string? challenge, CancellationToken cancellationToken)
    {
        if (await ClinicAsync(key, cancellationToken) is not { } clinic) return WebhookNotFound();
        return VerifyWith(secrets.Unprotect(clinic.VerifyTokenProtected) ?? "", mode, token, challenge);
    }

    /// <summary>Los eventos de una clínica (D3): con su clave secreta, y solo sobre sus mensajes.</summary>
    [HttpPost("{key}")]
    [RequestSizeLimit(MaxBodyBytes)]
    public async Task<IActionResult> ReceiveClinic(string key, CancellationToken cancellationToken)
    {
        if (await ClinicAsync(key, cancellationToken) is not { } clinic) return WebhookNotFound();
        var body = await BodyAsync(cancellationToken);
        if (!WhatsAppSignature.IsValid(body, Request.Headers[WhatsAppSignature.Header].FirstOrDefault(), secrets.Unprotect(clinic.AppSecretProtected) ?? ""))
        {
            logger.LogWarning("Webhook de WhatsApp de la clínica {InstitutionId} con firma inválida: se ignora.", clinic.InstitutionId);
            return Problem(statusCode: StatusCodes.Status401Unauthorized, title: "Firma inválida");
        }

        await db.Set<InstitutionWhatsAppSettings>().IgnoreQueryFilters().Where(entry => entry.InstitutionId == clinic.InstitutionId)
            .ExecuteUpdateAsync(set => set.SetProperty(entry => entry.LastWebhookAt, clock.UtcNow), cancellationToken);
        await handler.HandleAsync(body, cancellationToken, clinic.InstitutionId);
        return Ok();
    }

    /// <summary>Sin sesión: la clave encuentra a la clínica, a propósito sin el filtro de la clínica (MC-01 D10).</summary>
    private Task<InstitutionWhatsAppSettings?> ClinicAsync(string key, CancellationToken cancellationToken) =>
        db.Set<InstitutionWhatsAppSettings>().IgnoreQueryFilters().AsNoTracking()
            .FirstOrDefaultAsync(entry => entry.WebhookKey == key && entry.WebhookKey != "", cancellationToken);

    private ObjectResult WebhookNotFound() => Problem(statusCode: StatusCodes.Status404NotFound, title: "Webhook no encontrado");

    private IActionResult VerifyWith(string expected, string? mode, string? token, string? challenge)
    {
        if (mode != "subscribe" || expected.Length == 0 || token is null
            || !CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(token), Encoding.UTF8.GetBytes(expected)))
        {
            return Problem(statusCode: StatusCodes.Status403Forbidden, title: "Token de verificación inválido");
        }
        return Content(challenge ?? "", "text/plain");
    }

    private async Task<byte[]> BodyAsync(CancellationToken cancellationToken)
    {
        // La firma es sobre los bytes tal como llegaron: se leen antes de interpretar nada.
        using var buffer = new MemoryStream();
        await Request.Body.CopyToAsync(buffer, cancellationToken);
        return buffer.ToArray();
    }
}

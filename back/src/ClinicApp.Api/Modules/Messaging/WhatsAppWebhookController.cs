using System.Security.Cryptography;
using System.Text;
using ClinicApp.Api.Common;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace ClinicApp.Api.Modules.Messaging;

/// <summary>
/// Webhook de WhatsApp: /api/messaging/webhooks/whatsapp (MSG-03, W11). Público: lo llama Meta. La protección del
/// <c>POST</c> es la firma, no un límite por IP (Meta envía en ráfagas).
/// </summary>
[ApiController]
[Route("api/messaging/webhooks/whatsapp")]
[AllowAnonymous]
public class WhatsAppWebhookController(MessagingSettings settings, WhatsAppWebhookHandler handler, WhatsAppWebhookState state, ClinicClock clock, ILogger<WhatsAppWebhookController> logger)
    : ControllerBase
{
    public const int MaxBodyBytes = 1024 * 1024;

    /// <summary>
    /// GET /api/messaging/webhooks/whatsapp?hub.mode=subscribe&amp;hub.verify_token=&amp;hub.challenge= → el
    /// <c>challenge</c> en texto si el token es el de <c>Messaging:WhatsApp:VerifyToken</c>; si no, 403.
    /// </summary>
    [HttpGet]
    public IActionResult Verify(
        [FromQuery(Name = "hub.mode")] string? mode, [FromQuery(Name = "hub.verify_token")] string? token, [FromQuery(Name = "hub.challenge")] string? challenge)
    {
        var expected = settings.WhatsApp.VerifyToken;
        if (mode != "subscribe" || expected.Length == 0 || token is null
            || !CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(token), Encoding.UTF8.GetBytes(expected)))
        {
            return Problem(statusCode: StatusCodes.Status403Forbidden, title: "Token de verificación inválido");
        }
        return Content(challenge ?? "", "text/plain");
    }

    /// <summary>
    /// POST /api/messaging/webhooks/whatsapp → aplica los estados de los mensajes (entregado, leído, fallido). 401 si
    /// la firma <c>X-Hub-Signature-256</c> no es válida; 413 si el cuerpo pasa de 1 MB; si no, 200 aunque no haya
    /// aplicado nada, para que Meta no reintente.
    /// </summary>
    [HttpPost]
    [RequestSizeLimit(MaxBodyBytes)]
    public async Task<IActionResult> Receive(CancellationToken cancellationToken)
    {
        using var buffer = new MemoryStream();
        await Request.Body.CopyToAsync(buffer, cancellationToken);
        var body = buffer.ToArray();

        if (!WhatsAppSignature.IsValid(body, Request.Headers[WhatsAppSignature.Header].FirstOrDefault(), settings.WhatsApp.AppSecret))
        {
            logger.LogWarning("Webhook de WhatsApp con firma inválida: se ignora.");
            return Problem(statusCode: StatusCodes.Status401Unauthorized, title: "Firma inválida");
        }

        state.Touch(clock.UtcNow);
        await handler.HandleAsync(body, cancellationToken);
        return Ok();
    }
}

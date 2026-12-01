using System.ComponentModel.DataAnnotations;
using ClinicApp.Api.Common;
using ClinicApp.Api.Data;
using ClinicApp.Api.Modules.Auth;
using ClinicApp.Api.Modules.Messaging.Channels;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;

namespace ClinicApp.Api.Modules.Messaging;

/// <summary>Estado de un canal. Sin datos secretos.</summary>
public record ChannelStatusDto(
    bool Enabled, string Provider, string? From, DateTime? LastSentAt, string? LastError, DateTime? LastErrorAt, int Pending);

public record MessagingStatusDto(ChannelStatusDto Email, ChannelStatusDto WhatsApp);

public class MessagingTestRequest
{
    [Required(ErrorMessage = "Elige el canal")]
    public string Channel { get; set; } = "";

    [Required(ErrorMessage = "Ingresa el destinatario")]
    [MaxLength(254, ErrorMessage = "Máximo 254 caracteres")]
    public string To { get; set; } = "";
}

public record MessagingTestResultDto(string? ProviderMessageId);

/// <summary>
/// Estado del servicio de mensajería y envío de prueba: /api/messaging. Para saber si "no llegan los mensajes" sin
/// entrar al servidor (MSG-01, C13).
/// </summary>
[ApiController]
[Route("api/messaging")]
public class MessagingStatusController(
    AppDbContext db, MessagingSettings settings, IEnumerable<IMessageChannel> channels, ClinicClock clock) : ControllerBase
{
    /// <summary>GET /api/messaging/status → estado de cada canal: configurado, último envío, último error y pendientes.</summary>
    [HttpGet("status")]
    [RequireModule(AccessModules.Mensajeria)]
    public async Task<MessagingStatusDto> Status(CancellationToken cancellationToken)
    {
        var email = await ChannelStatusAsync(MessageChannels.Email, settings.Email.Provider, settings.Email.Enabled ? settings.Email.FromAddress : null, cancellationToken);
        var whatsApp = new ChannelStatusDto(false, "", null, null, null, null, 0);
        return new MessagingStatusDto(email, whatsApp);
    }

    /// <summary>
    /// POST /api/messaging/test { channel, to } → envía en ese momento un mensaje de prueba fijo, sin pasar por la cola
    /// ni quedar en el historial. 200 con el id del proveedor; 502 si el proveedor lo rechazó; 409 si el canal no está
    /// configurado; 400 si el destinatario no es válido. Módulo <c>administracion</c>, 5 por minuto.
    /// </summary>
    [HttpPost("test")]
    [RequireModule(AccessModules.Administracion)]
    [EnableRateLimiting(RateLimits.MessagingTest)]
    public async Task<ActionResult<MessagingTestResultDto>> Test(MessagingTestRequest request, CancellationToken cancellationToken)
    {
        var to = request.To.Trim();
        if (request.Channel != MessageChannels.Email && request.Channel != MessageChannels.WhatsApp)
        {
            ModelState.AddModelError("channel", "Canal desconocido");
            return this.ValidationError(ModelState);
        }

        var channel = channels.FirstOrDefault(entry => entry.Channel == request.Channel);
        if (channel is null)
        {
            var name = request.Channel == MessageChannels.Email ? "El correo" : "WhatsApp";
            return this.FieldConflict("channel", $"{name} no está configurado en el servidor.");
        }

        if (request.Channel == MessageChannels.Email && !new EmailAddressAttribute().IsValid(to))
        {
            ModelState.AddModelError("to", "Ingresa un correo válido");
            return this.ValidationError(ModelState);
        }

        var clinic = await db.Institutions.AsNoTracking().Select(entry => entry.Name).Where(name => name != "").FirstOrDefaultAsync(cancellationToken) ?? "ClinicApp";
        var now = clock.ToLocal(clock.UtcNow);
        var message = new OutboundMessage
        {
            Id = Guid.CreateVersion7(),
            Channel = request.Channel,
            Recipient = to,
            Subject = "Prueba de ClinicApp",
            Message = $"Este es un mensaje de prueba enviado desde ClinicApp el {TemplateRenderer.FormatDate(now)} a las {TemplateRenderer.FormatTime(now)}. Si lo recibiste, el canal está bien configurado.",
        };

        try
        {
            var result = await channel.SendAsync(message, new SendContext(clinic), cancellationToken);
            return new MessagingTestResultDto(result.ProviderMessageId);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            return Problem(statusCode: StatusCodes.Status502BadGateway,
                title: request.Channel == MessageChannels.Email ? "El proveedor de correo rechazó el envío" : "El proveedor rechazó el envío",
                detail: exception.Message);
        }
    }

    private async Task<ChannelStatusDto> ChannelStatusAsync(string channel, string provider, string? from, CancellationToken cancellationToken)
    {
        var messages = db.OutboundMessages.AsNoTracking().Where(message => message.Channel == channel);
        var lastSentAt = await messages.Where(message => message.Status == MessageStatuses.Enviada).MaxAsync(message => message.SentAt, cancellationToken);
        var lastError = await messages.Where(message => message.Status == MessageStatuses.Fallida)
            .OrderByDescending(message => message.SentAt).Select(message => new { message.Error, message.SentAt })
            .FirstOrDefaultAsync(cancellationToken);
        var pending = await messages.CountAsync(message => message.Status == MessageStatuses.Pendiente, cancellationToken);
        return new ChannelStatusDto(provider.Length > 0, provider, from, lastSentAt, lastError?.Error, lastError?.SentAt, pending);
    }
}

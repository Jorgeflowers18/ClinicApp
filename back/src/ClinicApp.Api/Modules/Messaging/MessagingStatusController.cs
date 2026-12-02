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

/// <summary>Estado de WhatsApp (MSG-03): además, los datos del número en Meta y el último evento del webhook.</summary>
public record WhatsAppStatusDto(
    bool Enabled, string Provider, string? DisplayPhoneNumber, string? VerifiedName, string? QualityRating,
    DateTime? LastSentAt, string? LastError, DateTime? LastErrorAt, DateTime? LastWebhookAt, int Pending);

public record MessagingStatusDto(ChannelStatusDto Email, WhatsAppStatusDto WhatsApp);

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
    AppDbContext db, MessagingSettings settings, IEnumerable<IMessageChannel> channels, ClinicClock clock,
    WhatsAppClient whatsAppClient, ChannelSettingsProvider channelSettings, ILogger<MessagingStatusController> logger) : ControllerBase
{
    /// <summary>GET /api/messaging/status → estado de cada canal: configurado, último envío, último error y pendientes.</summary>
    [HttpGet("status")]
    [RequireModule(AccessModules.Mensajeria)]
    public async Task<MessagingStatusDto> Status(CancellationToken cancellationToken)
    {
        // MC-04: los canales de la clínica de la sesión. El proveedor: "log" (D10), "smtp" o "cloud", o vacío sin configurar.
        var clinic = await channelSettings.GetAsync(cancellationToken);
        var emailProvider = clinic.PatientEmail is null ? "" : settings.Email.Provider == EmailSettings.Log ? EmailSettings.Log : EmailSettings.Smtp;
        var whatsAppProvider = clinic.WhatsApp is null ? "" : settings.WhatsApp.IsLog ? WhatsAppSettings.Log : WhatsAppSettings.Cloud;
        var email = await ChannelStatusAsync(MessageChannels.Email, emailProvider, clinic.PatientEmail?.FromAddress, cancellationToken);
        var whatsAppChannel = await ChannelStatusAsync(MessageChannels.WhatsApp, whatsAppProvider, null, cancellationToken);
        var lastWebhookAt = await db.Set<InstitutionWhatsAppSettings>().AsNoTracking().Select(entry => entry.LastWebhookAt).FirstOrDefaultAsync(cancellationToken);
        WhatsAppPhoneInfo? phone = null;
        if (whatsAppProvider == WhatsAppSettings.Cloud)
        {
            try
            {
                phone = await whatsAppClient.GetPhoneInfoAsync(clinic.WhatsApp!, cancellationToken);
            }
            catch (WhatsAppApiException exception)
            {
                logger.LogWarning(exception, "No se pudieron leer los datos del número de WhatsApp en Meta.");
            }
        }
        var whatsApp = new WhatsAppStatusDto(whatsAppChannel.Enabled, whatsAppChannel.Provider, phone?.DisplayPhoneNumber, phone?.VerifiedName,
            phone?.QualityRating, whatsAppChannel.LastSentAt, whatsAppChannel.LastError, whatsAppChannel.LastErrorAt, lastWebhookAt, whatsAppChannel.Pending);
        return new MessagingStatusDto(email, whatsApp);
    }

    /// <summary>
    /// POST /api/messaging/test { channel, to } → envía en ese momento un mensaje de prueba fijo, sin pasar por la cola
    /// ni quedar en el historial. 200 con el id del proveedor; 502 si el proveedor lo rechazó; 409 si el canal no está
    /// configurado; 400 si el destinatario no es válido. Módulo <c>administracion</c>, 5 por minuto. WhatsApp (MSG-03,
    /// W14): envía la plantilla de recordatorio aprobada, con los valores de ejemplo, al celular <c>to</c>; 409 si no
    /// hay una plantilla aprobada.
    /// </summary>
    [HttpPost("test")]
    [RequireModule(AccessModules.Administracion)]
    [EnableRateLimiting(RateLimits.MessagingTest)]
    public async Task<ActionResult<MessagingTestResultDto>> Test(MessagingTestRequest request, [FromServices] MessagingService messaging, CancellationToken cancellationToken)
    {
        var to = request.To.Trim();
        if (request.Channel != MessageChannels.Email && request.Channel != MessageChannels.WhatsApp)
        {
            ModelState.AddModelError("channel", "Canal desconocido");
            return this.ValidationError(ModelState);
        }

        // MC-04: se prueba el canal de la clínica de la sesión.
        var clinicChannels = await channelSettings.GetAsync(cancellationToken);
        var channel = channels.FirstOrDefault(entry => entry.Channel == request.Channel);
        var configured = request.Channel == MessageChannels.Email ? clinicChannels.PatientEmail is not null : clinicChannels.WhatsApp is not null;
        if (channel is null || !configured)
        {
            var name = request.Channel == MessageChannels.Email ? "El correo" : "WhatsApp";
            return this.FieldConflict("channel", $"{name} no está configurado en esta clínica.");
        }

        if (request.Channel == MessageChannels.Email && !new EmailAddressAttribute().IsValid(to))
        {
            ModelState.AddModelError("to", "Ingresa un correo válido");
            return this.ValidationError(ModelState);
        }

        var clinic = clinicChannels.ClinicName;
        var context = new SendContext(clinic, clinicChannels.PatientEmail, clinicChannels.WhatsApp);

        if (request.Channel == MessageChannels.WhatsApp)
        {
            if (PhoneNumbers.ToWhatsApp(to) is not { } phone)
            {
                ModelState.AddModelError("to", "Ingresa un celular válido, por ejemplo 0991234567 o +593991234567");
                return this.ValidationError(ModelState);
            }
            var template = await db.MessageTemplates.AsNoTracking().Include(entry => entry.Variables)
                .FirstOrDefaultAsync(entry => entry.Type == MessageTypes.Recordatorio && entry.Channel == MessageChannels.WhatsApp, cancellationToken);
            if (template is not { ProviderStatus: ProviderStatuses.Aprobada })
                return this.FieldConflict("channel", "La plantilla de recordatorio de WhatsApp no está aprobada por Meta: sincronízala primero.");

            var examples = await db.MessageVariables.AsNoTracking().ToDictionaryAsync(variable => variable.Token, variable => variable.Example, cancellationToken);
            examples[TemplateRenderer.ClinicName] = clinic;
            var whatsAppMessage = await messaging.WhatsAppMessageAsync(template, examples, phone, cancellationToken);
            whatsAppMessage.Id = Guid.CreateVersion7();
            return await SendTestAsync(channel, whatsAppMessage, context, cancellationToken);
        }

        var now = clock.ToLocal(clock.UtcNow);
        var message = new OutboundMessage
        {
            Id = Guid.CreateVersion7(),
            Channel = request.Channel,
            Recipient = to,
            Subject = "Prueba de ClinicApp",
            Message = $"Este es un mensaje de prueba enviado desde ClinicApp el {TemplateRenderer.FormatDate(now)} a las {TemplateRenderer.FormatTime(now)}. Si lo recibiste, el canal está bien configurado.",
        };

        return await SendTestAsync(channel, message, context, cancellationToken);
    }

    private async Task<ActionResult<MessagingTestResultDto>> SendTestAsync(IMessageChannel channel, OutboundMessage message, SendContext context, CancellationToken cancellationToken)
    {
        try
        {
            var result = await channel.SendAsync(message, context, cancellationToken);
            return new MessagingTestResultDto(result.ProviderMessageId);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            return Problem(statusCode: StatusCodes.Status502BadGateway,
                title: channel.Channel == MessageChannels.Email ? "El proveedor de correo rechazó el envío" : "Meta rechazó el envío por WhatsApp",
                detail: exception.Message);
        }
    }

    private async Task<ChannelStatusDto> ChannelStatusAsync(string channel, string provider, string? from, CancellationToken cancellationToken)
    {
        var messages = db.OutboundMessages.AsNoTracking().Where(message => message.Channel == channel);
        var lastSentAt = await messages.Where(message => MessageStatuses.Accepted.Contains(message.Status)).MaxAsync(message => message.SentAt, cancellationToken);
        var lastError = await messages.Where(message => message.Status == MessageStatuses.Fallida)
            .OrderByDescending(message => message.SentAt).Select(message => new { message.Error, message.SentAt })
            .FirstOrDefaultAsync(cancellationToken);
        var pending = await messages.CountAsync(message => message.Status == MessageStatuses.Pendiente, cancellationToken);
        return new ChannelStatusDto(provider.Length > 0, provider, from, lastSentAt, lastError?.Error, lastError?.SentAt, pending);
    }
}

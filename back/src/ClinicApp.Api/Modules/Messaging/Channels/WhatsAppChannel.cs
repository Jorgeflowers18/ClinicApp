namespace ClinicApp.Api.Modules.Messaging.Channels;

/// <summary>
/// WhatsApp por la API Cloud de Meta, con la cuenta de la clínica del mensaje (MC-04). Envía la plantilla aprobada con
/// los parámetros del mensaje; los errores los clasifica <see cref="WhatsAppClient"/> (MSG-03, W5).
/// </summary>
public sealed class WhatsAppChannel(WhatsAppClient client, MessagingSettings settings) : IMessageChannel
{
    public string Channel => MessageChannels.WhatsApp;

    public async Task<ChannelResult> SendAsync(OutboundMessage message, SendContext context, CancellationToken cancellationToken)
    {
        if (string.IsNullOrEmpty(message.ProviderTemplateName))
            throw new ChannelException("El mensaje no tiene plantilla de WhatsApp.", retryable: false, "template");

        var account = context.WhatsApp
            ?? throw new ChannelException("WhatsApp no está configurado en esta clínica.", retryable: false, "channel");
        var id = await client.SendTemplateAsync(account, message.Recipient, message.ProviderTemplateName,
            message.ProviderTemplateLanguage ?? settings.WhatsApp.Language, message.Parameters ?? [], cancellationToken);
        return new ChannelResult(id);
    }
}

/// <summary>
/// WhatsApp de desarrollo (<c>log</c>): escribe en el log y devuelve un <c>wamid</c> de mentira. El contenido solo
/// se escribe en desarrollo.
/// </summary>
public sealed class LogWhatsAppChannel(IHostEnvironment environment, ILogger<LogWhatsAppChannel> logger) : IMessageChannel
{
    public string Channel => MessageChannels.WhatsApp;

    public Task<ChannelResult> SendAsync(OutboundMessage message, SendContext context, CancellationToken cancellationToken)
    {
        if (environment.IsDevelopment())
        {
            logger.LogInformation("WhatsApp (solo desarrollo, no se envía)\nPara: {To}\nPlantilla: {Template}\nParámetros: {Parameters}\n{Body}",
                message.Recipient, message.ProviderTemplateName, string.Join(" | ", message.Parameters ?? []), message.Message);
        }
        else
        {
            logger.LogWarning("Messaging:WhatsApp:Provider es \"log\": el mensaje {MessageId} no se envió.", message.Id);
        }

        return Task.FromResult(new ChannelResult($"wamid.log-{message.Id:N}"));
    }
}

namespace ClinicApp.Api.Modules.Messaging.Channels;

/// <summary>
/// Un canal de envío (correo, WhatsApp). Si no puede enviar, lanza <see cref="ChannelException"/>, que dice si se
/// reintenta. Cualquier otra excepción se trata como reintentable.
/// </summary>
public interface IMessageChannel
{
    /// <summary>Código del canal en <c>message_channels</c>.</summary>
    string Channel { get; }

    Task<ChannelResult> SendAsync(OutboundMessage message, SendContext context, CancellationToken cancellationToken);
}

/// <summary>
/// La clínica del mensaje y con qué se envía (MC-04): <paramref name="Email"/>, el correo (de la clínica o de la
/// plataforma); <paramref name="WhatsApp"/>, su cuenta de Meta. Sin el del canal, el envío falla sin reintentos.
/// </summary>
public sealed record SendContext(string ClinicName, EmailSender? Email = null, WhatsAppAccount? WhatsApp = null);

/// <summary>Lo que devuelve el proveedor al aceptar el mensaje.</summary>
public sealed record ChannelResult(string? ProviderMessageId);

/// <summary>
/// El proveedor no aceptó el mensaje. <see cref="Retryable"/>: se vuelve a intentar más tarde (caída, límite de
/// envío); si no, el mensaje queda fallido en el momento (dirección inválida, rechazo definitivo).
/// </summary>
public sealed class ChannelException(string message, bool retryable, string? code = null, Exception? inner = null)
    : Exception(message, inner)
{
    public bool Retryable { get; } = retryable;

    /// <summary>Código del proveedor (por ejemplo, 550 de SMTP).</summary>
    public string? Code { get; } = code;
}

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

/// <summary>Datos comunes a todos los mensajes de una vuelta del despachador.</summary>
public sealed record SendContext(string ClinicName);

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

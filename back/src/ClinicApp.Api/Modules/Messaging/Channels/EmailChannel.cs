using System.Net;
using System.Text.RegularExpressions;
using MailKit;
using MailKit.Net.Smtp;
using MailKit.Security;
using MimeKit;
using MimeKit.Utils;

namespace ClinicApp.Api.Modules.Messaging.Channels;

/// <summary>
/// Correo por SMTP (MailKit): sirve con cualquier proveedor (Brevo, Amazon SES, Google Workspace, Zoho…). El SMTP y el
/// remitente vienen en el mensaje (MC-04): los de la clínica o los de la plataforma.
/// Puerto 465: TLS desde el inicio; cualquier otro (587): STARTTLS obligatorio.
/// </summary>
public sealed class EmailChannel : IMessageChannel
{
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(30);

    public string Channel => MessageChannels.Email;

    public async Task<ChannelResult> SendAsync(OutboundMessage message, SendContext context, CancellationToken cancellationToken)
    {
        var sender = context.Email
            ?? throw new ChannelException("El correo no está configurado en esta clínica.", retryable: false, "channel");
        var email = EmailComposer.Build(message, context, sender);

        using var client = new SmtpClient { Timeout = (int)Timeout.TotalMilliseconds };
        try
        {
            var security = sender.Port == 465 ? SecureSocketOptions.SslOnConnect : SecureSocketOptions.StartTls;
            await client.ConnectAsync(sender.Host, sender.Port, security, cancellationToken);
            await client.AuthenticateAsync(sender.Username, sender.Password, cancellationToken);
            await client.SendAsync(email, cancellationToken);
            await client.DisconnectAsync(quit: true, cancellationToken);
        }
        catch (SmtpCommandException exception)
        {
            // 5xx: el servidor rechazó el mensaje o la dirección (no cambia al reintentar). 4xx: algo temporal.
            var code = (int)exception.StatusCode;
            throw new ChannelException(exception.Message, retryable: code < 500, code.ToString(), exception);
        }
        catch (AuthenticationException exception)
        {
            // Usuario o contraseña del SMTP mal configurados: se reintenta, por si alcanza a corregirse.
            throw new ChannelException($"El servidor de correo rechazó el usuario o la contraseña: {exception.Message}", retryable: true, "auth", exception);
        }

        return new ChannelResult(email.MessageId);
    }
}

/// <summary>Arma el correo (texto y HTML simple) a partir del mensaje guardado. Separado para probarlo sin SMTP.</summary>
public static class EmailComposer
{
    public const string Footer = "Este es un mensaje automático; no respondas a este correo.";

    private static readonly Regex Links = new(@"https?://[^\s<]+", RegexOptions.Compiled);

    public static MimeMessage Build(OutboundMessage message, SendContext context, EmailSender sender)
    {
        if (!MailboxAddress.TryParse(message.Recipient, out var to))
            throw new ChannelException($"La dirección de correo «{message.Recipient}» no es válida.", retryable: false, "address");

        var fromName = sender.FromName.Length > 0 ? sender.FromName : context.ClinicName;
        var email = new MimeMessage
        {
            Subject = message.Subject ?? context.ClinicName,
            MessageId = MimeUtils.GenerateMessageId(DomainOf(sender.FromAddress)),
        };
        email.From.Add(new MailboxAddress(fromName, sender.FromAddress));
        // MC-04 D5: con el correo de la plataforma, la respuesta va a la clínica.
        if (sender.ReplyTo is { } replyTo && MailboxAddress.TryParse(replyTo, out var replyAddress)) email.ReplyTo.Add(replyAddress);
        email.To.Add(to);

        var body = new BodyBuilder
        {
            TextBody = $"{message.Message}\n\n--\n{Footer}",
            HtmlBody = Html(message.Message, context.ClinicName),
        };
        email.Body = body.ToMessageBody();
        return email;
    }

    /// <summary>El texto del mensaje en HTML: el nombre de la clínica arriba, los enlaces clicables y el pie.</summary>
    public static string Html(string text, string clinicName)
    {
        var paragraphs = WebUtility.HtmlEncode(text.Replace("\r\n", "\n"));
        paragraphs = Links.Replace(paragraphs, match => $"<a href=\"{match.Value}\">{match.Value}</a>");
        paragraphs = paragraphs.Replace("\n", "<br>\n");
        return $"""
            <!doctype html>
            <html lang="es"><body style="margin:0;padding:24px;background:#f5f6f8;font-family:Arial,Helvetica,sans-serif;color:#1f2937;line-height:1.5">
            <div style="max-width:560px;margin:0 auto;background:#ffffff;border-radius:8px;padding:24px">
            <p style="margin:0 0 16px;font-size:18px;font-weight:bold">{WebUtility.HtmlEncode(clinicName)}</p>
            <p style="margin:0 0 16px">{paragraphs}</p>
            <p style="margin:24px 0 0;font-size:12px;color:#6b7280">{Footer}</p>
            </div></body></html>
            """;
    }

    private static string DomainOf(string address)
    {
        var at = address.LastIndexOf('@');
        return at >= 0 && at < address.Length - 1 ? address[(at + 1)..] : "clinicapp.local";
    }
}

/// <summary>
/// Desarrollo y pruebas (<c>Messaging:Email:Provider = log</c>): escribe el correo en el log en lugar de enviarlo.
/// Fuera de desarrollo no escribe el contenido (puede tener un enlace para elegir la contraseña).
/// </summary>
public sealed class LogEmailChannel(IHostEnvironment environment, ILogger<LogEmailChannel> logger) : IMessageChannel
{
    public string Channel => MessageChannels.Email;

    public Task<ChannelResult> SendAsync(OutboundMessage message, SendContext context, CancellationToken cancellationToken)
    {
        if (environment.IsDevelopment())
        {
            logger.LogInformation("Correo (solo desarrollo, no se envía)\nPara: {To}\nAsunto: {Subject}\n{Body}",
                message.Recipient, message.Subject, message.Message);
        }
        else
        {
            logger.LogWarning("Messaging:Email:Provider es \"log\": el correo \"{Subject}\" no se envió.", message.Subject);
        }

        return Task.FromResult(new ChannelResult($"log-{message.Id:N}"));
    }
}

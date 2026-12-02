using System.Collections.Concurrent;
using ClinicApp.Api.Modules.Messaging;
using ClinicApp.Api.Modules.Messaging.Channels;

namespace ClinicApp.Api.Tests.Infrastructure;

/// <summary>
/// Canal de correo en memoria para las pruebas: guarda lo que "envía" y, para un destinatario, falla a pedido. La
/// falla es por destinatario para no afectar los mensajes de otras pruebas que comparten la base.
/// </summary>
public sealed class FakeMessageChannel : IMessageChannel
{
    private readonly ConcurrentDictionary<string, Exception> _failures = new(StringComparer.OrdinalIgnoreCase);

    public string Channel => MessageChannels.Email;

    /// <summary>Lo enviado, en orden.</summary>
    public ConcurrentQueue<OutboundMessage> Sent { get; } = new();

    /// <summary>Desde ahora, todo envío a <paramref name="recipient"/> lanza <paramref name="exception"/>.</summary>
    public void FailFor(string recipient, Exception exception) => _failures[recipient] = exception;

    public void Recover(string recipient) => _failures.TryRemove(recipient, out _);

    public int SentCount(Guid messageId) => Sent.Count(message => message.Id == messageId);

    /// <summary>Con qué se envió cada mensaje (MC-04: el correo de la clínica o el de la plataforma).</summary>
    public ConcurrentDictionary<Guid, SendContext> Contexts { get; } = new();

    public Task<ChannelResult> SendAsync(OutboundMessage message, SendContext context, CancellationToken cancellationToken)
    {
        if (_failures.TryGetValue(message.Recipient, out var exception)) throw exception;
        Sent.Enqueue(message);
        Contexts[message.Id] = context;
        return Task.FromResult(new ChannelResult($"fake-{message.Id:N}"));
    }
}

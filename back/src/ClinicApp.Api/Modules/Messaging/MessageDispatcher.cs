using ClinicApp.Api.Common;
using ClinicApp.Api.Data;
using ClinicApp.Api.Modules.Appointments;
using ClinicApp.Api.Modules.Messaging.Channels;
using Microsoft.EntityFrameworkCore;

namespace ClinicApp.Api.Modules.Messaging;

/// <summary>
/// Tarea en segundo plano del servicio de mensajería. Corre cada <c>Messaging:DispatchIntervalSeconds</c> (10 s), o en
/// el momento en que se guarda un mensaje (<see cref="Wake"/>):
/// <list type="number">
/// <item><b>Recordatorios:</b> crea uno para cada cita programada o confirmada que empieza dentro de
/// <c>Messaging:ReminderHoursBefore</c> (24 h), salvo que se haya agendado o reprogramado cuando ya faltaba menos
/// (MSG-01, C8: basta con la confirmación o el aviso de cambio).</item>
/// <item><b>Envío:</b> toma las pendientes de a una con <c>FOR UPDATE SKIP LOCKED</c> (dos procesos nunca envían la
/// misma, C15). Un error reintentable se reintenta a 1 y 5 minutos; al tercer intento, o con un error definitivo,
/// queda <c>fallida</c>. Un correo con enlace vencido no se envía.</item>
/// </list>
/// <see cref="RunOnceAsync"/> es una vuelta; las pruebas la llaman directamente.
/// </summary>
public class MessageDispatcher(
    IServiceScopeFactory scopes, IEnumerable<IMessageChannel> channels, MessagingSettings settings, ClinicClock clock,
    ILogger<MessageDispatcher> logger) : BackgroundService
{
    public const string ExpiredError = "El enlace venció antes de enviarse";
    private const int BatchSize = 50;

    private readonly Dictionary<string, IMessageChannel> _channels = channels.ToDictionary(channel => channel.Channel);

    // Una vuelta a la vez, aunque las pruebas la llamen mientras corre la del temporizador.
    private readonly SemaphoreSlim _running = new(1, 1);
    private readonly SemaphoreSlim _wake = new(0, 1);
    private long _wakeSignals;

    /// <summary>Cuántas veces se pidió una vuelta inmediata (para las pruebas).</summary>
    public long WakeSignals => Interlocked.Read(ref _wakeSignals);

    /// <summary>Pide una vuelta ya: se guardó un mensaje nuevo. Si el despachador no corre en este proceso, no hace nada.</summary>
    public void Wake()
    {
        Interlocked.Increment(ref _wakeSignals);
        if (_wake.CurrentCount > 0) return;
        try
        {
            _wake.Release();
        }
        catch (SemaphoreFullException)
        {
            // Otra señal se adelantó: la vuelta ya está pedida.
        }
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!settings.RunDispatcher) return;

        var interval = TimeSpan.FromSeconds(settings.DispatchIntervalSeconds);
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await _wake.WaitAsync(interval, stoppingToken);
                await RunOnceAsync(stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                return;
            }
            catch (Exception exception)
            {
                logger.LogError(exception, "Falló una vuelta del envío de mensajes; se reintenta en la siguiente.");
            }
        }
    }

    /// <summary>Una vuelta: crea los recordatorios que tocan y envía las pendientes. Devuelve cuántas se enviaron.</summary>
    public async Task<int> RunOnceAsync(CancellationToken cancellationToken)
    {
        await _running.WaitAsync(cancellationToken);
        try
        {
            await using var scope = scopes.CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();

            if (settings.PatientMessagingEnabled)
            {
                await CreateRemindersAsync(db, scope.ServiceProvider.GetRequiredService<IMessagingService>(), cancellationToken);
            }
            return await SendPendingAsync(db, cancellationToken);
        }
        finally
        {
            _running.Release();
        }
    }

    private async Task CreateRemindersAsync(AppDbContext db, IMessagingService messaging, CancellationToken cancellationToken)
    {
        // MSG-02, P4: si la clínica no envía recordatorios, ni se buscan las citas.
        if (!await db.MessageTemplates.AnyAsync(template => template.Type == MessageTypes.Recordatorio && template.Active, cancellationToken)) return;

        var now = clock.UtcNow;
        var hours = settings.ReminderHoursBefore;
        var until = now.AddHours(hours);

        var due = await db.Appointments.AsNoTracking()
            .Where(appointment => (appointment.Status == AppointmentStatuses.Programada || appointment.Status == AppointmentStatuses.Confirmada)
                && appointment.Start > now && appointment.Start <= until
                && !db.OutboundMessages.Any(message => message.AppointmentId == appointment.Id
                    && message.AppointmentStart == appointment.Start
                    && message.Status != MessageStatuses.Descartada
                    && (message.Type == MessageTypes.Recordatorio
                        || ((message.Type == MessageTypes.Confirmacion || message.Type == MessageTypes.Reprogramacion)
                            && message.CreatedAt > appointment.Start.AddHours(-hours)))))
            .ToListAsync(cancellationToken);

        foreach (var appointment in due)
        {
            await messaging.EnqueueAsync(new AppointmentMessageRequest(MessageTypes.Recordatorio, appointment), cancellationToken);
        }

        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException exception) when (exception.InnerException is Npgsql.PostgresException { SqlState: Npgsql.PostgresErrorCodes.UniqueViolation })
        {
            // Otro despachador (otro proceso, A2) creó los mismos recordatorios al mismo tiempo: ya existen.
            logger.LogDebug("Otro proceso creó los mismos recordatorios; se omiten.");
        }
        finally
        {
            db.ChangeTracker.Clear();
        }
    }

    private async Task<int> SendPendingAsync(AppDbContext db, CancellationToken cancellationToken)
    {
        var context = new SendContext(
            await db.Institutions.AsNoTracking().Select(entry => entry.Name).Where(name => name != "").FirstOrDefaultAsync(cancellationToken)
            ?? "ClinicApp");

        var sent = 0;
        for (var processed = 0; processed < BatchSize; processed++)
        {
            // Uno por transacción: el estado queda guardado apenas el proveedor responde.
            await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
            var now = clock.UtcNow;
            var message = await db.OutboundMessages
                .FromSql($"""
                    SELECT * FROM outbound_messages
                    WHERE status = 'pendiente' AND next_attempt_at <= {now}
                    ORDER BY next_attempt_at, created_at
                    LIMIT 1
                    FOR UPDATE SKIP LOCKED
                    """)
                .FirstOrDefaultAsync(cancellationToken);
            if (message is null) break;

            if (await SendAsync(message, context, now, cancellationToken)) sent++;
            await db.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            db.ChangeTracker.Clear();
        }

        return sent;
    }

    private async Task<bool> SendAsync(OutboundMessage message, SendContext context, DateTime now, CancellationToken cancellationToken)
    {
        if (message.ExpiresAt is { } expiresAt && expiresAt <= now)
        {
            Fail(message, now, ExpiredError, "expired");
            return false;
        }

        if (!_channels.TryGetValue(message.Channel, out var channel))
        {
            Fail(message, now, $"El canal «{message.Channel}» no está configurado.", "channel");
            return false;
        }

        message.Attempts++;
        try
        {
            var result = await channel.SendAsync(message, context, cancellationToken);
            message.Status = MessageStatuses.Enviada;
            message.SentAt = clock.UtcNow;
            message.ProviderMessageId = result.ProviderMessageId;
            message.Error = null;
            message.ErrorCode = null;
            return true;
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            var retryable = exception is not ChannelException { Retryable: false };
            message.Error = exception.Message.Length <= 500 ? exception.Message : exception.Message[..500];
            message.ErrorCode = (exception as ChannelException)?.Code;
            if (!retryable || message.Attempts >= settings.MaxAttempts)
            {
                message.Status = MessageStatuses.Fallida;
                message.SentAt = clock.UtcNow;
            }
            else
            {
                message.NextAttemptAt = now.AddMinutes(settings.RetryDelaysMinutes[message.Attempts - 1]);
            }
            logger.LogWarning(exception, "No se pudo enviar el mensaje {MessageId} por {Channel} (intento {Attempt}).",
                message.Id, message.Channel, message.Attempts);
            return false;
        }
    }

    private static void Fail(OutboundMessage message, DateTime now, string error, string code)
    {
        message.Status = MessageStatuses.Fallida;
        message.SentAt = now;
        message.Error = error;
        message.ErrorCode = code;
    }
}

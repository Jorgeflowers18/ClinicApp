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
/// queda <c>fallida</c>. Un correo con enlace vencido no se envía. Un WhatsApp fallido pasa a correo si hay regla
/// (MSG-03, <c>fallo_envio</c>), en la misma transacción.</item>
/// <item><b>Plantillas de WhatsApp</b> (solo con <c>cloud</c>, fuera de <see cref="RunOnceAsync"/>): se sincronizan con
/// Meta una vez al día (MSG-03, W3).</item>
/// </list>
/// <see cref="RunOnceAsync"/> es una vuelta; las pruebas la llaman directamente.
/// </summary>
public class MessageDispatcher(
    IServiceScopeFactory scopes, IEnumerable<IMessageChannel> channels, MessagingSettings settings, TimeProvider time,
    ILogger<MessageDispatcher> logger) : BackgroundService
{
    public const string ExpiredError = "El enlace venció antes de enviarse";
    private const int BatchSize = 50;

    private readonly Dictionary<string, IMessageChannel> _channels = channels.ToDictionary(channel => channel.Channel);

    // Una vuelta a la vez, aunque las pruebas la llamen mientras corre la del temporizador.
    private readonly SemaphoreSlim _running = new(1, 1);
    private readonly SemaphoreSlim _wake = new(0, 1);
    private long _wakeSignals;
    private DateTime _lastTemplateSync = DateTime.MinValue;
    private static readonly TimeSpan TemplateSyncInterval = TimeSpan.FromHours(24);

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
                await SyncTemplatesIfDueAsync(stoppingToken);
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

    private DateTime UtcNow => time.GetUtcNow().UtcDateTime;

    /// <summary>
    /// Una vuelta: crea los recordatorios que tocan y envía las pendientes. Devuelve cuántas se enviaron. Recorre las
    /// clínicas de a una (MC-01): cada una con su clínica fijada en <see cref="Common.Tenancy.TenantContext"/>, así sus
    /// mensajes salen con sus plantillas, su nombre y su hora.
    /// </summary>
    public async Task<int> RunOnceAsync(CancellationToken cancellationToken)
    {
        await _running.WaitAsync(cancellationToken);
        try
        {
            var sent = 0;
            foreach (var institutionId in await InstitutionIdsAsync(cancellationToken))
            {
                await using var scope = scopes.CreateAsyncScope();
                scope.ServiceProvider.GetRequiredService<Common.Tenancy.TenantContext>().Use(institutionId);
                var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
                // MC-04: cada clínica con sus canales.
                var clinic = await scope.ServiceProvider.GetRequiredService<ChannelSettingsProvider>().GetAsync(cancellationToken);

                if (clinic.PatientMessagingEnabled)
                {
                    await CreateRemindersAsync(db, scope.ServiceProvider.GetRequiredService<IMessagingService>(), cancellationToken);
                }
                sent += await SendPendingAsync(db, scope.ServiceProvider.GetRequiredService<IMessagingService>(), clinic, cancellationToken);
            }
            return sent;
        }
        finally
        {
            _running.Release();
        }
    }

    /// <summary>Todas las clínicas: también las desactivadas, para no dejar mensajes de ellas a medio enviar.</summary>
    private async Task<List<Guid>> InstitutionIdsAsync(CancellationToken cancellationToken)
    {
        await using var scope = scopes.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<AppDbContext>().Institutions.AsNoTracking()
            .OrderBy(institution => institution.CreatedAt).Select(institution => institution.Id).ToListAsync(cancellationToken);
    }

    /// <summary>W3: una vez al día trae de Meta el estado y el texto de las plantillas de WhatsApp.</summary>
    private async Task SyncTemplatesIfDueAsync(CancellationToken cancellationToken)
    {
        // En el modo log (D10) no hay nada que consultar; las clínicas sin WhatsApp se saltan en SyncAsync.
        if (settings.WhatsApp.IsLog || UtcNow - _lastTemplateSync < TemplateSyncInterval) return;
        _lastTemplateSync = UtcNow;
        try
        {
            foreach (var institutionId in await InstitutionIdsAsync(cancellationToken))
            {
                await using var scope = scopes.CreateAsyncScope();
                scope.ServiceProvider.GetRequiredService<Common.Tenancy.TenantContext>().Use(institutionId);
                await scope.ServiceProvider.GetRequiredService<WhatsAppTemplateSync>().SyncAsync(cancellationToken);
            }
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            logger.LogWarning(exception, "No se pudieron sincronizar las plantillas de WhatsApp; se reintenta mañana o con el botón.");
        }
    }

    private async Task CreateRemindersAsync(AppDbContext db, IMessagingService messaging, CancellationToken cancellationToken)
    {
        // MSG-02, P4: si la clínica no envía recordatorios, ni se buscan las citas.
        if (!await db.MessageTemplates.AnyAsync(template => template.Type == MessageTypes.Recordatorio && template.Active, cancellationToken)) return;

        var now = UtcNow;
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

    private async Task<int> SendPendingAsync(AppDbContext db, IMessagingService messaging, ClinicChannels clinic, CancellationToken cancellationToken)
    {
        // A los pacientes, con los canales de la clínica; al personal, con el correo de la plataforma (MC-04 D4).
        var patients = new SendContext(clinic.ClinicName, clinic.PatientEmail, clinic.WhatsApp);
        var staff = new SendContext(clinic.ClinicName, clinic.PlatformEmail);

        var sent = 0;
        for (var processed = 0; processed < BatchSize; processed++)
        {
            // Uno por transacción: el estado queda guardado apenas el proveedor responde.
            await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
            var now = UtcNow;
            var message = await db.OutboundMessages
                .FromSql($"""
                    SELECT * FROM outbound_messages
                    WHERE institution_id = {db.CurrentInstitutionId} AND status = 'pendiente' AND next_attempt_at <= {now}
                    ORDER BY next_attempt_at, created_at
                    LIMIT 1
                    FOR UPDATE SKIP LOCKED
                    """)
                .IgnoreQueryFilters()
                .FirstOrDefaultAsync(cancellationToken);
            if (message is null) break;

            if (await SendAsync(message, message.UserId is null ? patients : staff, now, cancellationToken)) sent++;
            // MSG-03, W7: un WhatsApp que falló del todo sale por correo, si hay regla (la copia queda pendiente y se
            // envía en esta misma vuelta).
            if (message.Status == MessageStatuses.Fallida) await messaging.EnqueueFallbackAsync(message, cancellationToken);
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
            message.SentAt = UtcNow;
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
                message.SentAt = UtcNow;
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

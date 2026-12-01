using ClinicApp.Api.Common;
using ClinicApp.Api.Data;
using ClinicApp.Api.Modules.Appointments;
using Microsoft.EntityFrameworkCore;

namespace ClinicApp.Api.Modules.Messaging;

/// <summary>Qué se quiere enviar, sin canal: el servicio elige el canal y arma el texto.</summary>
public abstract record MessageRequest(string Type);

/// <summary>
/// Un aviso de una cita al paciente. <paramref name="PreviousStart"/>: solo en <c>reprogramacion_cita</c>, la hora que
/// el paciente conocía.
/// </summary>
public sealed record AppointmentMessageRequest(string Type, Appointment Appointment, DateTime? PreviousStart = null) : MessageRequest(Type);

/// <summary>Un correo al personal con el enlace para elegir la contraseña (recuperación o invitación).</summary>
public sealed record StaffEmailRequest(string Type, Guid UserId, string Link, DateTime LinkExpiresAt, TimeSpan LinkLifetime) : MessageRequest(Type);

/// <summary>Un envío fallido a un paciente, para el centro de alertas.</summary>
public sealed record FailedDelivery(Guid Id, Guid PatientId, Guid? AppointmentId, string Channel, string Type, DateTime? SentAt);

/// <summary>
/// La única entrada del resto de la aplicación al servicio de mensajería (MSG-00, A1). Nadie fuera de
/// <c>Modules/Messaging</c> lee ni escribe sus tablas.
/// </summary>
public interface IMessagingService
{
    /// <summary>
    /// Agrega el mensaje <c>pendiente</c> al <see cref="AppDbContext"/> de quien llama, que lo guarda junto con su
    /// cambio. Al guardarse, el despachador se despierta. Devuelve <c>null</c> si no corresponde enviar nada (sin
    /// canal configurado, el paciente no quiere avisos o no tiene cómo recibirlos).
    /// </summary>
    Task<OutboundMessage?> EnqueueAsync(MessageRequest request, CancellationToken cancellationToken);

    /// <summary>Marca como <c>descartada</c> (sin borrarlos) los avisos pendientes de una cita. Devuelve los descartados.</summary>
    Task<List<OutboundMessage>> DiscardPendingAsync(Guid appointmentId, string reason, CancellationToken cancellationToken);

    /// <summary>Envíos fallidos a pacientes desde <paramref name="since"/>, del más nuevo al más viejo.</summary>
    Task<List<FailedDelivery>> RecentFailuresAsync(DateTime since, CancellationToken cancellationToken);

    /// <summary>Mensajes a pacientes enviados entre dos instantes (UTC, el final excluido), para los reportes.</summary>
    Task<int> CountSentAsync(DateTime fromUtc, DateTime toUtc, CancellationToken cancellationToken);
}

public sealed class MessagingService(
    AppDbContext db, ClinicClock clock, MessagingSettings settings, MessageDispatcher dispatcher, ILogger<MessagingService> logger)
    : IMessagingService
{
    private bool _wakeOnSave;

    public Task<OutboundMessage?> EnqueueAsync(MessageRequest request, CancellationToken cancellationToken) => request switch
    {
        AppointmentMessageRequest appointment => EnqueueAppointmentAsync(appointment, cancellationToken),
        StaffEmailRequest staff => EnqueueStaffAsync(staff, cancellationToken),
        _ => throw new ArgumentOutOfRangeException(nameof(request)),
    };

    private async Task<OutboundMessage?> EnqueueAppointmentAsync(AppointmentMessageRequest request, CancellationToken cancellationToken)
    {
        var appointment = request.Appointment;
        if (!settings.PatientMessagingEnabled)
        {
            logger.LogInformation("No se registró el aviso {Type} de la cita {AppointmentId}: no hay ningún canal configurado (Messaging:*).",
                request.Type, appointment.Id);
            return null;
        }

        var patient = await db.Patients.AsNoTracking()
            .Where(entry => entry.Id == appointment.PatientId)
            .Select(entry => new { entry.FirstName, entry.LastName, entry.Phone, entry.Email, entry.NotificationsEnabled, entry.DeletedAt })
            .FirstOrDefaultAsync(cancellationToken);
        if (patient is null || !patient.NotificationsEnabled || patient.DeletedAt is not null) return null;

        if (ChannelSelector.ForPatient(settings, patient.Phone, patient.Email) is not { } destination) return null;

        // MSG-02, P4: una plantilla inactiva no se envía.
        if (await TemplateAsync(request.Type, destination.Channel, cancellationToken) is not { } template) return null;

        // El mismo aviso para la misma hora de la cita ya existe (por ejemplo, un recordatorio fallido): no se repite.
        // Los que se descartan en esta misma operación todavía figuran pendientes en la base, y no cuentan.
        var discardedNow = db.ChangeTracker.Entries<OutboundMessage>()
            .Where(entry => entry.Entity.Status == MessageStatuses.Descartada).Select(entry => entry.Entity.Id).ToList();
        if (await db.OutboundMessages.AnyAsync(message => message.AppointmentId == appointment.Id && message.Type == request.Type
                && message.AppointmentStart == appointment.Start && message.Status != MessageStatuses.Descartada
                && !discardedNow.Contains(message.Id), cancellationToken))
        {
            return null;
        }

        var professional = await db.Professionals.AsNoTracking()
            .Where(entry => entry.Id == appointment.ProfessionalId).Select(entry => new { entry.Name, entry.Specialty })
            .FirstOrDefaultAsync(cancellationToken);
        var room = appointment.RoomId is { } roomId
            ? await db.Rooms.AsNoTracking().Where(entry => entry.Id == roomId).Select(entry => entry.Name).FirstOrDefaultAsync(cancellationToken)
            : null;
        var treatment = appointment.TreatmentId is { } treatmentId
            ? await db.Treatments.AsNoTracking().Where(entry => entry.Id == treatmentId).Select(entry => entry.Name).FirstOrDefaultAsync(cancellationToken)
            : null;

        var values = TemplateRenderer.AppointmentValues(
            $"{patient.FirstName} {patient.LastName}".Trim(), await ClinicNameAsync(cancellationToken) ?? "", appointment.Start,
            professional?.Name ?? "", clock, request.PreviousStart, professional?.Specialty, room, treatment);

        return Add(new OutboundMessage
        {
            PatientId = appointment.PatientId,
            AppointmentId = appointment.Id,
            AppointmentStart = appointment.Start,
            Type = request.Type,
            Channel = destination.Channel,
            Recipient = destination.Recipient,
            TemplateId = template.Template.Id,
            Subject = template.Template.Subject is { } subject ? TemplateRenderer.Render(subject, values, template.Fallbacks) : null,
            Message = TemplateRenderer.Render(template.Template.Body, values, template.Fallbacks),
        });
    }

    private async Task<OutboundMessage?> EnqueueStaffAsync(StaffEmailRequest request, CancellationToken cancellationToken)
    {
        if (!settings.Email.Enabled)
        {
            logger.LogWarning("No hay proveedor de correo configurado (Messaging:Email:Provider): no se envió el correo {Type}.", request.Type);
            return null;
        }

        var user = await db.Users.AsNoTracking()
            .Where(entry => entry.Id == request.UserId).Select(entry => new { entry.Name, entry.Email })
            .FirstOrDefaultAsync(cancellationToken);
        if (user is null || ChannelSelector.ForStaff(settings, user.Email) is not { } destination) return null;

        if (await TemplateAsync(request.Type, destination.Channel, cancellationToken) is not { } template)
        {
            logger.LogError("No existe la plantilla {Type} por {Channel}: no se envió el correo.", request.Type, destination.Channel);
            return null;
        }

        var values = new Dictionary<string, string>
        {
            [TemplateRenderer.UserName] = user.Name,
            [TemplateRenderer.ClinicName] = await ClinicNameAsync(cancellationToken) ?? "",
            [TemplateRenderer.Link] = request.Link,
            [TemplateRenderer.Validity] = TemplateRenderer.FormatDuration(request.LinkLifetime),
        };

        return Add(new OutboundMessage
        {
            UserId = request.UserId,
            Type = request.Type,
            Channel = destination.Channel,
            Recipient = destination.Recipient,
            TemplateId = template.Template.Id,
            Subject = template.Template.Subject is { } subject ? TemplateRenderer.Render(subject, values, template.Fallbacks) : null,
            Message = TemplateRenderer.Render(template.Template.Body, values, template.Fallbacks),
            ExpiresAt = request.LinkExpiresAt,
        });
    }

    private sealed record LoadedTemplate(MessageTemplate Template, IReadOnlyDictionary<string, string> Fallbacks);

    /// <summary>La plantilla activa del tipo y canal, con los textos de respaldo de sus variables; <c>null</c> si no hay.</summary>
    private async Task<LoadedTemplate?> TemplateAsync(string type, string channel, CancellationToken cancellationToken)
    {
        var template = await db.MessageTemplates.AsNoTracking()
            .FirstOrDefaultAsync(entry => entry.Type == type && entry.Channel == channel, cancellationToken);
        if (template is null || !template.Active)
        {
            logger.LogInformation("No se registró el mensaje {Type} por {Channel}: la plantilla no existe o está inactiva.", type, channel);
            return null;
        }

        var fallbacks = await db.MessageVariables.AsNoTracking()
            .Where(variable => variable.Fallback != null)
            .ToDictionaryAsync(variable => variable.Token, variable => variable.Fallback!, cancellationToken);
        return new LoadedTemplate(template, fallbacks);
    }

    public async Task<List<OutboundMessage>> DiscardPendingAsync(Guid appointmentId, string reason, CancellationToken cancellationToken)
    {
        var pending = await db.OutboundMessages
            .Where(message => message.AppointmentId == appointmentId && message.Status == MessageStatuses.Pendiente)
            .ToListAsync(cancellationToken);
        var now = clock.UtcNow;
        foreach (var message in pending)
        {
            message.Status = MessageStatuses.Descartada;
            message.Error = reason;
            message.SentAt = now;
        }
        return pending;
    }

    public Task<List<FailedDelivery>> RecentFailuresAsync(DateTime since, CancellationToken cancellationToken) =>
        db.OutboundMessages.AsNoTracking()
            .Where(message => message.PatientId != null && message.Status == MessageStatuses.Fallida && message.SentAt >= since)
            .OrderByDescending(message => message.SentAt)
            .Select(message => new FailedDelivery(message.Id, message.PatientId!.Value, message.AppointmentId, message.Channel, message.Type, message.SentAt))
            .ToListAsync(cancellationToken);

    public Task<int> CountSentAsync(DateTime fromUtc, DateTime toUtc, CancellationToken cancellationToken) =>
        db.OutboundMessages.CountAsync(message => message.PatientId != null && message.Status == MessageStatuses.Enviada
            && message.SentAt >= fromUtc && message.SentAt < toUtc, cancellationToken);

    private OutboundMessage Add(OutboundMessage message)
    {
        message.Id = Guid.CreateVersion7();
        message.Status = MessageStatuses.Pendiente;
        message.CreatedAt = clock.UtcNow;
        message.NextAttemptAt = message.CreatedAt;
        if (message.Message.Length > 2000) message.Message = message.Message[..2000];
        if (message.Subject is { Length: > 200 }) message.Subject = message.Subject[..200];
        db.OutboundMessages.Add(message);

        // C5: al guardarse, el despachador lo envía en el momento (no espera su vuelta de 10 s).
        if (!_wakeOnSave)
        {
            db.SavedChanges += (_, _) => dispatcher.Wake();
            _wakeOnSave = true;
        }
        return message;
    }

    private Task<string?> ClinicNameAsync(CancellationToken cancellationToken) =>
        db.Institutions.AsNoTracking().Select(entry => entry.Name).Where(name => name != "").FirstOrDefaultAsync(cancellationToken);
}

/// <summary>
/// Despierta al despachador cuando se confirma una transacción que guardó mensajes (MSG-01, C5). Sin esto, un
/// mensaje guardado dentro de una transacción (crear una cita, crear una cuenta) esperaría la siguiente vuelta: al
/// guardarse todavía no lo ve otro proceso.
/// </summary>
public sealed class MessagingCommitInterceptor(MessageDispatcher dispatcher) : Microsoft.EntityFrameworkCore.Diagnostics.DbTransactionInterceptor
{
    public override void TransactionCommitted(System.Data.Common.DbTransaction transaction, Microsoft.EntityFrameworkCore.Diagnostics.TransactionEndEventData eventData) =>
        WakeIfMessages(eventData.Context);

    public override Task TransactionCommittedAsync(
        System.Data.Common.DbTransaction transaction, Microsoft.EntityFrameworkCore.Diagnostics.TransactionEndEventData eventData, CancellationToken cancellationToken = default)
    {
        WakeIfMessages(eventData.Context);
        return Task.CompletedTask;
    }

    private void WakeIfMessages(DbContext? context)
    {
        if (context?.ChangeTracker.Entries<OutboundMessage>().Any(entry => entry.Entity.Status == MessageStatuses.Pendiente) == true)
            dispatcher.Wake();
    }
}

/// <summary>Elige el canal y la dirección del destinatario entre los canales configurados.</summary>
public static class ChannelSelector
{
    /// <summary>
    /// Pacientes: por ahora solo el correo (WhatsApp llega en MSG-03; el SMS ya no se usa). Sin canal: <c>null</c>.
    /// </summary>
    public static (string Channel, string Recipient)? ForPatient(MessagingSettings settings, string? phone, string? email) =>
        settings.Email.Enabled && !string.IsNullOrWhiteSpace(email) ? (MessageChannels.Email, email.Trim()) : null;

    /// <summary>Personal: siempre por correo.</summary>
    public static (string Channel, string Recipient)? ForStaff(MessagingSettings settings, string? email) =>
        settings.Email.Enabled && !string.IsNullOrWhiteSpace(email) ? (MessageChannels.Email, email.Trim()) : null;
}

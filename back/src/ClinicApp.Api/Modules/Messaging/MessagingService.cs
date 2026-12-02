using System.Text.RegularExpressions;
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

/// <summary>Una plantilla de WhatsApp rechazada o pausada en Meta, para el centro de alertas (MSG-03, W15).</summary>
public sealed record TemplateProblem(Guid Id, string Name, string Type, string Status, string? Reason, DateTime? SyncedAt);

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

    /// <summary>
    /// MSG-03, W7 y W8 (<c>fallo_envio</c>): la copia por correo de un WhatsApp que falló del todo, con
    /// <c>fallback_of_id</c> y la regla. <c>null</c> si no corresponde (sin regla activa, sin correo, plantilla de
    /// correo inactiva, ya tiene copia, o la cita se canceló o cambió de horario).
    /// </summary>
    Task<OutboundMessage?> EnqueueFallbackAsync(OutboundMessage failed, CancellationToken cancellationToken);

    /// <summary>Marca como <c>descartada</c> (sin borrarlos) los avisos pendientes de una cita. Devuelve los descartados.</summary>
    Task<List<OutboundMessage>> DiscardPendingAsync(Guid appointmentId, string reason, CancellationToken cancellationToken);

    /// <summary>
    /// Envíos fallidos a pacientes desde <paramref name="since"/>, del más nuevo al más viejo. No incluye los
    /// WhatsApp que ya tienen su copia por correo.
    /// </summary>
    Task<List<FailedDelivery>> RecentFailuresAsync(DateTime since, CancellationToken cancellationToken);

    /// <summary>Mensajes a pacientes enviados (también entregados o leídos) entre dos instantes (UTC, el final excluido).</summary>
    Task<int> CountSentAsync(DateTime fromUtc, DateTime toUtc, CancellationToken cancellationToken);

    /// <summary>Plantillas de WhatsApp rechazadas o pausadas en Meta (W15).</summary>
    Task<List<TemplateProblem>> TemplateProblemsAsync(CancellationToken cancellationToken);
}

public sealed partial class MessagingService(
    AppDbContext db, ClinicClock clock, MessagingSettings settings, ChannelSettingsProvider channelSettings, MessageDispatcher dispatcher,
    ILogger<MessagingService> logger)
    : IMessagingService
{
    private bool _wakeOnSave;
    private IReadOnlyDictionary<string, string>? _fallbacks;

    public Task<OutboundMessage?> EnqueueAsync(MessageRequest request, CancellationToken cancellationToken) => request switch
    {
        AppointmentMessageRequest appointment => EnqueueAppointmentAsync(appointment, cancellationToken),
        StaffEmailRequest staff => EnqueueStaffAsync(staff, cancellationToken),
        _ => throw new ArgumentOutOfRangeException(nameof(request)),
    };

    private sealed record PatientContact(string Name, string Phone, string Email);

    private async Task<OutboundMessage?> EnqueueAppointmentAsync(AppointmentMessageRequest request, CancellationToken cancellationToken)
    {
        var appointment = request.Appointment;
        // MC-04 D6: los canales de la clínica de la cita.
        var channels = await channelSettings.GetAsync(cancellationToken);
        if (!channels.PatientMessagingEnabled)
        {
            logger.LogInformation("No se registró el aviso {Type} de la cita {AppointmentId}: la clínica no tiene ningún canal configurado.",
                request.Type, appointment.Id);
            return null;
        }

        if (await PatientAsync(appointment.PatientId, cancellationToken) is not { } patient) return null;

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

        var values = await AppointmentValuesAsync(appointment, appointment.Start, request.PreviousStart, patient.Name, cancellationToken);

        // W9: sin WhatsApp, el correo es el canal principal y no se aplica ninguna regla.
        if (channels.WhatsApp is null) return await EmailAsync(request.Type, appointment, appointment.Start, patient, values, null, null, cancellationToken);

        string trigger;
        if (PhoneNumbers.ToWhatsApp(patient.Phone) is not { } phone)
        {
            trigger = ContingencyTriggers.SinDestinatario;
        }
        else if (await LoadTemplateAsync(request.Type, MessageChannels.WhatsApp, cancellationToken) is { Active: true, ProviderStatus: ProviderStatuses.Aprobada } whatsApp)
        {
            var message = await WhatsAppMessageAsync(whatsApp, values, phone, cancellationToken);
            message.PatientId = appointment.PatientId;
            message.AppointmentId = appointment.Id;
            message.AppointmentStart = appointment.Start;
            message.Type = request.Type;
            return Add(message);
        }
        else
        {
            trigger = ContingencyTriggers.PlantillaNoDisponible;
        }

        // W7: WhatsApp no se puede usar; si hay regla, sale por correo con la regla anotada (W8).
        if (await RuleAsync(trigger, request.Type, cancellationToken) is not { } rule)
        {
            logger.LogInformation("No se registró el aviso {Type} de la cita {AppointmentId}: WhatsApp no se puede usar ({Trigger}) y no hay regla activa.",
                request.Type, appointment.Id, trigger);
            return null;
        }
        return await EmailAsync(request.Type, appointment, appointment.Start, patient, values, rule.Id, null, cancellationToken);
    }

    public async Task<OutboundMessage?> EnqueueFallbackAsync(OutboundMessage failed, CancellationToken cancellationToken)
    {
        if (failed.Channel != MessageChannels.WhatsApp || failed.PatientId is not { } patientId || failed.AppointmentId is not { } appointmentId) return null;
        if (await db.OutboundMessages.AnyAsync(message => message.FallbackOfId == failed.Id, cancellationToken)) return null;
        if (await RuleAsync(ContingencyTriggers.FalloEnvio, failed.Type, cancellationToken) is not { } rule) return null;

        var appointment = await db.Appointments.AsNoTracking().FirstOrDefaultAsync(entry => entry.Id == appointmentId, cancellationToken);
        if (appointment is null) return null;
        var start = failed.AppointmentStart ?? appointment.Start;
        // Lo mismo que al reenviar (MSG-01, C12): el aviso ya no corresponde si la cita se canceló, cambió de horario o
        // (el recordatorio) ya empezó.
        if (failed.Type != MessageTypes.Cancelacion
            && (appointment.Status == AppointmentStatuses.Cancelada || appointment.Start != start
                || (failed.Type == MessageTypes.Recordatorio && appointment.Start <= clock.UtcNow)))
        {
            return null;
        }

        if (await PatientAsync(patientId, cancellationToken) is not { } patient) return null;

        // El aviso de cambio lleva la hora que el paciente conocía cuando se armó: la del último aviso aceptado antes.
        DateTime? previousStart = null;
        if (failed.Type == MessageTypes.Reprogramacion)
        {
            previousStart = await db.OutboundMessages.AsNoTracking()
                .Where(message => message.AppointmentId == appointmentId && message.CreatedAt < failed.CreatedAt
                    && MessageStatuses.Accepted.Contains(message.Status)
                    && (message.Type == MessageTypes.Confirmacion || message.Type == MessageTypes.Reprogramacion))
                .OrderByDescending(message => message.CreatedAt).Select(message => message.AppointmentStart)
                .FirstOrDefaultAsync(cancellationToken);
        }

        var values = await AppointmentValuesAsync(appointment, start, previousStart, patient.Name, cancellationToken);
        return await EmailAsync(failed.Type, appointment, start, patient, values, rule.Id, failed.Id, cancellationToken);
    }

    /// <summary>El aviso por correo, si el canal está configurado, el paciente tiene correo y la plantilla está activa.</summary>
    private async Task<OutboundMessage?> EmailAsync(
        string type, Appointment appointment, DateTime start, PatientContact patient, Dictionary<string, string> values,
        Guid? ruleId, Guid? fallbackOf, CancellationToken cancellationToken)
    {
        if ((await channelSettings.GetAsync(cancellationToken)).PatientEmail is null || string.IsNullOrWhiteSpace(patient.Email)) return null;
        // MSG-02, P4: una plantilla inactiva no se envía.
        if (await LoadTemplateAsync(type, MessageChannels.Email, cancellationToken) is not { Active: true } template)
        {
            logger.LogInformation("No se registró el aviso {Type} por correo: la plantilla no existe o está inactiva.", type);
            return null;
        }

        var fallbacks = await FallbacksAsync(cancellationToken);
        return Add(new OutboundMessage
        {
            PatientId = appointment.PatientId,
            AppointmentId = appointment.Id,
            AppointmentStart = start,
            Type = type,
            Channel = MessageChannels.Email,
            Recipient = patient.Email.Trim(),
            TemplateId = template.Id,
            Subject = template.Subject is { } subject ? TemplateRenderer.Render(subject, values, fallbacks) : null,
            Message = TemplateRenderer.Render(template.Body, values, fallbacks),
            ContingencyRuleId = ruleId,
            FallbackOfId = fallbackOf,
        });
    }

    [GeneratedRegex(@"\{\{(\d+)\}\}")]
    private static partial Regex WhatsAppPlaceholder();

    [GeneratedRegex(@"[\r\n\t]+|\s{4,}")]
    private static partial Regex WhatsAppInvalidSpacing();

    /// <summary>
    /// Un parámetro de WhatsApp: Meta no acepta saltos de línea, tabulaciones, más de 3 espacios seguidos ni un texto
    /// vacío. Vacío (por ejemplo, <c>[especialidad]</c> sin dato) va como "-".
    /// </summary>
    public static string WhatsAppParameter(string value)
    {
        var clean = WhatsAppInvalidSpacing().Replace(value, " ").Trim();
        return clean.Length == 0 ? "-" : clean;
    }

    /// <summary>
    /// Un mensaje de WhatsApp con la plantilla aprobada: <c>parameters</c> en el orden de
    /// <c>message_template_variables</c> y <c>message</c> con el texto completo (el de Meta con los valores).
    /// </summary>
    public async Task<OutboundMessage> WhatsAppMessageAsync(MessageTemplate template, IReadOnlyDictionary<string, string> values, string phone, CancellationToken cancellationToken)
    {
        var fallbacks = await FallbacksAsync(cancellationToken);
        var parameters = template.Variables.OrderBy(variable => variable.Position)
            .Select(variable => WhatsAppParameter(TemplateRenderer.Render(variable.VariableToken, values, fallbacks)))
            .ToList();
        return new OutboundMessage
        {
            Channel = MessageChannels.WhatsApp,
            Recipient = phone,
            TemplateId = template.Id,
            Parameters = parameters,
            ProviderTemplateName = template.ProviderTemplateName,
            ProviderTemplateLanguage = template.ProviderLanguage ?? settings.WhatsApp.Language,
            Message = WhatsAppPlaceholder().Replace(template.Body, match =>
                int.TryParse(match.Groups[1].Value, out var position) && position >= 1 && position <= parameters.Count ? parameters[position - 1] : match.Value),
        };
    }

    private async Task<OutboundMessage?> EnqueueStaffAsync(StaffEmailRequest request, CancellationToken cancellationToken)
    {
        // MC-04 D4: el correo al personal sale siempre con el de la plataforma.
        if (!settings.Email.Enabled)
        {
            logger.LogWarning("No hay correo de la plataforma (Messaging:Email:Provider): no se envió el correo {Type}.", request.Type);
            return null;
        }

        var user = await db.Users.AsNoTracking()
            .Where(entry => entry.Id == request.UserId).Select(entry => new { entry.Name, entry.Email })
            .FirstOrDefaultAsync(cancellationToken);
        if (user is null || string.IsNullOrWhiteSpace(user.Email)) return null;

        if (await LoadTemplateAsync(request.Type, MessageChannels.Email, cancellationToken) is not { } template)
        {
            logger.LogError("No existe la plantilla {Type} por correo: no se envió.", request.Type);
            return null;
        }

        var values = new Dictionary<string, string>
        {
            [TemplateRenderer.UserName] = user.Name,
            [TemplateRenderer.ClinicName] = await ClinicNameAsync(cancellationToken) ?? "",
            [TemplateRenderer.Link] = request.Link,
            [TemplateRenderer.Validity] = TemplateRenderer.FormatDuration(request.LinkLifetime),
        };
        var fallbacks = await FallbacksAsync(cancellationToken);

        return Add(new OutboundMessage
        {
            UserId = request.UserId,
            Type = request.Type,
            Channel = MessageChannels.Email,
            Recipient = user.Email.Trim(),
            TemplateId = template.Id,
            Subject = template.Subject is { } subject ? TemplateRenderer.Render(subject, values, fallbacks) : null,
            Message = TemplateRenderer.Render(template.Body, values, fallbacks),
            ExpiresAt = request.LinkExpiresAt,
        });
    }

    private async Task<PatientContact?> PatientAsync(Guid patientId, CancellationToken cancellationToken)
    {
        var patient = await db.Patients.AsNoTracking()
            .Where(entry => entry.Id == patientId)
            .Select(entry => new { entry.FirstName, entry.LastName, entry.Phone, entry.Email, entry.NotificationsEnabled, entry.DeletedAt })
            .FirstOrDefaultAsync(cancellationToken);
        if (patient is null || !patient.NotificationsEnabled || patient.DeletedAt is not null) return null;
        return new PatientContact($"{patient.FirstName} {patient.LastName}".Trim(), patient.Phone, patient.Email);
    }

    /// <summary>Los valores de las variables de una cita a la hora <paramref name="start"/>.</summary>
    private async Task<Dictionary<string, string>> AppointmentValuesAsync(
        Appointment appointment, DateTime start, DateTime? previousStart, string patientName, CancellationToken cancellationToken)
    {
        var professional = await db.Professionals.AsNoTracking()
            .Where(entry => entry.Id == appointment.ProfessionalId).Select(entry => new { entry.Name, entry.Specialty })
            .FirstOrDefaultAsync(cancellationToken);
        var room = appointment.RoomId is { } roomId
            ? await db.Rooms.AsNoTracking().Where(entry => entry.Id == roomId).Select(entry => entry.Name).FirstOrDefaultAsync(cancellationToken)
            : null;
        var treatment = appointment.TreatmentId is { } treatmentId
            ? await db.Treatments.AsNoTracking().Where(entry => entry.Id == treatmentId).Select(entry => entry.Name).FirstOrDefaultAsync(cancellationToken)
            : null;
        // MC-02 D12: la sede de la cita.
        var branch = await db.InstitutionBranches.AsNoTracking().Where(entry => entry.Id == appointment.BranchId)
            .Select(entry => new { entry.Name, entry.Address }).FirstOrDefaultAsync(cancellationToken);

        return TemplateRenderer.AppointmentValues(patientName, await ClinicNameAsync(cancellationToken) ?? "", start,
            professional?.Name ?? "", clock, previousStart, professional?.Specialty, room, treatment, branch?.Name, branch?.Address);
    }

    /// <summary>La plantilla del tipo y canal, con sus variables (activa o no).</summary>
    private Task<MessageTemplate?> LoadTemplateAsync(string type, string channel, CancellationToken cancellationToken) =>
        db.MessageTemplates.AsNoTracking().Include(template => template.Variables)
            .FirstOrDefaultAsync(template => template.Type == type && template.Channel == channel, cancellationToken);

    /// <summary>La regla activa WhatsApp → correo para el caso y el tipo (la del tipo antes que la de todos).</summary>
    private Task<MessageContingencyRule?> RuleAsync(string trigger, string type, CancellationToken cancellationToken) =>
        db.MessageContingencyRules.AsNoTracking()
            .Where(rule => rule.Active && rule.PrimaryChannel == MessageChannels.WhatsApp && rule.FallbackChannel == MessageChannels.Email
                && rule.Trigger == trigger && (rule.MessageType == type || rule.MessageType == null))
            .OrderBy(rule => rule.MessageType == null)
            .FirstOrDefaultAsync(cancellationToken);

    /// <summary>Los textos de respaldo del catálogo (<c>message_variables.fallback</c>).</summary>
    private async Task<IReadOnlyDictionary<string, string>> FallbacksAsync(CancellationToken cancellationToken) =>
        _fallbacks ??= await db.MessageVariables.AsNoTracking()
            .Where(variable => variable.Fallback != null)
            .ToDictionaryAsync(variable => variable.Token, variable => variable.Fallback!, cancellationToken);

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
            .Where(message => message.PatientId != null && message.Status == MessageStatuses.Fallida && message.SentAt >= since
                && !db.OutboundMessages.Any(copy => copy.FallbackOfId == message.Id))
            .OrderByDescending(message => message.SentAt)
            .Select(message => new FailedDelivery(message.Id, message.PatientId!.Value, message.AppointmentId, message.Channel, message.Type, message.SentAt))
            .ToListAsync(cancellationToken);

    public Task<int> CountSentAsync(DateTime fromUtc, DateTime toUtc, CancellationToken cancellationToken) =>
        db.OutboundMessages.CountAsync(message => message.PatientId != null && MessageStatuses.Accepted.Contains(message.Status)
            && message.SentAt >= fromUtc && message.SentAt < toUtc, cancellationToken);

    public Task<List<TemplateProblem>> TemplateProblemsAsync(CancellationToken cancellationToken) =>
        db.MessageTemplates.AsNoTracking()
            .Where(template => template.Channel == MessageChannels.WhatsApp
                && (template.ProviderStatus == ProviderStatuses.Rechazada || template.ProviderStatus == ProviderStatuses.Pausada))
            .OrderBy(template => template.Name)
            .Select(template => new TemplateProblem(template.Id, template.Name, template.Type, template.ProviderStatus!, template.ProviderStatusReason, template.ProviderSyncedAt))
            .ToListAsync(cancellationToken);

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
        db.Institutions.AsNoTracking().Where(entry => entry.Id == db.CurrentInstitutionId)
            .Select(entry => entry.Name).Where(name => name != "").FirstOrDefaultAsync(cancellationToken);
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

using ClinicApp.Api.Common;
using ClinicApp.Api.Data;
using ClinicApp.Api.Modules.Appointments;
using ClinicApp.Api.Modules.Auth;
using ClinicApp.Api.Modules.Patients;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace ClinicApp.Api.Modules.Messaging;

/// <summary>
/// Un mensaje a un paciente en el historial: la forma de <c>NotificationLog</c> del frontend, más el nombre del
/// paciente y el texto completo que se le envió. El destinatario (teléfono o correo) no se expone. MSG-03: cuándo se
/// entregó y se leyó (WhatsApp), el WhatsApp fallido del que es copia (<c>fallbackOfId</c>) y el caso de contingencia
/// por el que salió por correo (<c>contingency</c>: <c>fallo_envio</c>, <c>sin_destinatario</c> o
/// <c>plantilla_no_disponible</c>).
/// </summary>
public record MessageDto(
    Guid Id, Guid PatientId, string PatientName, Guid? AppointmentId, string Type, string Channel, string Status,
    DateTime? SentAt, string Message, DateTime? DeliveredAt, DateTime? ReadAt, Guid? FallbackOfId, string? Contingency)
{
    public static MessageDto FromEntity(OutboundMessage message, string patientName, string? contingency) =>
        new(message.Id, message.PatientId ?? Guid.Empty, patientName, message.AppointmentId, message.Type, message.Channel,
            message.Status, message.SentAt, message.Message, message.DeliveredAt, message.ReadAt, message.FallbackOfId, contingency);

    /// <summary>Convierte una página trayendo los nombres de sus pacientes en una sola consulta.</summary>
    public static async Task<List<MessageDto>> FromEntitiesAsync(
        IReadOnlyList<OutboundMessage> messages, AppDbContext db, CancellationToken cancellationToken)
    {
        var names = await db.PatientNamesAsync(messages.Select(message => message.PatientId ?? Guid.Empty), cancellationToken);
        var triggers = await TriggersAsync(db, cancellationToken);
        return messages.Select(message => FromEntity(message, names.GetValueOrDefault(message.PatientId ?? Guid.Empty, ""),
            message.ContingencyRuleId is { } rule ? triggers.GetValueOrDefault(rule) : null)).ToList();
    }

    /// <summary>El caso de cada regla de contingencia (son pocas y no cambian).</summary>
    public static Task<Dictionary<Guid, string>> TriggersAsync(AppDbContext db, CancellationToken cancellationToken) =>
        db.MessageContingencyRules.AsNoTracking().ToDictionaryAsync(rule => rule.Id, rule => rule.Trigger, cancellationToken);
}

public record MessageChannelSummaryDto(string Channel, int Sent, int Failed);

public record MessageContingencySummaryDto(string Trigger, int Count);

/// <summary>
/// Indicadores del historial: los mensajes a pacientes aceptados por el proveedor (<c>sent</c>: enviados, entregados
/// o leídos), entregados (también los leídos), leídos y fallidos; sin pendientes ni descartados. Por canal, para
/// comparar con la factura de Meta, y por caso de contingencia (MSG-03, W13).
/// </summary>
public record MessageSummaryDto(
    int Total, int Sent, int Delivered, int Read, int Failed, List<MessageChannelSummaryDto> ByChannel, List<MessageContingencySummaryDto> ByContingency);

/// <summary>
/// Historial de los mensajes a pacientes: /api/messaging/messages (antes /api/notifications, MSG-01 C16).
/// Los correos al personal no salen aquí: su contenido solo queda en la base (MSG-00, A7).
/// </summary>
[ApiController]
[Route("api/messaging/messages")]
[AnyAuthenticated]
public class MessagesController(AppDbContext db, ClinicClock clock, MessageDispatcher dispatcher) : ControllerBase
{
    private static readonly string[] Channels = [MessageChannels.Email, MessageChannels.Sms, MessageChannels.WhatsApp];
    private static readonly string[] ListedStatuses =
        [MessageStatuses.Enviada, MessageStatuses.Entregada, MessageStatuses.Leida, MessageStatuses.Fallida, MessageStatuses.Descartada];
    private static readonly string[] Finished = [.. MessageStatuses.Accepted, MessageStatuses.Fallida];

    /// <summary>
    /// GET /api/messaging/messages?appointmentId= → lista (sin paginar) de los avisos de una cita, enviados o fallidos.
    /// Cualquier sesión: el detalle de la cita lo ven todos.
    /// GET /api/messaging/messages?page&amp;pageSize&amp;search&amp;dateFrom&amp;dateTo&amp;channel&amp;status&amp;type&amp;id → historial
    /// paginado. Módulo <c>mensajeria</c>. search: nombre o cédula del paciente. Fechas inclusivas en hora de la clínica.
    /// channel (email, sms, whatsapp), status (enviada, entregada, leida, fallida, descartada) y type (los cuatro de citas): un valor
    /// desconocido da 400 en su campo. Sin <c>status</c>, los aceptados (enviados, entregados, leídos) y los fallidos. id: solo ese mensaje (el enlace
    /// de una alerta de envío fallido).
    /// </summary>
    [HttpGet]
    public async Task<IActionResult> List(
        [FromQuery] PageQuery query, [FromQuery] Guid? appointmentId, [FromQuery] string? dateFrom, [FromQuery] string? dateTo,
        [FromQuery] string? channel, [FromQuery] string? status, [FromQuery] string? type, [FromQuery] Guid? id,
        CancellationToken cancellationToken)
    {
        var patientMessages = db.OutboundMessages.AsNoTracking().Where(message => message.PatientId != null);
        var finished = patientMessages.Where(message => Finished.Contains(message.Status));

        if (appointmentId is not null)
        {
            var byAppointment = await finished.Where(message => message.AppointmentId == appointmentId)
                .OrderByDescending(message => message.SentAt).ToListAsync(cancellationToken);
            return Ok(await MessageDto.FromEntitiesAsync(byAppointment, db, cancellationToken));
        }

        // El historial es la pantalla de Mensajería: lo decide el módulo, no el rol base (ADM-03).
        if (!ModuleAuthorization.ModulesOf(User).Contains(AccessModules.Mensajeria)) return Forbid();

        ValidateDates(dateFrom, dateTo);
        if (!string.IsNullOrEmpty(channel) && !Channels.Contains(channel)) ModelState.AddModelError("channel", "Canal desconocido");
        if (!string.IsNullOrEmpty(status) && !ListedStatuses.Contains(status)) ModelState.AddModelError("status", "Estado desconocido");
        if (!string.IsNullOrEmpty(type) && !MessageTypes.Patient.Contains(type)) ModelState.AddModelError("type", "Tipo de mensaje desconocido");
        if (!ModelState.IsValid) return this.ValidationError(ModelState);

        var messages = string.IsNullOrEmpty(status) ? finished : patientMessages.Where(message => message.Status == status);
        if (id is not null) messages = messages.Where(message => message.Id == id);
        if (!string.IsNullOrEmpty(channel)) messages = messages.Where(message => message.Channel == channel);
        if (!string.IsNullOrEmpty(type)) messages = messages.Where(message => message.Type == type);

        messages = InRange(messages, dateFrom, dateTo);

        if (!string.IsNullOrWhiteSpace(query.Search))
        {
            var pattern = TextSearch.ContainsPattern(query.Search);
            var patients = db.Patients
                .Where(patient => EF.Functions.ILike(TextSearch.Unaccent(patient.FirstName + " " + patient.LastName), TextSearch.Unaccent(pattern))
                    || EF.Functions.ILike(patient.DocumentId, pattern))
                .Select(patient => (Guid?)patient.Id);
            messages = messages.Where(message => patients.Contains(message.PatientId));
        }

        var page = await messages.OrderByDescending(message => message.SentAt).ThenByDescending(message => message.Id).ToPagedResultAsync(query, cancellationToken);
        return Ok(new PagedResult<MessageDto>(
            await MessageDto.FromEntitiesAsync(page.Items, db, cancellationToken), page.Page, page.PageSize, page.TotalItems, page.TotalPages));
    }

    /// <summary>
    /// GET /api/messaging/messages/summary?dateFrom&amp;dateTo → <c>{ total, sent, delivered, read, failed, byChannel,
    /// byContingency }</c> de los mensajes a pacientes (sin pendientes ni descartados). Fechas opcionales, inclusivas
    /// en hora de la clínica (MSG-03, W13); 400 en su campo si no son válidas.
    /// </summary>
    [HttpGet("summary")]
    [RequireModule(AccessModules.Mensajeria)]
    public async Task<ActionResult<MessageSummaryDto>> Summary([FromQuery] string? dateFrom, [FromQuery] string? dateTo, CancellationToken cancellationToken)
    {
        ValidateDates(dateFrom, dateTo);
        if (!ModelState.IsValid) return this.ValidationError(ModelState);

        var messages = InRange(db.OutboundMessages.AsNoTracking().Where(message => message.PatientId != null && Finished.Contains(message.Status)), dateFrom, dateTo);
        var counts = await messages
            .GroupBy(message => new { message.Channel, message.Status, message.ContingencyRuleId })
            .Select(group => new { group.Key.Channel, group.Key.Status, group.Key.ContingencyRuleId, Count = group.Count() })
            .ToListAsync(cancellationToken);

        int Count(Func<string, bool> status) => counts.Where(row => status(row.Status)).Sum(row => row.Count);
        var triggers = await MessageDto.TriggersAsync(db, cancellationToken);
        var sent = Count(status => MessageStatuses.Accepted.Contains(status));
        var failed = Count(status => status == MessageStatuses.Fallida);
        return new MessageSummaryDto(
            sent + failed, sent,
            Count(status => status is MessageStatuses.Entregada or MessageStatuses.Leida),
            Count(status => status == MessageStatuses.Leida),
            failed,
            counts.GroupBy(row => row.Channel).OrderBy(group => group.Key)
                .Select(group => new MessageChannelSummaryDto(group.Key,
                    group.Where(row => MessageStatuses.Accepted.Contains(row.Status)).Sum(row => row.Count),
                    group.Where(row => row.Status == MessageStatuses.Fallida).Sum(row => row.Count)))
                .ToList(),
            counts.Where(row => row.ContingencyRuleId is { } rule && triggers.ContainsKey(rule))
                .GroupBy(row => triggers[row.ContingencyRuleId!.Value]).OrderBy(group => group.Key)
                .Select(group => new MessageContingencySummaryDto(group.Key, group.Sum(row => row.Count)))
                .ToList());
    }

    private void ValidateDates(string? dateFrom, string? dateTo)
    {
        var attribute = new IsoDateAttribute();
        if (!attribute.IsValid(dateFrom)) ModelState.AddModelError("dateFrom", "Fecha inválida (formato AAAA-MM-DD)");
        if (!attribute.IsValid(dateTo)) ModelState.AddModelError("dateTo", "Fecha inválida (formato AAAA-MM-DD)");
    }

    /// <summary>Por <c>sent_at</c>, entre dos días de la clínica (inclusivos).</summary>
    private IQueryable<OutboundMessage> InRange(IQueryable<OutboundMessage> messages, string? dateFrom, string? dateTo)
    {
        if (Validation.ParseDate(dateFrom) is { } from)
        {
            var start = clock.ToUtc(from, TimeOnly.MinValue);
            messages = messages.Where(message => message.SentAt >= start);
        }
        if (Validation.ParseDate(dateTo) is { } to)
        {
            var end = clock.ToUtc(to.AddDays(1), TimeOnly.MinValue);
            messages = messages.Where(message => message.SentAt < end);
        }
        return messages;
    }

    /// <summary>
    /// POST /api/messaging/messages/{id}/retry → vuelve a encolar un mensaje fallido, con los intentos en cero
    /// (MSG-01, C12). 404 si no existe o no es de un paciente. 409 si no está fallido, si la cita se canceló o cambió
    /// de horario, o si es un recordatorio de una cita que ya empezó.
    /// </summary>
    [HttpPost("{id:guid}/retry")]
    [RequireModule(AccessModules.Mensajeria)]
    public async Task<ActionResult<MessageDto>> Retry(Guid id, CancellationToken cancellationToken)
    {
        var message = await db.OutboundMessages.FirstOrDefaultAsync(entry => entry.Id == id && entry.PatientId != null, cancellationToken);
        if (message is null) return Problem(statusCode: StatusCodes.Status404NotFound, title: "Mensaje no encontrado");
        if (message.Status != MessageStatuses.Fallida) return RetryConflict("Solo se puede reenviar un mensaje fallido.");
        if (await db.OutboundMessages.AnyAsync(copy => copy.FallbackOfId == message.Id, cancellationToken))
            return RetryConflict("Este aviso ya salió por correo.");

        if (message.AppointmentId is { } appointmentId)
        {
            var appointment = await db.Appointments.AsNoTracking()
                .Where(entry => entry.Id == appointmentId).Select(entry => new { entry.Status, entry.Start })
                .FirstAsync(cancellationToken);
            if (appointment.Status == AppointmentStatuses.Cancelada && message.Type != MessageTypes.Cancelacion)
                return RetryConflict("La cita se canceló: este aviso ya no corresponde.");
            if (message.Type != MessageTypes.Cancelacion && message.AppointmentStart != appointment.Start)
                return RetryConflict("La cita cambió de horario: este aviso tiene la hora anterior.");
            if (message.Type == MessageTypes.Recordatorio && appointment.Start <= clock.UtcNow)
                return RetryConflict("La cita ya empezó: el recordatorio ya no corresponde.");
        }

        message.Status = MessageStatuses.Pendiente;
        message.Attempts = 0;
        message.NextAttemptAt = clock.UtcNow;
        message.Error = null;
        message.ErrorCode = null;
        message.SentAt = null;
        await db.SaveChangesAsync(cancellationToken);
        dispatcher.Wake();

        return (await MessageDto.FromEntitiesAsync([message], db, cancellationToken))[0];
    }

    private ObjectResult RetryConflict(string title) => Problem(statusCode: StatusCodes.Status409Conflict, title: title);
}

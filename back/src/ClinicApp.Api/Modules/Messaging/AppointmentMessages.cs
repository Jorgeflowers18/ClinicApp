using ClinicApp.Api.Data;
using ClinicApp.Api.Modules.Appointments;
using Microsoft.EntityFrameworkCore;

namespace ClinicApp.Api.Modules.Messaging;

/// <summary>
/// Los avisos que dispara la agenda. Corre dentro de la transacción de la cita: el aviso se guarda junto con ella y
/// la cita nunca espera al proveedor.
/// </summary>
public sealed class AppointmentMessages(AppDbContext db, IMessagingService messaging) : IAppointmentEvents
{
    public const string CancelledReason = "La cita se canceló";
    public const string RescheduledReason = "La cita se reprogramó";

    public async Task AppointmentCreatedAsync(Appointment appointment, CancellationToken cancellationToken) =>
        await messaging.EnqueueAsync(new AppointmentMessageRequest(MessageTypes.Confirmacion, appointment), cancellationToken);

    /// <summary>Los avisos que no salieron quedan descartados (no se borran) y sale la cancelación.</summary>
    public async Task AppointmentCancelledAsync(Appointment appointment, CancellationToken cancellationToken)
    {
        await messaging.DiscardPendingAsync(appointment.Id, CancelledReason, cancellationToken);
        await messaging.EnqueueAsync(new AppointmentMessageRequest(MessageTypes.Cancelacion, appointment), cancellationToken);
    }

    /// <summary>
    /// MSG-01, C7: cambió la fecha, la hora o el profesional. Los avisos que no salieron quedan descartados, y el
    /// paciente recibe uno solo con lo nuevo:
    /// <list type="bullet">
    /// <item>si nunca recibió la confirmación (o un aviso de cambio), una confirmación con la hora nueva;</item>
    /// <item>si no, un aviso de cambio con la hora que conocía (la del último aviso enviado) y la nueva;</item>
    /// <item>nada, si la cita volvió a la hora y al profesional que ya conocía.</item>
    /// </list>
    /// </summary>
    public async Task AppointmentRescheduledAsync(
        Appointment appointment, DateTime previousStart, Guid previousProfessionalId, CancellationToken cancellationToken)
    {
        await messaging.DiscardPendingAsync(appointment.Id, RescheduledReason, cancellationToken);

        var known = await db.OutboundMessages.AsNoTracking()
            .Where(message => message.AppointmentId == appointment.Id && MessageStatuses.Accepted.Contains(message.Status)
                && (message.Type == MessageTypes.Confirmacion || message.Type == MessageTypes.Reprogramacion))
            .OrderByDescending(message => message.CreatedAt)
            .Select(message => message.AppointmentStart)
            .FirstOrDefaultAsync(cancellationToken);

        if (known is null)
        {
            await messaging.EnqueueAsync(new AppointmentMessageRequest(MessageTypes.Confirmacion, appointment), cancellationToken);
            return;
        }

        if (known == appointment.Start && previousProfessionalId == appointment.ProfessionalId && previousStart != appointment.Start) return;

        await messaging.EnqueueAsync(new AppointmentMessageRequest(MessageTypes.Reprogramacion, appointment, known), cancellationToken);
    }
}

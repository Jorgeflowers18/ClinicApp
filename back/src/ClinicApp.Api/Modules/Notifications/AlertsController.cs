using ClinicApp.Api.Common;
using ClinicApp.Api.Data;
using ClinicApp.Api.Modules.Appointments;
using ClinicApp.Api.Modules.Auth;
using ClinicApp.Api.Modules.Messaging;
using ClinicApp.Api.Modules.Patients;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace ClinicApp.Api.Modules.Notifications;

public record AlertAppointmentDto(
    Guid Id, DateTime Start, DateTime End, string Status, Guid PatientId, string PatientName, Guid ProfessionalId, string ProfessionalName);

public record AlertBirthdayDto(Guid PatientId, string PatientName, string BirthDate);

/// <summary>Un insumo en su mínimo o por debajo en una sede (MC-02): el stock y el mínimo son los de esa sede.</summary>
public record AlertCriticalItemDto(Guid ItemId, string Name, int Stock, int MinStock, string Unit, Guid BranchId, string BranchName);

public record AlertFailedDeliveryDto(Guid Id, Guid PatientId, string PatientName, Guid? AppointmentId, string Channel, string Type, DateTime? SentAt);

/// <summary>Una plantilla de WhatsApp rechazada o pausada en Meta (MSG-03, W15).</summary>
public record AlertTemplateProblemDto(Guid Id, string Name, string Type, string Status, string? Reason, DateTime? SyncedAt);

/// <summary>Lo que muestra el centro de alertas del encabezado, en una sola respuesta.</summary>
public record AlertsDto(
    string Date,
    IReadOnlyList<AlertAppointmentDto> AppointmentsToday,
    IReadOnlyList<AlertBirthdayDto> BirthdaysToday,
    IReadOnlyList<AlertCriticalItemDto> CriticalItems,
    IReadOnlyList<AlertFailedDeliveryDto> FailedDeliveries,
    IReadOnlyList<AlertTemplateProblemDto> TemplateProblems);

/// <summary>
/// Alertas del día: /api/alerts. Reemplaza las lecturas completas que hacía el centro de alertas del frontend
/// (todos los pacientes, todas las citas, todo el inventario y todo el historial cada 5 minutos).
/// "Hoy" es el día de la clínica (<c>Clinic:TimeZone</c>).
/// </summary>
[ApiController]
[Route("api/alerts")]
[AnyAuthenticated]
public class AlertsController(AppDbContext db, ClinicClock clock, IMessagingService messaging, Common.Tenancy.TenantContext tenant) : ControllerBase
{
    /// <summary>Días hacia atrás en los que se muestran los envíos fallidos.</summary>
    public const int FailedDeliveryDays = 7;

    /// <summary>
    /// GET /api/alerts →
    /// <list type="bullet">
    /// <item>citas programadas o confirmadas que empiezan hoy (los tres roles);</item>
    /// <item>cumpleaños de hoy de pacientes activos (los tres roles; los nacidos un 29 de febrero se muestran el 28
    /// en los años que no son bisiestos);</item>
    /// <item>insumos con stock en o bajo el mínimo (módulo <c>inventario</c>) y envíos fallidos de los últimos 7 días
    /// (módulo <c>mensajeria</c>); sin el módulo van vacíos (ADM-03);</item>
    /// <item>plantillas de WhatsApp rechazadas o pausadas en Meta (módulo <c>mensajeria</c>, MSG-03 W15).</item>
    /// </list>
    /// </summary>
    [HttpGet]
    public async Task<AlertsDto> Get(CancellationToken cancellationToken)
    {
        var today = clock.Today;
        var (start, end) = clock.UtcRange(today, today);
        var modules = ModuleAuthorization.ModulesOf(User);

        var active = new[] { AppointmentStatuses.Programada, AppointmentStatuses.Confirmada };
        // MC-03 D8: con "Mi agenda" y sin "Citas", solo sus citas de hoy.
        Guid? own = tenant.LimitsAgenda ? tenant.ProfessionalId ?? Guid.Empty : null;
        var appointments = await (
                from appointment in db.Appointments.AsNoTracking()
                join patient in db.Patients on appointment.PatientId equals patient.Id
                join professional in db.Professionals on appointment.ProfessionalId equals professional.Id
                where appointment.Start >= start && appointment.Start < end && active.Contains(appointment.Status)
                    && (own == null || appointment.ProfessionalId == own)
                orderby appointment.Start
                select new AlertAppointmentDto(
                    appointment.Id, appointment.Start, appointment.End, appointment.Status,
                    patient.Id, (patient.FirstName + " " + patient.LastName).Trim(), professional.Id, professional.Name))
            .ToListAsync(cancellationToken);

        var leapDayToo = today is { Month: 2, Day: 28 } && !DateTime.IsLeapYear(today.Year);
        var birthdays = (await db.Patients.AsNoTracking()
                .Where(patient => patient.DeletedAt == null && patient.BirthDate != null
                    && patient.BirthDate.Value.Month == today.Month
                    && (patient.BirthDate.Value.Day == today.Day || (leapDayToo && patient.BirthDate.Value.Day == 29)))
                .OrderBy(patient => patient.FirstName).ThenBy(patient => patient.LastName)
                .Select(patient => new { patient.Id, patient.FirstName, patient.LastName, patient.BirthDate })
                .ToListAsync(cancellationToken))
            .Select(patient => new AlertBirthdayDto(
                patient.Id, $"{patient.FirstName} {patient.LastName}".Trim(), patient.BirthDate!.Value.ToString(IsoDateAttribute.Format)))
            .ToList();

        List<AlertCriticalItemDto> critical = [];
        List<AlertFailedDeliveryDto> failed = [];
        List<AlertTemplateProblemDto> templateProblems = [];
        if (modules.Contains(AccessModules.Inventario))
        {
            // Por sede (MC-02 D9), solo las sedes activas.
            critical = await db.InventoryStocks.AsNoTracking()
                .Where(stock => stock.Stock <= stock.MinStock)
                .Join(db.InventoryItems, stock => stock.ItemId, item => item.Id, (stock, item) => new { stock, item })
                .Join(db.InstitutionBranches.Where(branch => branch.Active), row => row.stock.BranchId, branch => branch.Id,
                    (row, branch) => new { row.stock, row.item, BranchName = branch.Name })
                .OrderBy(row => row.stock.Stock).ThenBy(row => row.item.Name)
                .Select(row => new AlertCriticalItemDto(row.item.Id, row.item.Name, row.stock.Stock, row.stock.MinStock, row.item.Unit, row.stock.BranchId, row.BranchName))
                .ToListAsync(cancellationToken);
        }

        if (modules.Contains(AccessModules.Mensajeria))
        {
            var since = clock.UtcNow.AddDays(-FailedDeliveryDays);
            // El servicio de mensajería da los envíos fallidos: fuera de él nadie lee sus tablas (MSG-01, C17).
            var failures = await messaging.RecentFailuresAsync(since, cancellationToken);
            var names = await db.PatientNamesAsync(failures.Select(failure => failure.PatientId), cancellationToken);
            failed = failures
                .Select(failure => new AlertFailedDeliveryDto(
                    failure.Id, failure.PatientId, names.GetValueOrDefault(failure.PatientId, ""), failure.AppointmentId, failure.Channel, failure.Type, failure.SentAt))
                .ToList();
            templateProblems = (await messaging.TemplateProblemsAsync(cancellationToken))
                .Select(problem => new AlertTemplateProblemDto(problem.Id, problem.Name, problem.Type, problem.Status, problem.Reason, problem.SyncedAt))
                .ToList();
        }

        return new AlertsDto(today.ToString(IsoDateAttribute.Format), appointments, birthdays, critical, failed, templateProblems);
    }
}

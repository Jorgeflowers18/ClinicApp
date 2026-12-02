using ClinicApp.Api.Data;
using ClinicApp.Api.Modules.Appointments;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.EntityFrameworkCore;

namespace ClinicApp.Api.Common.Tenancy;

/// <summary>
/// MC-03 D5 y D6: antes de cada petición de una sesión que ve solo la historia de "sus pacientes", carga cuáles son en
/// <see cref="TenantContext.OwnPatientIds"/>. Son los que tienen con su profesional una cita no cancelada (también
/// futura), una atención o un tratamiento realizado. El filtro global de la historia clínica los usa.
/// <para>Se leen sin los filtros de EF, a propósito, con la clínica explícita: el filtro de la historia no puede
/// depender de sí mismo.</para>
/// </summary>
public sealed class ClinicalHistoryAccessFilter(TenantContext tenant, AppDbContext db) : IAsyncActionFilter
{
    public async Task OnActionExecutionAsync(ActionExecutingContext context, ActionExecutionDelegate next)
    {
        if (tenant.LimitsHistory)
        {
            tenant.OwnPatientIds = tenant.ProfessionalId is { } professionalId
                ? await OwnPatientsAsync(db, tenant.InstitutionId, professionalId, context.HttpContext.RequestAborted)
                : [];
        }
        await next();
    }

    public static async Task<List<Guid>> OwnPatientsAsync(AppDbContext db, Guid institutionId, Guid professionalId, CancellationToken cancellationToken)
    {
        var fromAppointments = db.Appointments.IgnoreQueryFilters()
            .Where(entry => entry.InstitutionId == institutionId && entry.ProfessionalId == professionalId && entry.Status != AppointmentStatuses.Cancelada)
            .Select(entry => entry.PatientId);
        var fromEncounters = db.ClinicalEncounters.IgnoreQueryFilters()
            .Where(entry => entry.InstitutionId == institutionId && entry.ProfessionalId == professionalId)
            .Select(entry => entry.PatientId);
        var fromTreatments = db.TreatmentAssignments.IgnoreQueryFilters()
            .Where(entry => entry.InstitutionId == institutionId && entry.ProfessionalId == professionalId)
            .Select(entry => entry.PatientId);
        return await fromAppointments.Union(fromEncounters).Union(fromTreatments).ToListAsync(cancellationToken);
    }
}

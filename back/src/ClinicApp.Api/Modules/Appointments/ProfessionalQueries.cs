using ClinicApp.Api.Common;
using ClinicApp.Api.Data;
using Microsoft.EntityFrameworkCore;

namespace ClinicApp.Api.Modules.Appointments;

/// <summary>Profesionales con la forma de <see cref="ProfessionalDto"/>. La comparten el catálogo y el directorio del personal.</summary>
public static class ProfessionalQueries
{
    /// <summary>
    /// Los profesionales pedidos (o todos, con null), por nombre, con su cuenta vinculada, sus especialidades y su estado
    /// efectivo de hoy en la clínica (ADM-06).
    /// </summary>
    public static async Task<List<ProfessionalDto>> ListAsync(AppDbContext db, ClinicClock clock, IReadOnlyCollection<Guid>? ids, CancellationToken cancellationToken)
    {
        var professionals = await db.Professionals.AsNoTracking()
            .Where(professional => ids == null || ids.Contains(professional.Id))
            .OrderBy(professional => professional.Name)
            .ToListAsync(cancellationToken);
        var professionalIds = professionals.Select(professional => professional.Id).ToList();

        // La cuenta de cada profesional: la de su ficha en esta clínica (MC-01).
        var users = await db.StaffMembers.AsNoTracking()
            .Where(member => member.UserId != null && member.ProfessionalId != null && professionalIds.Contains(member.ProfessionalId.Value))
            .ToDictionaryAsync(member => member.ProfessionalId!.Value, member => member.UserId, cancellationToken);
        var specialties = (await db.ProfessionalSpecialties.AsNoTracking().Where(link => professionalIds.Contains(link.ProfessionalId)).ToListAsync(cancellationToken))
            .ToLookup(link => link.ProfessionalId, link => link.SpecialtyId);
        var today = clock.Today;
        var absences = (await db.ProfessionalAbsences.AsNoTracking()
                .Where(absence => professionalIds.Contains(absence.ProfessionalId) && absence.StartDate <= today && absence.EndDate >= today)
                .ToListAsync(cancellationToken))
            .ToDictionary(absence => absence.ProfessionalId);

        return [.. professionals.Select(professional => ProfessionalDto.FromEntity(
            professional, users.GetValueOrDefault(professional.Id), specialties[professional.Id], absences.GetValueOrDefault(professional.Id)))];
    }
}

public static class ProfessionalAppointments
{
    /// <summary>Citas programadas o confirmadas del profesional que empiezan desde ahora (para avisar al desactivarlo).</summary>
    public static Task<int> FutureCountAsync(AppDbContext db, ClinicClock clock, Guid professionalId, CancellationToken cancellationToken)
    {
        var now = clock.UtcNow;
        return db.Appointments.CountAsync(appointment =>
            appointment.ProfessionalId == professionalId
            && appointment.Start >= now
            && (appointment.Status == AppointmentStatuses.Programada || appointment.Status == AppointmentStatuses.Confirmada),
            cancellationToken);
    }
}

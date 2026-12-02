using ClinicApp.Api.Common.Tenancy;
using ClinicApp.Api.Common;
using ClinicApp.Api.Data;
using ClinicApp.Api.Modules.Appointments;
using ClinicApp.Api.Modules.Auth;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ClinicApp.Api.Modules.Staff;

/// <summary>
/// Vacaciones o permiso de un profesional (ADM-06, A2). Tabla <c>professional_absences</c>. Fechas inclusivas, en hora
/// de la clínica. Dos periodos del mismo profesional no se cruzan (A3).
/// </summary>
public class ProfessionalAbsence : ITenantEntity
{
    /// <summary>La clínica (MC-01). La pone la API al guardar.</summary>
    public Guid InstitutionId { get; set; }

    public Guid Id { get; set; }
    public Guid ProfessionalId { get; set; }

    /// <summary><see cref="ProfessionalStatuses.Vacation"/> o <see cref="ProfessionalStatuses.Leave"/>.</summary>
    public string Type { get; set; } = ProfessionalStatuses.Vacation;

    public DateOnly StartDate { get; set; }
    public DateOnly EndDate { get; set; }
    public string Note { get; set; } = "";
    public DateTime CreatedAt { get; set; }
    public Guid? CreatedByUserId { get; set; }
}

public class ProfessionalAbsenceConfiguration : IEntityTypeConfiguration<ProfessionalAbsence>
{
    public void Configure(EntityTypeBuilder<ProfessionalAbsence> builder)
    {
        builder.ToTable("professional_absences", table =>
        {
            table.HasCheckConstraint("ck_professional_absences_type", "type IN ('VACATION', 'LEAVE')");
            table.HasCheckConstraint("ck_professional_absences_dates", "end_date >= start_date");
        });
        builder.Property(absence => absence.Type).HasMaxLength(10);
        builder.Property(absence => absence.Note).HasMaxLength(300);
        builder.HasOne<Professional>().WithMany().HasForeignKey(absence => absence.ProfessionalId).OnDelete(DeleteBehavior.Cascade);
        builder.HasOne<User>().WithMany().HasForeignKey(absence => absence.CreatedByUserId).OnDelete(DeleteBehavior.SetNull);
        builder.HasIndex(absence => new { absence.ProfessionalId, absence.StartDate });
    }
}

/// <summary>Reglas de los periodos (ADM-06), compartidas con la agenda y el catálogo de profesionales.</summary>
public static class Absences
{
    public const string VacationMessage = "El profesional estará de vacaciones en la fecha seleccionada.";
    public const string LeaveMessage = "El profesional tendrá un permiso en la fecha seleccionada.";

    /// <summary>El periodo que incluye ese día, o null.</summary>
    public static Task<ProfessionalAbsence?> OnDateAsync(AppDbContext db, Guid professionalId, DateOnly date, CancellationToken cancellationToken) =>
        db.ProfessionalAbsences.AsNoTracking()
            .FirstOrDefaultAsync(absence => absence.ProfessionalId == professionalId && absence.StartDate <= date && absence.EndDate >= date, cancellationToken);

    /// <summary>A4: el mensaje del front si el profesional está ausente ese día, o null.</summary>
    public static async Task<string?> AgendaConflictAsync(AppDbContext db, Guid professionalId, DateOnly date, CancellationToken cancellationToken) =>
        await OnDateAsync(db, professionalId, date, cancellationToken) is { } absence
            ? absence.Type == ProfessionalStatuses.Leave ? LeaveMessage : VacationMessage
            : null;

    /// <summary>
    /// Estado efectivo (A2), como <c>effectiveProfessionalState</c> del front: inactivo o retirado mandan; si no, un
    /// periodo que incluye hoy da VACATION o LEAVE; si no, ACTIVE.
    /// </summary>
    public static string EffectiveStatus(string status, ProfessionalAbsence? today) =>
        status != ProfessionalStatuses.Active ? status : today?.Type ?? ProfessionalStatuses.Active;

    /// <summary>A5: citas no canceladas del profesional que empiezan dentro del periodo (días de la clínica).</summary>
    public static Task<int> ConflictingAppointmentsAsync(AppDbContext db, ClinicClock clock, Guid professionalId, DateOnly from, DateOnly to, CancellationToken cancellationToken)
    {
        var (start, end) = clock.UtcRange(from, to);
        return db.Appointments.CountAsync(appointment => appointment.ProfessionalId == professionalId
            && appointment.Status != AppointmentStatuses.Cancelada
            && appointment.Start >= start && appointment.Start < end, cancellationToken);
    }
}

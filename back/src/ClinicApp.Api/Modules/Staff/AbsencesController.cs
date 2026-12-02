using System.ComponentModel.DataAnnotations;
using ClinicApp.Api.Common;
using ClinicApp.Api.Data;
using ClinicApp.Api.Modules.Appointments;
using ClinicApp.Api.Modules.Auth;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace ClinicApp.Api.Modules.Staff;

/// <summary>Un periodo de vacaciones o permiso. <c>From</c> y <c>To</c>: "YYYY-MM-DD", inclusivas.</summary>
public record AbsenceDto(Guid Id, Guid ProfessionalId, string ProfessionalName, string Type, string From, string To, string Note, DateTime CreatedAt);

/// <summary>Respuesta al crear o editar un periodo: cuántas citas no canceladas caen dentro (A5). No se cancelan solas.</summary>
public record AbsenceSavedDto(AbsenceDto Absence, int ConflictingAppointments);

public class AbsenceRequest : IValidatableObject
{
    [Required(ErrorMessage = "Elige vacaciones o permiso")]
    [AllowedValues(ProfessionalStatuses.Vacation, ProfessionalStatuses.Leave, ErrorMessage = "Elige vacaciones o permiso")]
    public string Type { get; set; } = "";

    [Required(ErrorMessage = "Indica la fecha de inicio")]
    [IsoDate]
    public string From { get; set; } = "";

    [Required(ErrorMessage = "Indica la fecha de finalización")]
    [IsoDate]
    public string To { get; set; } = "";

    [MaxLength(300, ErrorMessage = "Máximo 300 caracteres")]
    public string? Note { get; set; }

    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        if (Validation.ParseDate(From) is { } from && Validation.ParseDate(To) is { } to && to < from)
        {
            yield return new ValidationResult("La fecha de finalización no puede ser anterior a la de inicio", ["to"]);
        }
    }
}

/// <summary>
/// Vacaciones y permisos de los profesionales (ADM-06). Los periodos de un profesional: módulo <c>accesos</c>. Los de
/// un rango, para pintarlos en el calendario: <c>citas</c> o <c>accesos</c>.
/// <list type="bullet">
/// <item>Dos periodos del mismo profesional no se cruzan (A3); los bordes son inclusivos.</item>
/// <item>Las citas ya agendadas dentro de un periodo no se cancelan: la respuesta dice cuántas hay (A5).</item>
/// </list>
/// </summary>
[ApiController]
public sealed class AbsencesController(AppDbContext db, ClinicClock clock) : ControllerBase
{
    public const int MaxRangeDays = 366;
    private const string Overlap = "El periodo se cruza con otra ausencia del profesional";

    /// <summary>GET /api/professionals/{id}/absences → sus periodos, del más reciente al más antiguo.</summary>
    [HttpGet("api/professionals/{professionalId:guid}/absences")]
    [RequireModule(AccessModules.Accesos)]
    public async Task<ActionResult<List<AbsenceDto>>> List(Guid professionalId, CancellationToken cancellationToken)
    {
        if (!await db.Professionals.AnyAsync(professional => professional.Id == professionalId, cancellationToken)) return ProfessionalNotFound();
        var absences = await Project(db.ProfessionalAbsences.AsNoTracking().Where(absence => absence.ProfessionalId == professionalId)).ToListAsync(cancellationToken);
        return absences.OrderByDescending(absence => absence.From, StringComparer.Ordinal).ToList();
    }

    /// <summary>POST /api/professionals/{id}/absences → 201 con el periodo y las citas que caen dentro.</summary>
    [HttpPost("api/professionals/{professionalId:guid}/absences")]
    [RequireModule(AccessModules.Accesos)]
    public async Task<ActionResult<AbsenceSavedDto>> Create(Guid professionalId, AbsenceRequest request, CancellationToken cancellationToken)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        if (await LockAsync(professionalId, cancellationToken) is { } notFound) return notFound;

        var (from, to) = Dates(request);
        if (await OverlapsAsync(professionalId, from, to, null, cancellationToken)) return this.FieldConflict("from", Overlap);

        var absence = new ProfessionalAbsence
        {
            Id = Guid.CreateVersion7(), ProfessionalId = professionalId, CreatedAt = clock.UtcNow, CreatedByUserId = User.GetUserId(),
        };
        Apply(absence, request, from, to);
        db.ProfessionalAbsences.Add(absence);
        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        return StatusCode(StatusCodes.Status201Created, await SavedAsync(absence, cancellationToken));
    }

    /// <summary>PUT /api/professionals/{id}/absences/{absenceId}: tipo, fechas y nota.</summary>
    [HttpPut("api/professionals/{professionalId:guid}/absences/{absenceId:guid}")]
    [RequireModule(AccessModules.Accesos)]
    public async Task<ActionResult<AbsenceSavedDto>> Update(Guid professionalId, Guid absenceId, AbsenceRequest request, CancellationToken cancellationToken)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        if (await LockAsync(professionalId, cancellationToken) is { } notFound) return notFound;

        var absence = await db.ProfessionalAbsences.FirstOrDefaultAsync(entry => entry.Id == absenceId && entry.ProfessionalId == professionalId, cancellationToken);
        if (absence is null) return AbsenceNotFound();

        var (from, to) = Dates(request);
        if (await OverlapsAsync(professionalId, from, to, absenceId, cancellationToken)) return this.FieldConflict("from", Overlap);

        Apply(absence, request, from, to);
        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        return await SavedAsync(absence, cancellationToken);
    }

    /// <summary>DELETE /api/professionals/{id}/absences/{absenceId} → 204. Volver a "activo" borra el periodo actual.</summary>
    [HttpDelete("api/professionals/{professionalId:guid}/absences/{absenceId:guid}")]
    [RequireModule(AccessModules.Accesos)]
    public async Task<IActionResult> Delete(Guid professionalId, Guid absenceId, CancellationToken cancellationToken)
    {
        var deleted = await db.ProfessionalAbsences.Where(absence => absence.Id == absenceId && absence.ProfessionalId == professionalId)
            .ExecuteDeleteAsync(cancellationToken);
        return deleted == 0 ? AbsenceNotFound() : NoContent();
    }

    /// <summary>
    /// GET /api/absences?from=YYYY-MM-DD&amp;to=YYYY-MM-DD → los periodos que tocan el rango, con el nombre del profesional,
    /// para el calendario de Citas (A7). Como máximo 366 días.
    /// </summary>
    [HttpGet("api/absences")]
    [RequireModule(AccessModules.Citas, AccessModules.MiAgenda, AccessModules.Accesos)]
    public async Task<ActionResult<List<AbsenceDto>>> Range([FromQuery] string? from, [FromQuery] string? to, CancellationToken cancellationToken)
    {
        var attribute = new IsoDateAttribute();
        if (string.IsNullOrWhiteSpace(from) || !attribute.IsValid(from)) ModelState.AddModelError("from", "Indica la fecha de inicio (AAAA-MM-DD)");
        if (string.IsNullOrWhiteSpace(to) || !attribute.IsValid(to)) ModelState.AddModelError("to", "Indica la fecha de finalización (AAAA-MM-DD)");
        if (!ModelState.IsValid) return this.ValidationError(ModelState);

        var start = Validation.ParseDate(from)!.Value;
        var end = Validation.ParseDate(to)!.Value;
        if (end < start) ModelState.AddModelError("to", "La fecha de finalización no puede ser anterior a la de inicio");
        else if (end.DayNumber - start.DayNumber + 1 > MaxRangeDays) ModelState.AddModelError("to", $"El rango no puede pasar de {MaxRangeDays} días");
        if (!ModelState.IsValid) return this.ValidationError(ModelState);

        var absences = await Project(db.ProfessionalAbsences.AsNoTracking().Where(absence => absence.StartDate <= end && absence.EndDate >= start)).ToListAsync(cancellationToken);
        return absences.OrderBy(absence => absence.From, StringComparer.Ordinal).ThenBy(absence => absence.ProfessionalName, CatalogOrder.Spanish).ToList();
    }

    /// <summary>Bloquea los periodos del profesional hasta el final de la transacción (dos altas a la vez no se cruzan).</summary>
    private async Task<ObjectResult?> LockAsync(Guid professionalId, CancellationToken cancellationToken)
    {
        if (!await db.Professionals.AnyAsync(professional => professional.Id == professionalId, cancellationToken)) return ProfessionalNotFound();
        await db.Database.ExecuteSqlAsync($"SELECT pg_advisory_xact_lock(hashtext({"absences:" + professionalId}))", cancellationToken);
        return null;
    }

    private Task<bool> OverlapsAsync(Guid professionalId, DateOnly from, DateOnly to, Guid? exceptId, CancellationToken cancellationToken) =>
        db.ProfessionalAbsences.AnyAsync(absence => absence.ProfessionalId == professionalId && absence.Id != exceptId
            && absence.StartDate <= to && absence.EndDate >= from, cancellationToken);

    private static (DateOnly From, DateOnly To) Dates(AbsenceRequest request) =>
        (Validation.ParseDate(request.From)!.Value, Validation.ParseDate(request.To)!.Value);

    private static void Apply(ProfessionalAbsence absence, AbsenceRequest request, DateOnly from, DateOnly to)
    {
        absence.Type = request.Type;
        absence.StartDate = from;
        absence.EndDate = to;
        absence.Note = Validation.Clean(request.Note);
    }

    private async Task<AbsenceSavedDto> SavedAsync(ProfessionalAbsence absence, CancellationToken cancellationToken) => new(
        await Project(db.ProfessionalAbsences.AsNoTracking().Where(entry => entry.Id == absence.Id)).SingleAsync(cancellationToken),
        await Absences.ConflictingAppointmentsAsync(db, clock, absence.ProfessionalId, absence.StartDate, absence.EndDate, cancellationToken));

    private IQueryable<AbsenceDto> Project(IQueryable<ProfessionalAbsence> absences) =>
        absences.Join(db.Professionals, absence => absence.ProfessionalId, professional => professional.Id, (absence, professional) => new { absence, professional.Name })
            .Select(item => new AbsenceDto(
                item.absence.Id, item.absence.ProfessionalId, item.Name, item.absence.Type,
                item.absence.StartDate.ToString(IsoDateAttribute.Format), item.absence.EndDate.ToString(IsoDateAttribute.Format),
                item.absence.Note, item.absence.CreatedAt));

    private ObjectResult ProfessionalNotFound() => Problem(statusCode: StatusCodes.Status404NotFound, title: "Profesional no encontrado");
    private ObjectResult AbsenceNotFound() => Problem(statusCode: StatusCodes.Status404NotFound, title: "Ausencia no encontrada");
}

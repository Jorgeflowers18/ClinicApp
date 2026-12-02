using System.ComponentModel.DataAnnotations;

namespace ClinicApp.Api.Modules.Appointments;

/// <summary>
/// Profesional: la forma de <c>Professional</c> del frontend (appointment.types.ts), más <c>active</c>
/// y <c>userId</c> (el usuario vinculado, si tiene). <c>Specialty</c> es el texto de sus especialidades
/// (ADM-04): sus ids están en <c>SpecialtyIds</c>, y su tipo en <c>ProfessionalTypeId</c>.
/// <para>ADM-06: <c>Status</c> (ACTIVE, INACTIVE o RETIRED), <c>EffectiveStatus</c> (además VACATION o LEAVE si hoy
/// está dentro de un periodo) y <c>CurrentAbsence</c> (ese periodo, o null). <c>Active</c> es <c>Status == ACTIVE</c>.</para>
/// </summary>
public record ProfessionalDto(
    Guid Id, string Name, string Specialty, string RegistrationNumber, bool Active, Guid? UserId, Guid? ProfessionalTypeId, Guid[] SpecialtyIds,
    string Status, string EffectiveStatus, AbsenceSummaryDto? CurrentAbsence)
{
    public static ProfessionalDto FromEntity(Professional professional, Guid? userId, IEnumerable<Guid> specialtyIds, Staff.ProfessionalAbsence? today) => new(
        professional.Id, professional.Name, professional.Specialty, professional.RegistrationNumber, professional.Active, userId,
        professional.ProfessionalTypeId, [.. specialtyIds], professional.Status,
        Staff.Absences.EffectiveStatus(professional.Status, today),
        today is null ? null : AbsenceSummaryDto.FromEntity(today));
}

/// <summary>Un periodo de vacaciones o permiso, resumido: fechas "YYYY-MM-DD" inclusivas.</summary>
public record AbsenceSummaryDto(Guid Id, string Type, string From, string To)
{
    public static AbsenceSummaryDto FromEntity(Staff.ProfessionalAbsence absence) =>
        new(absence.Id, absence.Type, absence.StartDate.ToString(Common.IsoDateAttribute.Format), absence.EndDate.ToString(Common.IsoDateAttribute.Format));
}

/// <summary>Respuesta de PUT: el profesional y cuántas citas futuras tiene (para avisar al desactivarlo).</summary>
public record ProfessionalUpdateDto(
    Guid Id, string Name, string Specialty, string RegistrationNumber, bool Active, Guid? UserId, Guid? ProfessionalTypeId, Guid[] SpecialtyIds,
    string Status, string EffectiveStatus, AbsenceSummaryDto? CurrentAbsence, int FutureAppointments)
{
    public static ProfessionalUpdateDto From(ProfessionalDto dto, int futureAppointments) => new(
        dto.Id, dto.Name, dto.Specialty, dto.RegistrationNumber, dto.Active, dto.UserId, dto.ProfessionalTypeId, dto.SpecialtyIds,
        dto.Status, dto.EffectiveStatus, dto.CurrentAbsence, futureAppointments);
}

/// <summary>
/// <c>POST</c> y <c>PUT /api/professionals</c>. Las especialidades llegan de dos formas (ADM-04):
/// <list type="bullet">
/// <item><b><c>SpecialtyIds</c></b> (perfil profesional): los ids del catálogo, con <c>ProfessionalTypeId</c>
/// (null = sin tipo). El texto <c>Specialty</c> se ignora y se calcula.</item>
/// <item><b>Solo <c>Specialty</c></b> (compatibilidad): el texto se separa por " · " y cada nombre se vincula con su
/// especialidad o se crea. El tipo se conserva.</item>
/// </list>
/// </summary>
public class ProfessionalRequest
{
    [Required(ErrorMessage = "El nombre es obligatorio")]
    [MinLength(3, ErrorMessage = "Mínimo 3 caracteres")]
    [MaxLength(120, ErrorMessage = "Máximo 120 caracteres")]
    public string Name { get; set; } = "";

    /// <summary>Texto de especialidades, obligatorio si no llegan <see cref="SpecialtyIds"/>.</summary>
    [MaxLength(Staff.ProfessionalSpecialtyRules.TextMaxLength, ErrorMessage = "Máximo 250 caracteres")]
    [SpecialtyTextRequired]
    public string? Specialty { get; set; }

    /// <summary>Ids de especialidades del catálogo. Si llegan, mandan sobre <see cref="Specialty"/>.</summary>
    public List<Guid>? SpecialtyIds { get; set; }

    /// <summary>Tipo de profesional. Solo se guarda junto con <see cref="SpecialtyIds"/> (null = sin tipo).</summary>
    public Guid? ProfessionalTypeId { get; set; }

    /// <summary>
    /// El texto es obligatorio (mínimo 2 caracteres) solo si no llegan <see cref="SpecialtyIds"/>. Es un atributo, y no
    /// <c>IValidatableObject</c>, para que salga junto con los demás errores de campo.
    /// </summary>
    [AttributeUsage(AttributeTargets.Property)]
    private sealed class SpecialtyTextRequiredAttribute : ValidationAttribute
    {
        protected override ValidationResult? IsValid(object? value, ValidationContext validationContext)
        {
            if (validationContext.ObjectInstance is ProfessionalRequest { SpecialtyIds: not null }) return ValidationResult.Success;
            var text = (value as string)?.Trim() ?? "";
            if (Staff.ProfessionalSpecialtyRules.SplitText(text).Count == 0) return new ValidationResult("La especialidad es obligatoria", ["Specialty"]);
            return text.Length < 2 ? new ValidationResult("Mínimo 2 caracteres", ["Specialty"]) : ValidationResult.Success;
        }
    }

    [MaxLength(40, ErrorMessage = "Máximo 40 caracteres")]
    public string? RegistrationNumber { get; set; }

    /// <summary>Compatibilidad: si no llega <see cref="Status"/>, true es ACTIVE y false es INACTIVE.</summary>
    public bool Active { get; set; } = true;

    /// <summary>ACTIVE, INACTIVE o RETIRED (ADM-06). Si llega, manda sobre <see cref="Active"/>.</summary>
    [AllowedValues(null, ProfessionalStatuses.Active, ProfessionalStatuses.Inactive, ProfessionalStatuses.Retired, ErrorMessage = "Elige un estado válido")]
    public string? Status { get; set; }

    public string RequestedStatus => Status ?? (Active ? ProfessionalStatuses.Active : ProfessionalStatuses.Inactive);

    /// <summary>Usuario de la app que es este profesional (o null para desvincular).</summary>
    public Guid? UserId { get; set; }

    /// <summary>Nombre, registro y activo. Las especialidades y el tipo los aplica el controlador.</summary>
    public void ApplyTo(Professional professional)
    {
        professional.Name = Name.Trim();
        professional.RegistrationNumber = RegistrationNumber?.Trim() ?? "";
        professional.Status = RequestedStatus;
    }
}

/// <summary>Consultorio: la forma de <c>Room</c> del frontend, más <c>active</c>.</summary>
/// <summary>Consultorio, con su sede (MC-02).</summary>
public record RoomDto(Guid Id, string Name, bool Active, Guid BranchId)
{
    public static RoomDto FromEntity(Room room) => new(room.Id, room.Name, room.Active, room.BranchId);
}

public class RoomRequest
{
    [Required(ErrorMessage = "El nombre es obligatorio")]
    [MinLength(2, ErrorMessage = "Mínimo 2 caracteres")]
    [MaxLength(60, ErrorMessage = "Máximo 60 caracteres")]
    public string Name { get; set; } = "";

    public bool Active { get; set; } = true;

    /// <summary>La sede (MC-02). Opcional con una sola sede activa (D1); al editar, sin ella se conserva.</summary>
    public string? BranchId { get; set; }
}

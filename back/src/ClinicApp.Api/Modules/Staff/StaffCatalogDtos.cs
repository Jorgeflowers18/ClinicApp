using System.ComponentModel.DataAnnotations;

namespace ClinicApp.Api.Modules.Staff;

/// <summary>Tipo de profesional. <c>ProfessionalCount</c>: profesionales con ese tipo, activos o no.</summary>
public record ProfessionalTypeDto(Guid Id, string Name, string Description, bool Active, int ProfessionalCount);

/// <summary>
/// Especialidad. <c>ProfessionalTypeIds</c>: tipos que la usan (vacío: sirve para cualquiera). <c>ProfessionalCount</c>:
/// profesionales que la tienen, activos o no.
/// </summary>
public record SpecialtyDto(Guid Id, string Name, string Description, bool Active, Guid[] ProfessionalTypeIds, int ProfessionalCount);

/// <summary><c>POST</c> y <c>PUT /api/professional-types</c>. Activar o desactivar es este mismo <c>PUT</c>.</summary>
public class ProfessionalTypeRequest : IValidatableObject
{
    [Required(ErrorMessage = "Ingresa el nombre")]
    [MaxLength(80, ErrorMessage = "Máximo 80 caracteres")]
    public string Name { get; set; } = "";

    [MaxLength(300, ErrorMessage = "Máximo 300 caracteres")]
    public string? Description { get; set; }

    public bool Active { get; set; } = true;

    public virtual IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        if (string.IsNullOrWhiteSpace(Name)) yield return new ValidationResult("Ingresa el nombre", ["name"]);
    }
}

/// <summary><c>POST</c> y <c>PUT /api/specialties</c>.</summary>
public class SpecialtyRequest : ProfessionalTypeRequest
{
    /// <summary>Tipos de profesional que la usan. Vacío o null: sirve para cualquiera.</summary>
    public List<Guid>? ProfessionalTypeIds { get; set; }
}

using System.ComponentModel.DataAnnotations;

namespace ClinicApp.Api.Modules.Auth;

/// <summary>
/// Un rol de acceso. <c>Builtin</c> es <c>admin</c>, <c>recepcion</c> o <c>medico</c> para los roles de sistema, o null.
/// <c>UserCount</c>: cuentas que lo tienen asignado (activas o no).
/// </summary>
public record AccessRoleDto(Guid Id, string Name, string Description, bool Active, string? Builtin, string[] Modules, int UserCount);

/// <summary><c>POST</c> y <c>PUT /api/access-roles</c>. Activar o desactivar es este mismo <c>PUT</c> con <c>active</c>.</summary>
public class AccessRoleRequest : IValidatableObject
{
    [Required(ErrorMessage = "Ingresa el nombre del rol")]
    [MaxLength(80, ErrorMessage = "Máximo 80 caracteres")]
    public string Name { get; set; } = "";

    [MaxLength(300, ErrorMessage = "Máximo 300 caracteres")]
    public string? Description { get; set; }

    public bool Active { get; set; } = true;

    /// <summary>Ids de <see cref="AccessModules"/>. Al menos uno.</summary>
    public List<string>? Modules { get; set; }

    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        if (string.IsNullOrWhiteSpace(Name)) yield return new ValidationResult("Ingresa el nombre del rol", ["name"]);
        if (Modules is null || Modules.Count == 0)
        {
            yield return new ValidationResult("Selecciona al menos un módulo", ["modules"]);
            yield break;
        }
        foreach (var unknown in Modules.Where(module => !AccessModules.Ids.Contains(module)).Distinct())
        {
            yield return new ValidationResult($"Módulo desconocido: {unknown}", ["modules"]);
        }
    }
}

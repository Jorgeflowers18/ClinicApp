using System.ComponentModel.DataAnnotations;

namespace ClinicApp.Api.Modules.Auth;

// ───────────── Lo que sale (revisión de solicitudes, solo admin) ─────────────

/// <summary>
/// Una solicitud de acceso para la pantalla de revisión. <c>ReviewedByName</c> y <c>LinkedUserName</c> son los nombres
/// de esas cuentas, o null.
/// </summary>
public record AccessRequestDto(
    Guid Id,
    string FirstName,
    string LastName,
    string FullName,
    string Email,
    string? RequestedUsername,
    string Institution,
    string Message,
    string Status,
    DateTime CreatedAt,
    DateTime UpdatedAt,
    DateTime? ReviewedAt,
    string? ReviewedByName,
    Guid? SuggestedUserId,
    Guid? SuggestedProfessionalId,
    Guid? LinkedUserId,
    string? LinkedUserName);

// ───────────── Lo que entra ─────────────

/// <summary>
/// <c>PATCH /api/access-requests/{id}/status</c>. Al aprobar se puede anotar la persona elegida: una cuenta
/// (<c>SuggestedUserId</c>) o un profesional sin cuenta (<c>SuggestedProfessionalId</c>), no los dos.
/// </summary>
public class AccessRequestStatusRequest : IValidatableObject
{
    [Required(ErrorMessage = "Elige un estado")]
    [AllowedValues(AccessRequestStatus.Reviewed, AccessRequestStatus.Approved, AccessRequestStatus.Rejected,
        ErrorMessage = "Elige revisada, aprobada o rechazada")]
    public string Status { get; set; } = "";

    public Guid? SuggestedUserId { get; set; }
    public Guid? SuggestedProfessionalId { get; set; }

    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        if (SuggestedUserId is not null && SuggestedProfessionalId is not null)
        {
            yield return new ValidationResult("Elige una cuenta o un profesional, no los dos", ["suggestedUserId"]);
        }
        if ((SuggestedUserId is not null || SuggestedProfessionalId is not null) && Status != AccessRequestStatus.Approved)
        {
            yield return new ValidationResult("La persona se elige al aprobar", ["suggestedUserId"]);
        }
    }
}

/// <summary><c>POST /api/access-requests/{id}/link</c>: vincula la solicitud aprobada con una cuenta que ya existe.</summary>
public class AccessRequestLinkRequest
{
    [Required(ErrorMessage = "Elige la cuenta")]
    public Guid? UserId { get; set; }
}

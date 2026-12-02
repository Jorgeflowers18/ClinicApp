using System.ComponentModel.DataAnnotations;
using ClinicApp.Api.Modules.Appointments;
using ClinicApp.Api.Modules.Auth;

namespace ClinicApp.Api.Modules.Staff;

/// <summary>
/// Una fila del directorio del personal (ADM-05, F6): la persona, con su cuenta (<c>User</c>, la misma forma que
/// <c>GET /api/users</c>, o null) y su profesional (<c>Professional</c>, la misma forma que <c>GET /api/professionals</c>,
/// o null). <c>DisplayName</c>: el nombre del profesional, o el de la cuenta.
/// </summary>
public record StaffMemberDto(
    Guid Id,
    string FirstName,
    string LastName,
    string DisplayName,
    string DocumentType,
    string DocumentNumber,
    string Phone,
    Guid[] BranchIds,
    UserDto? User,
    ProfessionalDto? Professional,
    string Scope);

/// <summary>Respuesta de <c>PUT /api/staff/{id}</c>: la persona y cuántas citas futuras tiene si se desactivó su profesional.</summary>
public record StaffMemberSavedDto(StaffMemberDto Person, int FutureAppointments);

/// <summary>Datos del profesional en la ficha (<c>POST</c> y <c>PUT /api/staff</c>).</summary>
public class StaffProfessionalRequest
{
    [MaxLength(40, ErrorMessage = "Máximo 40 caracteres")]
    public string? RegistrationNumber { get; set; }

    public Guid? ProfessionalTypeId { get; set; }

    /// <summary>Al menos una (F8): las reglas de <see cref="ProfessionalSpecialtyRules.CheckAsync"/>.</summary>
    public List<Guid> SpecialtyIds { get; set; } = [];

    /// <summary>Compatibilidad: si no llega <see cref="Status"/>, true es ACTIVE y false es INACTIVE.</summary>
    public bool Active { get; set; } = true;

    /// <summary>ACTIVE, INACTIVE o RETIRED (ADM-06, A1). Si llega, manda sobre <see cref="Active"/>.</summary>
    [AllowedValues(null, ProfessionalStatuses.Active, ProfessionalStatuses.Inactive, ProfessionalStatuses.Retired, ErrorMessage = "Elige un estado válido")]
    public string? Status { get; set; }

    public string RequestedStatus => Status ?? (Active ? ProfessionalStatuses.Active : ProfessionalStatuses.Inactive);
}

/// <summary>
/// La ficha completa (F5): datos personales, sedes y, si es profesional, su perfil profesional. Todo se guarda en
/// una transacción.
/// </summary>
public class StaffMemberRequest
{
    [Required(ErrorMessage = "Ingresa los nombres")]
    [MaxLength(80, ErrorMessage = "Máximo 80 caracteres")]
    public string FirstName { get; set; } = "";

    [Required(ErrorMessage = "Ingresa los apellidos")]
    [MaxLength(80, ErrorMessage = "Máximo 80 caracteres")]
    public string LastName { get; set; } = "";

    [AllowedValues(StaffDocumentTypes.Cedula, StaffDocumentTypes.Pasaporte, StaffDocumentTypes.Extranjero, StaffDocumentTypes.Ruc, StaffDocumentTypes.Otro,
        ErrorMessage = "Elige un tipo de documento válido")]
    public string DocumentType { get; set; } = StaffDocumentTypes.Otro;

    [MaxLength(20, ErrorMessage = "Máximo 20 caracteres")]
    public string? DocumentNumber { get; set; }

    [RegularExpression(StaffPhone.Pattern, ErrorMessage = StaffPhone.Message)]
    public string? Phone { get; set; }

    /// <summary>Sedes asignadas. Sin enviarlas, se conservan.</summary>
    public List<Guid>? BranchIds { get; set; }

    /// <summary>
    /// MC-03: <c>clinica</c> (toda la clínica) o <c>sedes</c> (solo sus sedes asignadas). Sin enviarlo, se conserva. El
    /// administrador siempre <c>clinica</c> (D2); con <c>sedes</c>, al menos una sede (D3).
    /// </summary>
    [AllowedValues(null, StaffScopes.Clinica, StaffScopes.Sedes, ErrorMessage = "Elige el alcance")]
    public string? Scope { get; set; }

    /// <summary>Perfil profesional. Sin enviarlo, el profesional (si tiene) no cambia; con él, se crea si no tenía.</summary>
    public StaffProfessionalRequest? Professional { get; set; }
}

/// <summary><c>PUT /api/auth/me/identity</c> (F9): lo que la persona cambia de sí misma en "Mi perfil".</summary>
public class StaffIdentityRequest
{
    [Required(ErrorMessage = "Ingresa los nombres")]
    [MaxLength(80, ErrorMessage = "Máximo 80 caracteres")]
    public string FirstName { get; set; } = "";

    [Required(ErrorMessage = "Ingresa los apellidos")]
    [MaxLength(80, ErrorMessage = "Máximo 80 caracteres")]
    public string LastName { get; set; } = "";

    [RegularExpression(StaffPhone.Pattern, ErrorMessage = StaffPhone.Message)]
    public string? Phone { get; set; }
}

/// <summary>Teléfono opcional, con el mismo formato que el frontend (<c>accountIdentitySchema</c>).</summary>
public static class StaffPhone
{
    public const string Pattern = @"^\s*(\+?[\d ()-]{7,20})?\s*$";
    public const string Message = "Ingresa un teléfono válido";
}

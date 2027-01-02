using System.ComponentModel.DataAnnotations;

namespace ClinicApp.Api.Modules.Auth;

// ───────────── Lo que sale (contrato de front/src/modules/auth/types/auth.types.ts) ─────────────

public record LoginResponse(string AccessToken, int ExpiresIn, AuthUserDto User);

/// <summary>GET /api/auth/options (PL-01 § 6): <c>passwordRecovery</c>, si "Recuperar contraseña" puede enviar el correo.</summary>
public record AuthOptionsDto(bool PasswordRecovery);

/// <summary>
/// Respuesta de <c>POST /auth/login</c> (MC-01 § 6). Con una sola clínica, la sesión (<c>accessToken</c>,
/// <c>expiresIn</c>, <c>user</c>), como siempre. Con varias, todavía sin sesión: <c>requiresInstitution</c>, el pase
/// (<c>selectionToken</c>, 5 minutos) y las clínicas para elegir con <c>POST /auth/select-institution</c>.
/// </summary>
public record LoginResult(
    string? AccessToken, int? ExpiresIn, AuthUserDto? User,
    bool RequiresInstitution = false, string? SelectionToken = null, List<InstitutionChoiceDto>? Institutions = null)
{
    public static LoginResult FromSession(LoginResponse session) => new(session.AccessToken, session.ExpiresIn, session.User);
}

/// <summary>
/// <c>POST /auth/select-institution</c>: la clínica elegida. Con <c>selectionToken</c>, después del login; sin él,
/// para cambiar de clínica con la sesión actual (MC-01 § 6).
/// </summary>
public class SelectInstitutionRequest
{
    [Required(ErrorMessage = "Elige una clínica")]
    public Guid? InstitutionId { get; set; }

    public string? SelectionToken { get; set; }
}

/// <summary>
/// El usuario de la sesión. <c>Modules</c>: los módulos que puede usar (unión de sus roles activos, ADM-03), para que
/// el frontend arme el menú y las guardas. Quien decide es el servidor.
/// <para><c>FirstName</c>, <c>LastName</c> y <c>Phone</c>: los de su ficha del personal (ADM-05, F9).</para>
/// <para><c>Platform</c>: una sesión de plataforma (PL-01), sin clínica, rol, módulos, ficha ni sedes.</para>
/// </summary>
public record AuthUserDto(
    Guid Id, string Name, string Email, string? Username, string Role, Guid? ProfessionalId, UserProfileDto? Profile, string[] Modules,
    string FirstName, string LastName, string Phone, CurrentInstitutionDto? Institution, List<InstitutionChoiceDto> Institutions,
    string Scope, Guid[] BranchIds, bool Platform = false)
{
    /// <summary>La cuenta de plataforma: solo lo de su cuenta.</summary>
    public static AuthUserDto ForPlatform(User user)
    {
        var (firstName, lastName) = AuthController.SplitFullName(user.Name);
        return new(user.Id, user.Name, user.Email, user.Username, "", null,
            user.Profile is null ? null : UserProfileDto.FromEntity(user.Profile), [], firstName, lastName, "", null, [], "", [], Platform: true);
    }

    /// <summary>El rol, el profesional, los módulos y los nombres son los de su ficha en la clínica de la sesión (MC-01).</summary>
    public static AuthUserDto FromEntity(
        User user, string[] modules, Staff.StaffMember person, CurrentInstitutionDto? institution, List<InstitutionChoiceDto> institutions,
        Guid[] branchIds) => new(
        user.Id,
        user.Name,
        user.Email,
        user.Username,
        person.Role,
        person.ProfessionalId,
        user.Profile is null ? null : UserProfileDto.FromEntity(user.Profile),
        modules,
        person.FirstName,
        person.LastName,
        person.Phone,
        institution,
        institutions,
        person.Scope,
        branchIds);
}

public record UserProfileDto(string FullName, string Title, string Specialty, string Bio, string AvatarColor, string? AvatarImage)
{
    public static UserProfileDto FromEntity(UserProfile profile) => new(
        profile.FullName, profile.Title, profile.Specialty, profile.Bio, profile.AvatarColor, profile.AvatarImage);
}

// ───────────── Lo que entra ─────────────

/// <summary>
/// Usuario o correo para iniciar sesión o recuperar la contraseña. <see cref="Identifier"/> es el campo nuevo;
/// <see cref="Email"/> se sigue aceptando mientras el frontend se adapta. Uno de los dos es obligatorio.
/// </summary>
public abstract class AccountIdentifierRequest : IValidatableObject
{
    /// <summary>Correo (si lleva <c>@</c>) o nombre de usuario. No distingue mayúsculas.</summary>
    [MaxLength(254, ErrorMessage = "Máximo 254 caracteres")]
    public string? Identifier { get; set; }

    /// <summary>Compatibilidad: el correo, como antes de los nombres de usuario.</summary>
    [EmailAddress(ErrorMessage = "Ingresa un correo válido")]
    [MaxLength(254, ErrorMessage = "Máximo 254 caracteres")]
    public string? Email { get; set; }

    /// <summary>El identificador sin espacios: el de <see cref="Identifier"/> o, si no llega, el correo.</summary>
    public string Value => (string.IsNullOrWhiteSpace(Identifier) ? Email : Identifier)?.Trim() ?? "";

    /// <summary>Con <c>@</c> se busca por correo; sin él, por nombre de usuario.</summary>
    public bool IsEmail => Value.Contains('@');

    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        if (Value.Length == 0)
        {
            yield return new ValidationResult("Ingresa tu usuario o correo electrónico", ["identifier"]);
        }
    }
}

public class LoginRequest : AccountIdentifierRequest
{
    [Required(ErrorMessage = "La contraseña es obligatoria")]
    [MaxLength(128, ErrorMessage = "Máximo 128 caracteres")]
    public string Password { get; set; } = "";

    /// <summary>
    /// "Recordarme". Sin marcar (por defecto): la sesión termina al cerrar el navegador (cookie de sesión) o tras
    /// <c>Auth:SessionRefreshHours</c> sin actividad. Marcado: cookie persistente de <c>Auth:RefreshTokenDays</c>.
    /// </summary>
    public bool RememberMe { get; set; }
}

public class UserProfileRequest
{
    /// <summary>Foto de hasta ~300 KB (la data URL en base64 ocupa un 33 % más que la imagen).</summary>
    public const int MaxAvatarLength = 400_000;

    [Required(ErrorMessage = "El nombre completo es obligatorio")]
    [MaxLength(120, ErrorMessage = "Máximo 120 caracteres")]
    public string FullName { get; set; } = "";

    [MaxLength(80, ErrorMessage = "Máximo 80 caracteres")]
    public string? Title { get; set; }

    [MaxLength(80, ErrorMessage = "Máximo 80 caracteres")]
    public string? Specialty { get; set; }

    [MaxLength(1000, ErrorMessage = "Máximo 1000 caracteres")]
    public string? Bio { get; set; }

    [Required(ErrorMessage = "Elige un color")]
    [RegularExpression("^#[0-9a-fA-F]{6}$", ErrorMessage = "El color debe tener el formato #RRGGBB")]
    public string AvatarColor { get; set; } = "";

    [MaxLength(MaxAvatarLength, ErrorMessage = "La foto no puede superar 300 KB")]
    [RegularExpression("^data:image/(png|jpeg|webp|gif);base64,[A-Za-z0-9+/]+={0,2}$",
        ErrorMessage = "La foto debe ser una imagen PNG, JPG, WEBP o GIF")]
    public string? AvatarImage { get; set; }

    public UserProfile ToEntity() => new()
    {
        FullName = FullName.Trim(),
        Title = Title?.Trim() ?? "",
        Specialty = Specialty?.Trim() ?? "",
        Bio = Bio?.Trim() ?? "",
        AvatarColor = AvatarColor,
        AvatarImage = string.IsNullOrEmpty(AvatarImage) ? null : AvatarImage,
    };
}

public class PasswordRecoveryRequest : AccountIdentifierRequest;

/// <summary>Cambiar el propio nombre de usuario desde "Mi perfil". Vacío o null lo quita.</summary>
public class UsernameRequest
{
    [Username]
    public string? Username { get; set; }
}

public class PasswordResetRequest
{
    [Required(ErrorMessage = "El enlace no es válido")]
    [MaxLength(100, ErrorMessage = "El enlace no es válido")]
    public string Token { get; set; } = "";

    [Required(ErrorMessage = "La contraseña es obligatoria")]
    [MinLength(8, ErrorMessage = "Mínimo 8 caracteres")]
    [MaxLength(128, ErrorMessage = "Máximo 128 caracteres")]
    public string Password { get; set; } = "";
}

public class AccessRequestRequest : IValidatableObject
{
    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        // El nombre completo se arma con los dos y se guarda en 120 caracteres.
        if ($"{FirstName?.Trim()} {LastName?.Trim()}".Trim().Length > 120)
        {
            yield return new ValidationResult("Nombres y apellidos: máximo 120 caracteres en total", ["lastName"]);
        }
    }

    [Required(ErrorMessage = "El correo es obligatorio")]
    [EmailAddress(ErrorMessage = "Ingresa un correo válido")]
    [MaxLength(254, ErrorMessage = "Máximo 254 caracteres")]
    public string Email { get; set; } = "";

    [Required(ErrorMessage = "El nombre completo es obligatorio")]
    [MaxLength(120, ErrorMessage = "Máximo 120 caracteres")]
    public string FullName { get; set; } = "";

    /// <summary>Opcional. Si llega, el nombre completo se arma con nombres y apellidos.</summary>
    [MaxLength(80, ErrorMessage = "Máximo 80 caracteres")]
    public string? FirstName { get; set; }

    [MaxLength(80, ErrorMessage = "Máximo 80 caracteres")]
    public string? LastName { get; set; }

    /// <summary>Nombre de usuario que propone. Se valida el formato, pero no se reserva.</summary>
    [Username]
    public string? RequestedUsername { get; set; }

    /// <summary>
    /// Código de la clínica (MC-01 D4), que la clínica le da a su personal. Opcional mientras haya una sola clínica
    /// activa. Uno que no existe responde igual, pero la solicitud no se guarda.
    /// </summary>
    [MaxLength(60, ErrorMessage = "Máximo 60 caracteres")]
    public string? InstitutionCode { get; set; }

    [MaxLength(160, ErrorMessage = "Máximo 160 caracteres")]
    public string? Institution { get; set; }

    [MaxLength(1000, ErrorMessage = "Máximo 1000 caracteres")]
    public string? Message { get; set; }
}

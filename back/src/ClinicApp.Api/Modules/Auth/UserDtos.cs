using System.ComponentModel.DataAnnotations;

namespace ClinicApp.Api.Modules.Auth;

// ───────────── Lo que sale (gestión de usuarios, solo admin) ─────────────

/// <summary>
/// Cuenta de usuario para la pantalla de administración. Nunca trae la contraseña ni su hash.
/// <para><c>Status</c>: <c>active</c>, <c>inactive</c>, <c>blocked</c> o <c>pending</c> (activa, pero todavía no eligió
/// su contraseña). <c>Active</c> es <c>status</c> activo o pendiente, como antes.</para>
/// </summary>
public record UserDto(
    Guid Id,
    string Name,
    string Email,
    string? Username,
    string Role,
    Guid? ProfessionalId,
    string? ProfessionalName,
    bool Active,
    string Status,
    DateTime? PasswordSetAt,
    DateTime CreatedAt,
    DateTime? LastLoginAt,
    Guid[] AccessRoleIds);

/// <summary>Respuesta de <c>GET /api/users/username-availability</c>. <c>Message</c> explica por qué no está disponible.</summary>
public record UsernameAvailabilityDto(bool Available, string? Message);

/// <summary>
/// Enlace de un solo uso para elegir la contraseña (<c>/restablecer-contrasena?token=…</c>). El token solo
/// existe en esta respuesta y, si se pidió enviarlo por correo, en ese correo (MSG-01, C11).
/// <c>EmailQueued</c>: el correo quedó en la cola; <c>false</c> si no se pidió, si el correo no está configurado o si
/// la cuenta no tiene correo (el admin copia el enlace).
/// </summary>
public record PasswordLinkDto(string Url, DateTime ExpiresAt, bool EmailQueued = false);

/// <summary>
/// Respuesta de crear una cuenta: el usuario y el enlace para que elija su contraseña. Sin enlace (<c>null</c>) cuando
/// la persona ya tenía cuenta en otra clínica: solo se creó su ficha en esta (MC-01 § 6), y su contraseña es suya.
/// </summary>
public record UserCreatedDto(UserDto User, PasswordLinkDto? PasswordLink);

// ───────────── Lo que entra ─────────────

public class UserCreateRequest
{
    [Required(ErrorMessage = "El nombre es obligatorio")]
    [MinLength(3, ErrorMessage = "Mínimo 3 caracteres")]
    [MaxLength(120, ErrorMessage = "Máximo 120 caracteres")]
    public string Name { get; set; } = "";

    [Required(ErrorMessage = "El correo es obligatorio")]
    [EmailAddress(ErrorMessage = "Ingresa un correo válido")]
    [MaxLength(254, ErrorMessage = "Máximo 254 caracteres")]
    public string Email { get; set; } = "";

    [Required(ErrorMessage = "Elige un rol")]
    [AllowedValues(Roles.Admin, Roles.Recepcion, Roles.Medico, Roles.Inventario, ErrorMessage = "Elige un rol válido")]
    public string Role { get; set; } = "";

    /// <summary>Profesional del catálogo que es esta persona (o null). Un profesional tiene como máximo una cuenta.</summary>
    public Guid? ProfessionalId { get; set; }

    /// <summary>
    /// Nombre de usuario opcional. Al crear: null o "" = sin usuario. Al editar: null (o no enviarlo) lo deja como
    /// está y "" lo quita, para que quien solo cambia el nombre no lo borre sin querer.
    /// </summary>
    [Username]
    public string? Username { get; set; }

    /// <summary>
    /// Solo al crear: la solicitud de acceso aprobada de la que sale esta cuenta. En la misma transacción la solicitud
    /// queda en <c>created</c> y vinculada. Se ignora al editar.
    /// </summary>
    public Guid? AccessRequestId { get; set; }

    /// <summary>
    /// Roles de acceso (ADM-03), al menos uno. Sin enviarlos: al crear, el rol de sistema de su rol base; al editar,
    /// se conservan.
    /// </summary>
    public List<Guid>? AccessRoleIds { get; set; }

    /// <summary>
    /// Solo al crear (ADM-05, F7): nombres y apellidos de la persona nueva. Si la cuenta se vincula con un profesional,
    /// se usa la persona del profesional y estos se ignoran. Sin ellos, se separa <see cref="Name"/>.
    /// </summary>
    [MaxLength(80, ErrorMessage = "Máximo 80 caracteres")]
    public string? FirstName { get; set; }

    [MaxLength(80, ErrorMessage = "Máximo 80 caracteres")]
    public string? LastName { get; set; }

    /// <summary>Solo al crear (MSG-01, C11): además de devolver el enlace, lo envía por correo. Se ignora al editar.</summary>
    public bool SendEmail { get; set; }
}

public class UserUpdateRequest : UserCreateRequest
{
    /// <summary>
    /// Compatibilidad: <c>false</c> desactiva la cuenta. Solo se usa si no llega <see cref="Status"/>.
    /// </summary>
    public bool Active { get; set; } = true;

    /// <summary><c>active</c>, <c>inactive</c> o <c>blocked</c>. Si no llega, se usa <see cref="Active"/>.</summary>
    [AllowedValues(null, AccountStatuses.Active, AccountStatuses.Inactive, AccountStatuses.Blocked,
        ErrorMessage = "Elige un estado válido")]
    public string? Status { get; set; }

    /// <summary>El estado que pide el request: <see cref="Status"/> o, si no llega, el de <see cref="Active"/>.</summary>
    public string RequestedStatus => Status ?? (Active ? AccountStatuses.Active : AccountStatuses.Inactive);
}

/// <summary>
/// Body opcional de <c>POST /api/users/{id}/password-link</c>. <c>RevokeSessions</c> ("Restablecer acceso") cierra
/// además las sesiones abiertas de la cuenta. <c>SendEmail</c> envía además el enlace por correo (MSG-01, C11).
/// </summary>
public class PasswordLinkRequest
{
    public bool RevokeSessions { get; set; }

    public bool SendEmail { get; set; }
}

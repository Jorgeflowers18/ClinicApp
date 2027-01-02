using ClinicApp.Api.Common.Tenancy;
namespace ClinicApp.Api.Modules.Auth;

/// <summary>
/// La persona que inicia sesión. Tabla <c>users</c>. Su rol, su profesional y sus roles de acceso son de cada clínica
/// donde trabaja: están en su ficha (<see cref="Staff.StaffMember"/>, MC-01 D1).
/// </summary>
public class User
{
    public Guid Id { get; set; }

    /// <summary>Siempre en minúsculas y sin espacios, para que el inicio de sesión no distinga mayúsculas.</summary>
    public string Email { get; set; } = "";

    public string Name { get; set; } = "";

    /// <summary>
    /// Nombre de usuario para iniciar sesión sin el correo (<see cref="Usernames"/>). Opcional, único y siempre en
    /// minúsculas.
    /// </summary>
    public string? Username { get; set; }

    /// <summary>Contraseña cifrada con PasswordHasher (PBKDF2). Nunca se guarda ni se devuelve la contraseña.</summary>
    public string PasswordHash { get; set; } = "";

    /// <summary>
    /// Cuándo la persona eligió su contraseña con un enlace (o la cuenta se sembró con una). <c>null</c> mientras
    /// no usa su invitación: la cuenta se muestra como <see cref="AccountStatuses.Pending"/>.
    /// </summary>
    public DateTime? PasswordSetAt { get; set; }

    /// <summary>
    /// De la persona, en <b>todas</b> sus clínicas (MC-01): <see cref="AccountStatuses.Active"/>,
    /// <see cref="AccountStatuses.Inactive"/> o <see cref="AccountStatuses.Blocked"/> (suspendida por seguridad). Inactiva
    /// y bloqueada no pueden iniciar ni renovar la sesión. La baja en una sola clínica es el estado de su ficha.
    /// </summary>
    public string Status { get; set; } = AccountStatuses.Active;

    /// <summary>
    /// <c>Status == active</c>. Columna generada por la base (solo lectura): las consultas que filtran por cuentas
    /// activas siguen igual. Se cambia con <see cref="Status"/>, y se actualiza al guardar.
    /// </summary>
    public bool Active { get; private set; } = true;

    /// <summary>Perfil de "Mi perfil". <c>null</c> hasta que el usuario lo completa en su primer ingreso.</summary>
    public UserProfile? Profile { get; set; }

    public DateTime CreatedAt { get; set; }
    public DateTime? LastLoginAt { get; set; }

    // ───── Segundo factor de las cuentas de plataforma (PL-02) ─────

    /// <summary>
    /// El secreto TOTP en Base32, cifrado con <see cref="Common.SecretProtector"/>. Nunca se devuelve. Con
    /// <see cref="TotpEnabledAt"/> en null es uno pendiente de confirmar.
    /// </summary>
    public string? TotpSecret { get; set; }

    /// <summary>Cuándo se confirmó el segundo factor. <c>null</c> mientras no está configurado.</summary>
    public DateTime? TotpEnabledAt { get; set; }

    /// <summary>El último paso de tiempo usado: un código no sirve dos veces.</summary>
    public long? TotpLastStep { get; set; }

    /// <summary>El pase vigente para el segundo paso del login (solo vale el último). <c>null</c>: ninguno.</summary>
    public Guid? SecondFactorPassId { get; set; }

    /// <summary>Códigos equivocados seguidos con el pase vigente. A los 5, el pase deja de valer.</summary>
    public int SecondFactorFailures { get; set; }
}

/// <summary>
/// Un código de respaldo del segundo factor (PL-02): 10 por cuenta, de un solo uso, para cuando no está el teléfono.
/// Solo se guarda su hash. Al generar otros, los anteriores se borran.
/// </summary>
public class UserRecoveryCode
{
    public Guid Id { get; set; }
    public Guid UserId { get; set; }

    /// <summary>SHA-256 en hexadecimal del código normalizado (sin guion, en minúsculas).</summary>
    public string CodeHash { get; set; } = "";

    public DateTime CreatedAt { get; set; }
    public DateTime? UsedAt { get; set; }
}

/// <summary>Perfil del usuario. Se guarda como JSON (jsonb) dentro de la fila del usuario.</summary>
public class UserProfile
{
    public string FullName { get; set; } = "";
    public string Title { get; set; } = "";
    public string Specialty { get; set; } = "";
    public string Bio { get; set; } = "";
    public string AvatarColor { get; set; } = "";

    /// <summary>Foto como data URL en base64 (<c>data:image/png;base64,...</c>), o <c>null</c>.</summary>
    public string? AvatarImage { get; set; }
}

/// <summary>
/// Token de refresh: permite renovar la sesión sin volver a escribir la contraseña. Viaja en una
/// cookie httpOnly. En la base solo se guarda su hash (SHA-256): si alguien lee la tabla, no puede
/// usar los tokens.
/// </summary>
public class RefreshToken
{
    public Guid Id { get; set; }
    public Guid UserId { get; set; }
    public User User { get; set; } = null!;

    /// <summary>
    /// La clínica de esta sesión (MC-01 D9): al renovar, el token nuevo es de la misma clínica. Sin filtro. <c>null</c>: una
    /// sesión de plataforma (PL-01), que al renovarse sigue siendo de plataforma.
    /// </summary>
    public Guid? InstitutionId { get; set; }

    public string TokenHash { get; set; } = "";
    public DateTime CreatedAt { get; set; }
    public DateTime ExpiresAt { get; set; }

    /// <summary>Cuándo dejó de valer: al renovar la sesión (rotación), al cerrarla o al cambiar la contraseña.</summary>
    public DateTime? RevokedAt { get; set; }

    /// <summary>Token que lo reemplazó al renovar la sesión. Vacío si se revocó por otro motivo.</summary>
    public Guid? ReplacedByTokenId { get; set; }

    /// <summary>
    /// "Recordarme": la cookie sobrevive al cierre del navegador y la sesión dura <c>Auth:RefreshTokenDays</c>.
    /// Si no, es una cookie de sesión y vence tras <c>Auth:SessionRefreshHours</c>. Se hereda al renovar.
    /// </summary>
    public bool Persistent { get; set; }
}

/// <summary>Token de un solo uso para restablecer la contraseña. Solo se guarda su hash.</summary>
public class PasswordResetToken
{
    public Guid Id { get; set; }
    public Guid UserId { get; set; }
    public User User { get; set; } = null!;
    public string TokenHash { get; set; } = "";
    public DateTime CreatedAt { get; set; }
    public DateTime ExpiresAt { get; set; }
    public DateTime? UsedAt { get; set; }
}

/// <summary>
/// Solicitud de acceso enviada desde "Solicitar acceso". La revisa un administrador (Accesos → Solicitudes de
/// acceso), que la aprueba o rechaza y la vincula con una cuenta. Un correo tiene como máximo una solicitud
/// abierta (que no esté en <see cref="AccessRequestStatus.Created"/>): si vuelve a pedir acceso, se actualiza esa.
/// </summary>
public class AccessRequest : ITenantEntity
{
    /// <summary>La clínica (MC-01). La pone la API al guardar.</summary>
    public Guid InstitutionId { get; set; }

    public Guid Id { get; set; }
    public string Email { get; set; } = "";

    /// <summary>"Nombres Apellidos". Las solicitudes viejas solo tenían este campo (la migración lo separó).</summary>
    public string FullName { get; set; } = "";

    public string FirstName { get; set; } = "";
    public string LastName { get; set; } = "";

    /// <summary>Nombre de usuario que propone la persona, en minúsculas. No se reserva: se comprueba al crear la cuenta.</summary>
    public string? RequestedUsername { get; set; }

    public string Institution { get; set; } = "";
    public string Message { get; set; } = "";

    /// <summary>Uno de <see cref="AccessRequestStatus"/>.</summary>
    public string Status { get; set; } = AccessRequestStatus.Pending;

    /// <summary>Último cambio de estado hecho por un administrador, y quién lo hizo.</summary>
    public DateTime? ReviewedAt { get; set; }
    public Guid? ReviewedByUserId { get; set; }

    /// <summary>
    /// Persona que el admin eligió al aprobar. Es una anotación, no vincula: una cuenta existente o un profesional
    /// que todavía no tiene cuenta.
    /// </summary>
    public Guid? SuggestedUserId { get; set; }
    public Guid? SuggestedProfessionalId { get; set; }

    /// <summary>La cuenta creada o vinculada. Solo con <see cref="AccessRequestStatus.Created"/>.</summary>
    public Guid? LinkedUserId { get; set; }

    public DateTime CreatedAt { get; set; }

    /// <summary>Último cambio de cualquier tipo, también cuando la persona vuelve a pedir acceso. Ordena el listado.</summary>
    public DateTime UpdatedAt { get; set; }
}

/// <summary>Estados de una cuenta. Son los valores del frontend (<c>state</c> de la cuenta).</summary>
public static class AccountStatuses
{
    public const string Active = "active";
    public const string Inactive = "inactive";
    public const string Blocked = "blocked";

    /// <summary>No se guarda: es una cuenta activa que todavía no eligió su contraseña (<see cref="User.PasswordSetAt"/>).</summary>
    public const string Pending = "pending";

    /// <summary>Los que se guardan en <c>users.status</c>.</summary>
    public static readonly IReadOnlyList<string> Stored = [Active, Inactive, Blocked];
}

/// <summary>Estados de una solicitud de acceso: los mismos valores del frontend (<c>AccessRequest.state</c>).</summary>
public static class AccessRequestStatus
{
    public const string Pending = "pending";
    public const string Reviewed = "reviewed";
    public const string Approved = "approved";
    public const string Rejected = "rejected";

    /// <summary>Cuenta creada o vinculada. Es final, y solo se llega creando o vinculando la cuenta, nunca a mano.</summary>
    public const string Created = "created";

    public static readonly IReadOnlyList<string> All = [Pending, Reviewed, Approved, Rejected, Created];

    private static readonly Dictionary<string, string[]> Allowed = new()
    {
        [Pending] = [Reviewed, Approved, Rejected],
        [Reviewed] = [Approved, Rejected],
        // Aprobada → aprobada: el admin vuelve a aprobar para cambiar la persona elegida (el front lo permite).
        [Approved] = [Approved, Rejected],
        [Rejected] = [Reviewed],
        [Created] = [],
    };

    /// <summary>¿El admin puede pasar a mano de <paramref name="from"/> a <paramref name="to"/>?</summary>
    public static bool CanChange(string from, string to) =>
        Allowed.TryGetValue(from, out var targets) && targets.Contains(to);
}

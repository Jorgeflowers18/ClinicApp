namespace ClinicApp.Api.Modules.Auth;

/// <summary>Usuario del sistema (personal de la clínica). Tabla <c>users</c>.</summary>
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

    /// <summary>Uno de <see cref="Roles"/>.</summary>
    public string Role { get; set; } = Roles.Recepcion;

    /// <summary>
    /// Profesional vinculado (catálogo de profesionales de <c>appointments</c>). Sin llave foránea
    /// hasta que exista esa tabla.
    /// </summary>
    public Guid? ProfessionalId { get; set; }

    /// <summary>
    /// <see cref="AccountStatuses.Active"/>, <see cref="AccountStatuses.Inactive"/> (ya no trabaja en la clínica) o
    /// <see cref="AccountStatuses.Blocked"/> (suspendida por seguridad). Inactiva y bloqueada no pueden iniciar ni
    /// renovar la sesión.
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

/// <summary>Solicitud de acceso enviada desde "Solicitar acceso". La revisa un administrador.</summary>
public class AccessRequest
{
    public Guid Id { get; set; }
    public string Email { get; set; } = "";
    public string FullName { get; set; } = "";
    public string Institution { get; set; } = "";
    public string Message { get; set; } = "";

    /// <summary><c>pendiente</c> al crearse. Los demás estados se definirán con la pantalla de revisión.</summary>
    public string Status { get; set; } = AccessRequestStatus.Pendiente;

    public DateTime CreatedAt { get; set; }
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

public static class AccessRequestStatus
{
    public const string Pendiente = "pendiente";
}

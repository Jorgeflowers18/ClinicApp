using ClinicApp.Api.Data;
using ClinicApp.Api.Modules.Auth;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace ClinicApp.Api.Modules.Platform;

/// <summary>
/// Las cuentas de plataforma (PL-01 § 4 y § 5). Las usan <see cref="PlatformAdminsController"/> y el comando del
/// servidor (<see cref="PlatformCommands"/>). Una cuenta de plataforma no puede ser personal de ninguna clínica, ni al
/// revés: la base no lo puede exigir (son dos tablas), así que se controla aquí y en la gestión del personal.
/// </summary>
public static class PlatformAccounts
{
    public const string ClinicStaffEmail = "Ese correo ya es personal de una clínica. Usa otro.";
    public const string AlreadyPlatform = "Ese correo ya es de una cuenta de plataforma.";

    /// <summary>Lo que ve el personal de una clínica: no dice por qué (P5).</summary>
    public const string EmailNotAllowed = "No se puede usar este correo. Usa otro.";

    /// <summary>¿Es una cuenta de plataforma activa, con la cuenta activa?</summary>
    public static Task<bool> IsActiveAdminAsync(AppDbContext db, Guid userId, CancellationToken cancellationToken) =>
        db.PlatformAdmins.AnyAsync(admin => admin.UserId == userId && admin.Active
            && db.Users.Any(user => user.Id == userId && user.Active), cancellationToken);

    /// <summary>¿La cuenta es o fue de la plataforma? (aunque esté desactivada: no puede pasar a una clínica).</summary>
    public static Task<bool> IsPlatformAccountAsync(AppDbContext db, Guid userId, CancellationToken cancellationToken) =>
        db.PlatformAdmins.AnyAsync(admin => admin.UserId == userId, cancellationToken);

    /// <summary>¿El correo (ya normalizado) es de una cuenta de plataforma?</summary>
    public static Task<bool> IsPlatformEmailAsync(AppDbContext db, string email, CancellationToken cancellationToken) =>
        db.PlatformAdmins.AnyAsync(admin => db.Users.Any(user => user.Id == admin.UserId && user.Email == email), cancellationToken);

    /// <summary>¿La cuenta tiene ficha en alguna clínica, activa o no?</summary>
    public static Task<bool> IsClinicStaffAsync(AppDbContext db, Guid userId, CancellationToken cancellationToken) =>
        db.StaffMembers.IgnoreQueryFilters().AnyAsync(member => member.UserId == userId, cancellationToken);

    public sealed record InviteResult(User? User, PasswordLinkDto? Link, string? Error);

    /// <summary>
    /// Crea una cuenta de plataforma sin contraseña y su enlace para elegirla (72 horas, <c>Auth:InvitationHours</c>,
    /// con la dirección de la plataforma). Si el correo ya tiene una cuenta que no es personal de ninguna clínica, solo
    /// la agrega a <c>platform_admins</c> (con enlace si todavía no eligió su contraseña). Guarda los cambios.
    /// </summary>
    public static async Task<InviteResult> InviteAsync(
        AppDbContext db, AuthOptions auth, PlatformOptions platform, IPasswordHasher<User> hasher,
        string email, string name, Guid? createdByUserId, CancellationToken cancellationToken)
    {
        email = AuthController.NormalizeEmail(email);
        var user = await db.Users.FirstOrDefaultAsync(entry => entry.Email == email, cancellationToken);
        if (user is not null)
        {
            if (await IsClinicStaffAsync(db, user.Id, cancellationToken)) return new(null, null, ClinicStaffEmail);
            if (await IsPlatformAccountAsync(db, user.Id, cancellationToken)) return new(null, null, AlreadyPlatform);
        }
        else
        {
            user = new User { Id = Guid.CreateVersion7(), Email = email, Name = name.Trim(), CreatedAt = DateTime.UtcNow };
            // Contraseña aleatoria que nadie conoce: no puede entrar hasta usar el enlace.
            user.PasswordHash = hasher.HashPassword(user, TokenService.NewOpaqueToken());
            db.Users.Add(user);
        }

        db.PlatformAdmins.Add(new PlatformAdmin { UserId = user.Id, CreatedAt = DateTime.UtcNow, CreatedByUserId = createdByUserId });
        await db.SaveChangesAsync(cancellationToken);

        var link = user.PasswordSetAt is null ? await CreateLinkAsync(db, auth, platform, user.Id, cancellationToken) : null;
        return new(user, link, null);
    }

    /// <summary>
    /// Un enlace nuevo de un solo uso para elegir la contraseña, con la dirección de la plataforma. Los anteriores
    /// dejan de valer.
    /// </summary>
    public static Task<PasswordLinkDto> CreateLinkAsync(
        AppDbContext db, AuthOptions auth, PlatformOptions platform, Guid userId, CancellationToken cancellationToken) =>
        db.CreatePasswordLinkAsync(auth, userId, TimeSpan.FromHours(auth.InvitationHours), cancellationToken, platform.BaseUrl);

    /// <summary>Los cambios de cuentas de plataforma se atienden de a uno (para no desactivar la última activa dos veces).</summary>
    public static Task LockAsync(AppDbContext db, CancellationToken cancellationToken) =>
        db.Database.ExecuteSqlAsync($"SELECT pg_advisory_xact_lock(hashtext({"platform-admins"}))", cancellationToken);
}

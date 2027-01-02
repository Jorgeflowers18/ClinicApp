using System.ComponentModel.DataAnnotations;
using ClinicApp.Api.Common;
using ClinicApp.Api.Data;
using ClinicApp.Api.Modules.Auth;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace ClinicApp.Api.Modules.Platform;

/// <summary>Una cuenta de plataforma en la lista de "Cuentas".</summary>
public record PlatformAdminDto(
    Guid Id, string Name, string Email, bool Active, bool PasswordSet, bool SecondFactorEnabled, DateTime CreatedAt, DateTime? LastLoginAt);

/// <summary>La cuenta invitada y su enlace para elegir la contraseña (null si ya tenía una).</summary>
public record PlatformAdminCreatedDto(PlatformAdminDto Admin, PasswordLinkDto? PasswordLink);

public class PlatformAdminInviteRequest
{
    [Required(ErrorMessage = "Ingresa el correo")]
    [EmailAddress(ErrorMessage = "Ingresa un correo válido")]
    [MaxLength(254, ErrorMessage = "El correo no puede tener más de 254 caracteres")]
    public string Email { get; set; } = "";

    [Required(ErrorMessage = "Ingresa el nombre")]
    [MaxLength(120, ErrorMessage = "El nombre no puede tener más de 120 caracteres")]
    public string Name { get; set; } = "";
}

public class PlatformAdminUpdateRequest
{
    [Required(ErrorMessage = "Indica si la cuenta queda activa")]
    public bool? Active { get; set; }
}

/// <summary>
/// Las cuentas de plataforma (PL-01 § 4.2). Solo por la superficie de la plataforma y con una sesión de plataforma; si
/// no, 404. Sin correo (P18), cada invitación y cada enlace se devuelven para copiarlos.
/// </summary>
[ApiController]
[Route("api/platform/admins")]
[RequirePlatform]
public sealed class PlatformAdminsController(
    AppDbContext db, AuthOptions auth, PlatformOptions platform, IPasswordHasher<User> hasher, SecondFactorService secondFactor) : ControllerBase
{
    [HttpGet]
    public async Task<ActionResult<List<PlatformAdminDto>>> List(CancellationToken cancellationToken) =>
        await Query(null).ToListAsync(cancellationToken);

    /// <summary>POST /api/platform/admins → 201 con la cuenta y su enlace (vale 72 horas).</summary>
    [HttpPost]
    public async Task<ActionResult<PlatformAdminCreatedDto>> Invite(PlatformAdminInviteRequest request, CancellationToken cancellationToken)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        await PlatformAccounts.LockAsync(db, cancellationToken);
        var result = await PlatformAccounts.InviteAsync(db, auth, platform, hasher, request.Email, request.Name, User.GetUserId(), cancellationToken);
        if (result.Error is { } error) return this.FieldConflict("email", error);
        await transaction.CommitAsync(cancellationToken);

        var admin = await Query(result.User!.Id).FirstAsync(cancellationToken);
        return StatusCode(StatusCodes.Status201Created, new PlatformAdminCreatedDto(admin, result.Link));
    }

    /// <summary>
    /// Un enlace nuevo para otra cuenta de plataforma (invitación vencida o contraseña olvidada). Anula los anteriores y
    /// cierra sus sesiones. No sirve para la propia cuenta.
    /// </summary>
    [HttpPost("{userId:guid}/password-link")]
    public async Task<ActionResult<PasswordLinkDto>> PasswordLink(Guid userId, CancellationToken cancellationToken)
    {
        if (userId == User.GetUserId())
        {
            return Problem(statusCode: StatusCodes.Status409Conflict, title: "No puedes generar un enlace para tu propia cuenta",
                detail: "Pídeselo a otra cuenta de plataforma.");
        }
        if (!await db.PlatformAdmins.AnyAsync(admin => admin.UserId == userId, cancellationToken)) return NotFoundAdmin();

        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        var link = await PlatformAccounts.CreateLinkAsync(db, auth, platform, userId, cancellationToken);
        await db.RevokeAllSessionsAsync(userId, cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return link;
    }

    /// <summary>
    /// PL-02: para otra cuenta que perdió el teléfono y los códigos de respaldo. Borra su segundo factor (lo configura de
    /// nuevo en su próximo ingreso) y cierra sus sesiones. Para la propia está "Cambiar de teléfono". Si es la única
    /// cuenta, el comando del servidor <c>platform-admin reset-second-factor</c>.
    /// </summary>
    [HttpPost("{userId:guid}/reset-second-factor")]
    public async Task<IActionResult> ResetSecondFactor(Guid userId, CancellationToken cancellationToken)
    {
        if (userId == User.GetUserId())
        {
            return Problem(statusCode: StatusCodes.Status409Conflict, title: "Para tu propia cuenta usa «Cambiar de teléfono»");
        }
        if (!await db.PlatformAdmins.AnyAsync(admin => admin.UserId == userId, cancellationToken)) return NotFoundAdmin();

        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        await secondFactor.LockAsync(userId, cancellationToken);
        var user = await db.Users.FirstAsync(entry => entry.Id == userId, cancellationToken);
        await secondFactor.ClearAsync(user, cancellationToken);
        await db.RevokeAllSessionsAsync(userId, cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return NoContent();
    }

    /// <summary>Activa o desactiva una cuenta. Al desactivarla se cierran sus sesiones. Siempre queda una activa.</summary>
    [HttpPatch("{userId:guid}")]
    public async Task<ActionResult<PlatformAdminDto>> Update(Guid userId, PlatformAdminUpdateRequest request, CancellationToken cancellationToken)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        await PlatformAccounts.LockAsync(db, cancellationToken);
        var admin = await db.PlatformAdmins.FirstOrDefaultAsync(entry => entry.UserId == userId, cancellationToken);
        if (admin is null) return NotFoundAdmin();

        var active = request.Active!.Value;
        if (!active && admin.Active)
        {
            if (userId == User.GetUserId()) return this.FieldConflict("active", "No puedes desactivar tu propia cuenta");
            var othersActive = await db.PlatformAdmins.AnyAsync(other => other.UserId != userId && other.Active
                && db.Users.Any(user => user.Id == other.UserId && user.Active), cancellationToken);
            if (!othersActive) return this.FieldConflict("active", "Tiene que quedar al menos una cuenta de plataforma activa");
            await db.RevokeAllSessionsAsync(userId, cancellationToken);
        }
        admin.Active = active;
        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        return await Query(userId).FirstAsync(cancellationToken);
    }

    /// <summary>Las cuentas (o solo la de <paramref name="userId"/>), por nombre. Se filtra antes de armar el DTO, para que EF lo traduzca.</summary>
    private IQueryable<PlatformAdminDto> Query(Guid? userId) =>
        from admin in db.PlatformAdmins.AsNoTracking()
        join user in db.Users.AsNoTracking() on admin.UserId equals user.Id
        where userId == null || user.Id == userId
        orderby user.Name
        select new PlatformAdminDto(user.Id, user.Name, user.Email, admin.Active && user.Active, user.PasswordSetAt != null, user.TotpEnabledAt != null, admin.CreatedAt, user.LastLoginAt);

    private ObjectResult NotFoundAdmin() => Problem(statusCode: StatusCodes.Status404NotFound, title: "La cuenta de plataforma no existe");
}

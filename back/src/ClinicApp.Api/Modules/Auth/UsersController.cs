using ClinicApp.Api.Common;
using ClinicApp.Api.Data;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.EntityFrameworkCore;

namespace ClinicApp.Api.Modules.Auth;

/// <summary>
/// Gestión de usuarios: /api/users. Solo admin, salvo la consulta de disponibilidad del nombre de usuario.
/// <list type="bullet">
/// <item>Las cuentas no se borran: se desactivan (los registros guardan quién los hizo).</item>
/// <item>Una cuenta nueva no tiene contraseña usable: recibe un enlace de un solo uso para elegirla. Hasta usarlo,
/// se muestra como <c>pending</c>.</item>
/// <item>El admin no puede desactivarse, bloquearse ni quitarse el rol a sí mismo, y siempre queda al menos un
/// admin activo.</item>
/// <item>Al desactivar, bloquear o cambiar el rol se cierran las sesiones de esa cuenta.</item>
/// </list>
/// </summary>
[ApiController]
[Route("api/users")]
[Authorize]
public sealed class UsersController(AppDbContext db, AuthOptions options, IPasswordHasher<User> passwordHasher) : ControllerBase
{
    private const string DuplicateEmail = "Ya existe una cuenta con ese correo";
    private const string LastAdmin = "Debe quedar al menos un administrador activo";

    /// <summary>GET /api/users → todas las cuentas, también las inactivas, por nombre. Sin paginar: son decenas.</summary>
    [HttpGet]
    [Authorize(Roles = Roles.Admin)]
    public Task<List<UserDto>> List(CancellationToken cancellationToken) =>
        Project(db.Users.AsNoTracking().OrderBy(user => user.Name)).ToListAsync(cancellationToken);

    /// <summary>
    /// GET /api/users/username-availability?username=…&amp;excludeUserId=… → si el nombre de usuario tiene un formato
    /// válido y está libre. Lo usan "Gestionar acceso" (admin) y "Mi perfil" (cualquier sesión): para quien no es
    /// admin, la cuenta excluida es siempre la suya.
    /// </summary>
    [HttpGet("username-availability")]
    public async Task<UsernameAvailabilityDto> UsernameAvailability(
        [FromQuery] string? username, [FromQuery] Guid? excludeUserId, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(username)) return new(false, "Ingresa un nombre de usuario.");
        if (Usernames.Validate(username) is { } error) return new(false, error);

        var exclude = User.IsInRole(Roles.Admin) ? excludeUserId : User.GetUserId();
        var normalized = Usernames.Normalize(username);
        var taken = await db.Users.AnyAsync(user => user.Username == normalized && user.Id != exclude, cancellationToken);
        return taken ? new(false, Usernames.Taken) : new(true, null);
    }

    /// <summary>
    /// POST /api/users → 201 con la cuenta y el enlace para que la persona elija su contraseña
    /// (vale <c>Auth:InvitationHours</c>, 72 horas).
    /// </summary>
    [HttpPost]
    [Authorize(Roles = Roles.Admin)]
    public async Task<ActionResult<UserCreatedDto>> Create(UserCreateRequest request, CancellationToken cancellationToken)
    {
        var email = AuthController.NormalizeEmail(request.Email);
        var username = Usernames.Normalize(request.Username);
        if (await CheckAsync(null, email, username, request.ProfessionalId, cancellationToken) is { } error) return error;

        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);

        // Cuenta creada desde una solicitud: tiene que estar aprobada. Su fila queda bloqueada hasta el final, así
        // dos admins no crean dos cuentas para la misma solicitud.
        AccessRequest? accessRequest = null;
        if (request.AccessRequestId is { } accessRequestId)
        {
            accessRequest = await AccessRequestsController.LockAsync(db, accessRequestId, cancellationToken);
            if (accessRequest is null) return Problem(statusCode: StatusCodes.Status404NotFound, title: "Solicitud no encontrada");
            if (AccessRequestsController.LinkError(accessRequest, userId: null) is { } linkError) return this.FieldConflict("accessRequestId", linkError);
        }

        var user = new User
        {
            Id = Guid.CreateVersion7(),
            Email = email,
            Username = username,
            Name = request.Name.Trim(),
            Role = request.Role,
            ProfessionalId = request.ProfessionalId,
            CreatedAt = DateTime.UtcNow,
        };
        // Contraseña aleatoria que nadie conoce: no puede iniciar sesión hasta usar el enlace (queda pendiente).
        user.PasswordHash = passwordHasher.HashPassword(user, TokenService.NewOpaqueToken());
        db.Users.Add(user);
        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException exception) when (this.ToConflict(exception) is { } conflict)
        {
            // Otra alta simultánea ganó el mismo correo, usuario o profesional.
            return conflict;
        }

        if (accessRequest is not null)
        {
            AccessRequestsController.MarkLinked(accessRequest, user.Id, User.GetUserId());
            await db.SaveChangesAsync(cancellationToken);
        }

        var link = await db.CreatePasswordLinkAsync(options, user.Id, TimeSpan.FromHours(options.InvitationHours), cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        return StatusCode(StatusCodes.Status201Created, new UserCreatedDto(await GetDtoAsync(user.Id, cancellationToken), link));
    }

    /// <summary>PUT /api/users/{id}: nombre, correo, usuario, rol, profesional vinculado y estado.</summary>
    [HttpPut("{id:guid}")]
    [Authorize(Roles = Roles.Admin)]
    public async Task<ActionResult<UserDto>> Update(Guid id, UserUpdateRequest request, CancellationToken cancellationToken)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        var user = await db.Users.FirstOrDefaultAsync(entry => entry.Id == id, cancellationToken);
        if (user is null) return UserNotFound();

        var status = request.RequestedStatus;
        // Si llegó "status", el error va en ese campo; si no, en "active", como antes.
        var statusField = request.Status is null ? "active" : "status";
        var wasActive = user.Status == AccountStatuses.Active;
        var losesAdmin = user.Role == Roles.Admin && wasActive && (request.Role != Roles.Admin || status != AccountStatuses.Active);
        if (id == User.GetUserId())
        {
            if (status == AccountStatuses.Inactive) return this.FieldConflict(statusField, "No puedes desactivar tu propia cuenta");
            if (status == AccountStatuses.Blocked) return this.FieldConflict(statusField, "No puedes bloquear tu propia cuenta");
            if (request.Role != Roles.Admin) return this.FieldConflict("role", "No puedes quitarte el rol de administrador");
        }
        // Con las reglas de arriba solo pasa si quien llama ya perdió el rol y su token aún no vence (15 min).
        if (losesAdmin && !await db.Users.AnyAsync(other => other.Id != id && other.Active && other.Role == Roles.Admin, cancellationToken))
        {
            return this.FieldConflict(status == AccountStatuses.Active ? "role" : statusField, LastAdmin);
        }

        var email = AuthController.NormalizeEmail(request.Email);
        // null: no se envió y se conserva; "": se quita.
        var username = request.Username is null ? user.Username : Usernames.Normalize(request.Username);
        if (await CheckAsync(id, email, username, request.ProfessionalId, cancellationToken) is { } error) return error;

        var endSessions = user.Role != request.Role || (wasActive && status != AccountStatuses.Active);
        user.Name = request.Name.Trim();
        user.Email = email;
        user.Username = username;
        user.Role = request.Role;
        user.ProfessionalId = request.ProfessionalId;
        user.Status = status;
        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException exception) when (this.ToConflict(exception) is { } conflict)
        {
            return conflict;
        }

        // Con otro rol, desactivada o bloqueada, la sesión no se renueva: vuelve a entrar (si puede) con sus permisos nuevos.
        if (endSessions) await db.RevokeAllSessionsAsync(id, cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        return await GetDtoAsync(id, cancellationToken);
    }

    /// <summary>
    /// POST /api/users/{id}/password-link → un enlace nuevo para elegir la contraseña (invitación vencida, olvido o
    /// "Restablecer acceso"). El anterior deja de valer. Con <c>{ "revokeSessions": true }</c> además se cierran sus
    /// sesiones. Una cuenta desactivada o bloqueada responde 409.
    /// </summary>
    [HttpPost("{id:guid}/password-link")]
    [Authorize(Roles = Roles.Admin)]
    public async Task<ActionResult<PasswordLinkDto>> CreatePasswordLink(
        Guid id,
        [FromBody(EmptyBodyBehavior = EmptyBodyBehavior.Allow)] PasswordLinkRequest? request,
        CancellationToken cancellationToken)
    {
        var user = await db.Users.AsNoTracking()
            .Select(entry => new { entry.Id, entry.Status })
            .FirstOrDefaultAsync(entry => entry.Id == id, cancellationToken);
        if (user is null) return UserNotFound();
        if (user.Status == AccountStatuses.Blocked) return this.FieldConflict("active", "La cuenta está bloqueada: desbloquéala antes de generar un enlace");
        if (user.Status != AccountStatuses.Active) return this.FieldConflict("active", "La cuenta está desactivada: actívala antes de generar un enlace");

        var link = await db.CreatePasswordLinkAsync(options, id, TimeSpan.FromHours(options.InvitationHours), cancellationToken);
        if (request?.RevokeSessions == true) await db.RevokeAllSessionsAsync(id, cancellationToken);
        return link;
    }

    /// <summary>
    /// Correo y nombre de usuario libres, y profesional existente y sin otra cuenta. Devuelve el error, o null.
    /// </summary>
    private async Task<ObjectResult?> CheckAsync(Guid? userId, string email, string? username, Guid? professionalId, CancellationToken cancellationToken)
    {
        if (await db.Users.AnyAsync(user => user.Email == email && user.Id != userId, cancellationToken))
        {
            return this.FieldConflict("email", DuplicateEmail);
        }

        if (username is not null && await db.Users.AnyAsync(user => user.Username == username && user.Id != userId, cancellationToken))
        {
            return this.FieldConflict("username", Usernames.Taken);
        }

        if (professionalId is { } wanted)
        {
            if (!await db.Professionals.AnyAsync(professional => professional.Id == wanted, cancellationToken))
            {
                ModelState.AddModelError("professionalId", "El profesional no existe");
                return this.ValidationError(ModelState);
            }
            if (await db.Users.AnyAsync(user => user.ProfessionalId == wanted && user.Id != userId, cancellationToken))
            {
                return this.FieldConflict("professionalId", "Ese profesional ya tiene una cuenta");
            }
        }

        return null;
    }

    private Task<UserDto> GetDtoAsync(Guid id, CancellationToken cancellationToken) =>
        Project(db.Users.AsNoTracking().Where(user => user.Id == id)).SingleAsync(cancellationToken);

    // Proyección: no lee el perfil (su foto puede pesar cientos de KB) ni el hash de la contraseña.
    private IQueryable<UserDto> Project(IQueryable<User> users) =>
        users.Select(user => new UserDto(
            user.Id,
            user.Name,
            user.Email,
            user.Username,
            user.Role,
            user.ProfessionalId,
            db.Professionals.Where(professional => professional.Id == user.ProfessionalId).Select(professional => professional.Name).FirstOrDefault(),
            user.Active,
            user.Status == AccountStatuses.Active && user.PasswordSetAt == null ? AccountStatuses.Pending : user.Status,
            user.PasswordSetAt,
            user.CreatedAt,
            user.LastLoginAt));

    private ObjectResult UserNotFound() =>
        Problem(statusCode: StatusCodes.Status404NotFound, title: "Usuario no encontrado");
}

using ClinicApp.Api.Common;
using ClinicApp.Api.Data;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.EntityFrameworkCore;
using ClinicApp.Api.Modules.Messaging;
using ClinicApp.Api.Modules.Staff;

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
public sealed class UsersController(
    AppDbContext db, AuthOptions options, IPasswordHasher<User> passwordHasher, IMessagingService messaging) : ControllerBase
{
    private const string DuplicateEmail = "Ya existe una cuenta con ese correo";
    private const string LastAdmin = "Debe quedar al menos un administrador activo";
    private const string CannotManage = "No puedes gestionar una cuenta con más permisos que los tuyos";

    /// <summary>GET /api/users → todas las cuentas, también las inactivas, por nombre. Sin paginar: son decenas.</summary>
    [HttpGet]
    [RequireModule(AccessModules.Accesos)]
    public Task<List<UserDto>> List(CancellationToken cancellationToken) =>
        Project(db.Users.AsNoTracking().OrderBy(user => user.Name)).ToListAsync(cancellationToken);

    /// <summary>
    /// GET /api/users/username-availability?username=…&amp;excludeUserId=… → si el nombre de usuario tiene un formato
    /// válido y está libre. Lo usan "Gestionar acceso" (módulo <c>accesos</c>) y "Mi perfil" (cualquier sesión): para
    /// quien no tiene <c>accesos</c>, la cuenta excluida es siempre la suya.
    /// </summary>
    [HttpGet("username-availability")]
    [AnyAuthenticated]
    public async Task<UsernameAvailabilityDto> UsernameAvailability(
        [FromQuery] string? username, [FromQuery] Guid? excludeUserId, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(username)) return new(false, "Ingresa un nombre de usuario.");
        if (Usernames.Validate(username) is { } error) return new(false, error);

        var exclude = ModuleAuthorization.ModulesOf(User).Contains(AccessModules.Accesos) ? excludeUserId : User.GetUserId();
        var normalized = Usernames.Normalize(username);
        var taken = await db.Users.AnyAsync(user => user.Username == normalized && user.Id != exclude, cancellationToken);
        return taken ? new(false, Usernames.Taken) : new(true, null);
    }

    /// <summary>
    /// POST /api/users → 201 con la cuenta y el enlace para que la persona elija su contraseña
    /// (vale <c>Auth:InvitationHours</c>, 72 horas).
    /// </summary>
    [HttpPost]
    [RequireModule(AccessModules.Accesos)]
    public async Task<ActionResult<UserCreatedDto>> Create(UserCreateRequest request, CancellationToken cancellationToken)
    {
        var email = AuthController.NormalizeEmail(request.Email);
        var username = Usernames.Normalize(request.Username);
        if (await CheckAsync(null, email, username, request.ProfessionalId, cancellationToken) is { } error) return error;

        // Sin roles, el de sistema de su rol base (compatibilidad con quien todavía no manda accessRoleIds).
        var roleIds = request.AccessRoleIds?.Distinct().ToList() ?? [AccessRole.BuiltinIdFor(request.Role)];
        if (await CheckRolesAsync(roleIds, [], request.Role, null, cancellationToken) is { } roleError) return roleError;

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
        db.UserAccessRoles.AddRange(roleIds.Select(roleId => new UserAccessRole { UserId = user.Id, AccessRoleId = roleId }));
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

        // ADM-05 (F7): la persona de la cuenta. Con profesional, es la de él; si no, una nueva con sus nombres.
        await StaffPeople.ReconcileAsync(db, [user.Id], request.ProfessionalId is { } professionalId ? [professionalId] : [], cancellationToken);
        if (request.ProfessionalId is null && !string.IsNullOrWhiteSpace(request.FirstName))
        {
            var person = await db.StaffMembers.FirstAsync(member => member.UserId == user.Id, cancellationToken);
            person.FirstName = request.FirstName.Trim();
            person.LastName = Validation.Clean(request.LastName);
            await db.SaveChangesAsync(cancellationToken);
        }

        var lifetime = TimeSpan.FromHours(options.InvitationHours);
        var link = await db.CreatePasswordLinkAsync(options, user.Id, lifetime, cancellationToken);
        if (request.SendEmail) link = await SendLinkAsync(user.Id, MessageTypes.Invitacion, link, lifetime, cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        return StatusCode(StatusCodes.Status201Created, new UserCreatedDto(await GetDtoAsync(user.Id, cancellationToken), link));
    }

    /// <summary>PUT /api/users/{id}: nombre, correo, usuario, rol, profesional vinculado y estado.</summary>
    [HttpPut("{id:guid}")]
    [RequireModule(AccessModules.Accesos)]
    public async Task<ActionResult<UserDto>> Update(Guid id, UserUpdateRequest request, CancellationToken cancellationToken)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        // Los cambios que pueden dejar a la clínica sin administración se atienden de a uno.
        await db.LockAccessControlAsync(cancellationToken);
        var user = await db.Users.FirstOrDefaultAsync(entry => entry.Id == id, cancellationToken);
        if (user is null) return UserNotFound();
        if (await CheckCanManageAsync(user, cancellationToken) is { } forbidden) return forbidden;

        var status = request.RequestedStatus;
        // Si llegó "status", el error va en ese campo; si no, en "active", como antes.
        var statusField = request.Status is null ? "active" : "status";
        var wasActive = user.Status == AccountStatuses.Active;
        var losesAdmin = user.Role == Roles.Admin && wasActive && (request.Role != Roles.Admin || status != AccountStatuses.Active);
        var isSelf = id == User.GetUserId();
        if (isSelf)
        {
            if (status == AccountStatuses.Inactive) return this.FieldConflict(statusField, "No puedes desactivar tu propia cuenta");
            if (status == AccountStatuses.Blocked) return this.FieldConflict(statusField, "No puedes bloquear tu propia cuenta");
            if (user.Role == Roles.Admin && request.Role != Roles.Admin) return this.FieldConflict("role", "No puedes quitarte el rol de administrador");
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

        // Roles (ADM-03): sin enviarlos se conservan.
        var currentRoleIds = await db.UserAccessRoles.Where(link => link.UserId == id).Select(link => link.AccessRoleId).ToListAsync(cancellationToken);
        var roleIds = request.AccessRoleIds?.Distinct().ToList() ?? currentRoleIds;
        if (await CheckRolesAsync(roleIds, currentRoleIds, request.Role, user.Role, cancellationToken) is { } roleError) return roleError;

        // P7: siempre queda alguien que administre, y nadie se quita a sí mismo "Personal y accesos".
        var after = new AccountState(id, status == AccountStatuses.Active, roleIds);
        var accessField = request.AccessRoleIds is null && status != AccountStatuses.Active ? statusField : "accessRoleIds";
        if (await db.AdministrationRemainsAsync(null, null, cancellationToken) && !await db.AdministrationRemainsAsync(null, after, cancellationToken))
        {
            return this.FieldConflict(accessField, AccessRoleRules.AdministrationLost);
        }
        if (isSelf && !(await db.ModulesAfterAsync(id, null, after, cancellationToken)).Contains(AccessModules.Accesos))
        {
            return this.FieldConflict("accessRoleIds", AccessRoleRules.SelfAccessLost);
        }

        var endSessions = user.Role != request.Role || (wasActive && status != AccountStatuses.Active);
        var previousProfessional = user.ProfessionalId;
        db.UserAccessRoles.RemoveRange(await db.UserAccessRoles.Where(link => link.UserId == id && !roleIds.Contains(link.AccessRoleId)).ToListAsync(cancellationToken));
        db.UserAccessRoles.AddRange(roleIds.Except(currentRoleIds).Select(roleId => new UserAccessRole { UserId = id, AccessRoleId = roleId }));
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

        // ADM-05: si cambió el profesional vinculado, se juntan o se separan las personas.
        if (previousProfessional != user.ProfessionalId)
        {
            await StaffPeople.ReconcileAsync(db, [id], new[] { previousProfessional, user.ProfessionalId }.OfType<Guid>(), cancellationToken);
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
    [RequireModule(AccessModules.Accesos)]
    public async Task<ActionResult<PasswordLinkDto>> CreatePasswordLink(
        Guid id,
        [FromBody(EmptyBodyBehavior = EmptyBodyBehavior.Allow)] PasswordLinkRequest? request,
        CancellationToken cancellationToken)
    {
        var user = await db.Users.AsNoTracking().FirstOrDefaultAsync(entry => entry.Id == id, cancellationToken);
        if (user is null) return UserNotFound();
        // Con el enlace se elige la contraseña de esa cuenta: no se puede pedir para una con más permisos.
        if (await CheckCanManageAsync(user, cancellationToken) is { } forbidden) return forbidden;
        if (user.Status == AccountStatuses.Blocked) return this.FieldConflict("active", "La cuenta está bloqueada: desbloquéala antes de generar un enlace");
        if (user.Status != AccountStatuses.Active) return this.FieldConflict("active", "La cuenta está desactivada: actívala antes de generar un enlace");

        var lifetime = TimeSpan.FromHours(options.InvitationHours);
        var link = await db.CreatePasswordLinkAsync(options, id, lifetime, cancellationToken);
        if (request?.RevokeSessions == true) await db.RevokeAllSessionsAsync(id, cancellationToken);
        // Quien nunca eligió su contraseña recibe la invitación; quien ya la tenía, el correo de recuperación.
        if (request?.SendEmail == true)
        {
            var type = user.PasswordSetAt is null ? MessageTypes.Invitacion : MessageTypes.RecuperacionContrasena;
            link = await SendLinkAsync(id, type, link, lifetime, cancellationToken);
        }
        return link;
    }

    /// <summary>Encola el correo con el enlace (MSG-01, C11) y lo guarda. Devuelve el enlace con <c>EmailQueued</c>.</summary>
    private async Task<PasswordLinkDto> SendLinkAsync(Guid userId, string type, PasswordLinkDto link, TimeSpan lifetime, CancellationToken cancellationToken)
    {
        var queued = await messaging.EnqueueAsync(new StaffEmailRequest(type, userId, link.Url, link.ExpiresAt, lifetime), cancellationToken);
        if (queued is null) return link;
        await db.SaveChangesAsync(cancellationToken);
        return link with { EmailQueued = true };
    }

    /// <summary>
    /// Roles pedidos (P6): existen, al menos uno, los nuevos están activos y solo dan módulos que tiene quien hace el
    /// cambio. Solo una cuenta con rol base admin da el rol base admin o el rol de sistema Administrador. Los roles que
    /// la cuenta ya tenía se pueden conservar aunque estén inactivos. Devuelve el error, o null.
    /// </summary>
    private async Task<ObjectResult?> CheckRolesAsync(
        IReadOnlyCollection<Guid> wanted, IReadOnlyCollection<Guid> current, string baseRole, string? currentBaseRole, CancellationToken cancellationToken)
    {
        if (wanted.Count == 0)
        {
            ModelState.AddModelError("accessRoleIds", "Selecciona al menos un rol");
            return this.ValidationError(ModelState);
        }

        var roles = await db.AccessRoles.AsNoTracking().Where(role => wanted.Contains(role.Id)).ToListAsync(cancellationToken);
        if (roles.Count != wanted.Count)
        {
            ModelState.AddModelError("accessRoleIds", "Uno de los roles no existe");
            return this.ValidationError(ModelState);
        }

        var added = roles.Where(role => !current.Contains(role.Id)).ToList();
        if (added.Any(role => !role.Active)) return this.FieldConflict("accessRoleIds", "Selecciona roles activos");

        var actorId = User.GetUserId();
        var actorIsAdmin = await db.RoleOfAsync(actorId, cancellationToken) == Roles.Admin;
        if (!actorIsAdmin && baseRole == Roles.Admin && currentBaseRole != Roles.Admin)
        {
            return this.FieldConflict("role", "Solo un administrador puede dar el rol base de administrador");
        }
        if (!actorIsAdmin && added.Any(role => role.Builtin == Roles.Admin)) return this.FieldConflict("accessRoleIds", AccessRoleRules.OnlyAdminGrantsAdmin);

        var own = actorId is { } id ? await db.ModulesForUserAsync(id, cancellationToken) : [];
        if (added.Any(role => role.Modules.Any(module => !own.Contains(module)))) return this.FieldConflict("accessRoleIds", AccessRoleRules.NotYourModules);

        return null;
    }

    /// <summary>
    /// ¿Puede quien hace la petición gestionar esta cuenta? Una cuenta con rol base admin gestiona cualquiera. Las
    /// demás solo las que no tienen rol base admin y cuyos módulos tienen también ellas: si no, con un enlace de
    /// contraseña o un cambio de estado podrían tomar una cuenta con más permisos. 403, o null.
    /// </summary>
    private async Task<ObjectResult?> CheckCanManageAsync(User target, CancellationToken cancellationToken)
    {
        if (User.GetUserId() is not { } actorId || actorId == target.Id) return null;
        if (await db.RoleOfAsync(actorId, cancellationToken) == Roles.Admin) return null;
        if (target.Role == Roles.Admin) return Problem(statusCode: StatusCodes.Status403Forbidden, title: CannotManage);

        var own = await db.ModulesForUserAsync(actorId, cancellationToken);
        var theirs = await db.ModulesForUserAsync(target.Id, cancellationToken);
        return theirs.Any(module => !own.Contains(module)) ? Problem(statusCode: StatusCodes.Status403Forbidden, title: CannotManage) : null;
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

    private IQueryable<UserDto> Project(IQueryable<User> users) => UserProjection.Project(db, users);

    private ObjectResult UserNotFound() =>
        Problem(statusCode: StatusCodes.Status404NotFound, title: "Usuario no encontrado");
}

/// <summary>La forma de <see cref="UserDto"/>, compartida con el directorio del personal (ADM-05).</summary>
public static class UserProjection
{
    // Proyección: no lee el perfil (su foto puede pesar cientos de KB) ni el hash de la contraseña.
    public static IQueryable<UserDto> Project(AppDbContext db, IQueryable<User> users) =>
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
            user.LastLoginAt,
            db.UserAccessRoles.Where(link => link.UserId == user.Id).Select(link => link.AccessRoleId).ToArray()));
}

using ClinicApp.Api.Common;
using ClinicApp.Api.Data;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.EntityFrameworkCore;
using ClinicApp.Api.Modules.Messaging;
using ClinicApp.Api.Modules.Staff;

namespace ClinicApp.Api.Modules.Auth;

/// <summary>
/// Gestión de usuarios: /api/users. Las cuentas de la clínica de la sesión son las que tienen ficha en ella (MC-01):
/// el rol base, el profesional, los roles de acceso y el estado de cada una son los de su ficha.
/// <list type="bullet">
/// <item>Las cuentas no se borran: se desactivan (los registros guardan quién los hizo).</item>
/// <item>Una cuenta nueva no tiene contraseña usable: recibe un enlace de un solo uso para elegirla. Hasta usarlo,
/// se muestra como <c>pending</c>.</item>
/// <item>Con un correo que ya tiene cuenta en otra clínica, se crea solo la ficha en esta (MC-01 § 6).</item>
/// <item>De una persona que también trabaja en otra clínica, el admin cambia solo lo de su clínica: no el correo, el
/// usuario, la contraseña ni el bloqueo (MC-01 D2).</item>
/// <item>El admin no puede desactivarse, bloquearse ni quitarse el rol a sí mismo, y siempre queda al menos un
/// admin activo en la clínica.</item>
/// <item>Al desactivar o cambiar el rol se cierran las sesiones de esa cuenta en la clínica; al bloquear, todas.</item>
/// </list>
/// </summary>
[ApiController]
[Route("api/users")]
public sealed class UsersController(
    AppDbContext db, AuthOptions options, IPasswordHasher<User> passwordHasher, IMessagingService messaging) : ControllerBase
{
    private const string DuplicateEmail = "Ya existe una cuenta con ese correo";
    private const string AlreadyInClinic = "Esa persona ya tiene una cuenta en esta clínica";
    private const string LastAdmin = "Debe quedar al menos un administrador activo";
    private const string CannotManage = "No puedes gestionar una cuenta con más permisos que los tuyos";
    public const string SharedAccount = "Esta persona también trabaja en otra clínica: solo ella puede cambiar sus datos de acceso.";

    /// <summary>GET /api/users → las cuentas de la clínica, también las inactivas, por nombre. Sin paginar: son decenas.</summary>
    [HttpGet]
    [RequireModule(AccessModules.Accesos)]
    public Task<List<UserDto>> List(CancellationToken cancellationToken) =>
        Project(db.StaffMembers.AsNoTracking()).ToListAsync(cancellationToken);

    /// <summary>
    /// GET /api/users/username-availability?username=…&amp;excludeUserId=… → si el nombre de usuario tiene un formato
    /// válido y está libre (en todo el sistema). Lo usan "Gestionar acceso" (módulo <c>accesos</c>) y "Mi perfil"
    /// (cualquier sesión): para quien no tiene <c>accesos</c>, la cuenta excluida es siempre la suya.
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
    /// (vale <c>Auth:InvitationHours</c>, 72 horas). Si el correo ya tiene cuenta en otra clínica, solo se crea su ficha
    /// en esta, sin enlace.
    /// </summary>
    [HttpPost]
    [RequireModule(AccessModules.Accesos)]
    public async Task<ActionResult<UserCreatedDto>> Create(UserCreateRequest request, CancellationToken cancellationToken)
    {
        var email = AuthController.NormalizeEmail(request.Email);
        var existing = await db.Users.FirstOrDefaultAsync(user => user.Email == email, cancellationToken);
        if (existing is not null && await StaffPeople.OfUserAsync(db, existing.Id, cancellationToken) is not null)
        {
            return this.FieldConflict("email", AlreadyInClinic);
        }

        var username = existing?.Username ?? Usernames.Normalize(request.Username);
        if (await CheckAsync(existing?.Id, email, username, request.ProfessionalId, cancellationToken) is { } error) return error;

        // Sin roles, el de sistema de su rol base (compatibilidad con quien todavía no manda accessRoleIds).
        var roleIds = request.AccessRoleIds?.Distinct().ToList()
            ?? (await db.BuiltinRoleIdAsync(request.Role, cancellationToken) is { } builtin ? [builtin] : []);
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

        var user = existing;
        if (user is null)
        {
            user = new User
            {
                Id = Guid.CreateVersion7(),
                Email = email,
                Username = username,
                Name = request.Name.Trim(),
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
                // Otra alta simultánea ganó el mismo correo o usuario.
                return conflict;
            }
        }

        // MC-01: la ficha en esta clínica, con su rol, sus roles de acceso y, si se pidió, su profesional. Con un
        // profesional que tiene su ficha sin cuenta, es esa (ADM-05, F7).
        StaffMember member;
        try
        {
            var ofProfessional = request.ProfessionalId is { } wanted
                ? await db.StaffMembers.FirstOrDefaultAsync(entry => entry.ProfessionalId == wanted && entry.UserId == null, cancellationToken)
                : null;
            if (ofProfessional is not null)
            {
                ofProfessional.UserId = user.Id;
                ofProfessional.Role = request.Role;
                ofProfessional.Status = StaffStatuses.Active;
                ofProfessional.UpdatedAt = DateTime.UtcNow;
                await db.SaveChangesAsync(cancellationToken);
                member = ofProfessional;
            }
            else
            {
                member = await StaffPeople.AddForUserAsync(db, user, request.Role, request.FirstName, request.LastName, cancellationToken);
            }
        }
        catch (DbUpdateException exception) when (this.ToConflict(exception) is { } conflict)
        {
            return conflict;
        }
        db.StaffMemberAccessRoles.AddRange(roleIds.Select(roleId => new StaffMemberAccessRole { StaffMemberId = member.Id, AccessRoleId = roleId }));
        await db.SaveChangesAsync(cancellationToken);
        if (request.ProfessionalId is { } professionalId) await StaffPeople.LinkAsync(db, member, professionalId, cancellationToken);

        if (accessRequest is not null)
        {
            AccessRequestsController.MarkLinked(accessRequest, user.Id, User.GetUserId());
            await db.SaveChangesAsync(cancellationToken);
        }

        PasswordLinkDto? link = null;
        if (existing is null)
        {
            var lifetime = TimeSpan.FromHours(options.InvitationHours);
            link = await db.CreatePasswordLinkAsync(options, user.Id, lifetime, cancellationToken);
            if (request.SendEmail) link = await SendLinkAsync(user.Id, MessageTypes.Invitacion, link, lifetime, cancellationToken);
        }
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
        var member = await StaffPeople.OfUserAsync(db, id, cancellationToken);
        var user = member is null ? null : await db.Users.FirstOrDefaultAsync(entry => entry.Id == id, cancellationToken);
        if (member is null || user is null) return UserNotFound();
        if (await CheckCanManageAsync(id, member.Role, cancellationToken) is { } forbidden) return forbidden;
        var shared = await WorksElsewhereAsync(id, cancellationToken);

        var status = request.RequestedStatus;
        // Si llegó "status", el error va en ese campo; si no, en "active", como antes.
        var statusField = request.Status is null ? "active" : "status";
        var wasActive = user.Status == AccountStatuses.Active && member.Status == StaffStatuses.Active;
        var losesAdmin = member.Role == Roles.Admin && wasActive && (request.Role != Roles.Admin || status != AccountStatuses.Active);
        var isSelf = id == User.GetUserId();
        if (isSelf)
        {
            if (status == AccountStatuses.Inactive) return this.FieldConflict(statusField, "No puedes desactivar tu propia cuenta");
            if (status == AccountStatuses.Blocked) return this.FieldConflict(statusField, "No puedes bloquear tu propia cuenta");
            if (member.Role == Roles.Admin && request.Role != Roles.Admin) return this.FieldConflict("role", "No puedes quitarte el rol de administrador");
        }
        // Con las reglas de arriba solo pasa si quien llama ya perdió el rol y su token aún no vence (15 min).
        if (losesAdmin && !await db.StaffMembers.AnyAsync(other => other.UserId != null && other.UserId != id && other.Role == Roles.Admin
                && other.Status == StaffStatuses.Active && db.Users.Any(account => account.Id == other.UserId && account.Active), cancellationToken))
        {
            return this.FieldConflict(status == AccountStatuses.Active ? "role" : statusField, LastAdmin);
        }

        var email = AuthController.NormalizeEmail(request.Email);
        // null: no se envió y se conserva; "": se quita.
        var username = request.Username is null ? user.Username : Usernames.Normalize(request.Username);
        // D2: lo de la persona (correo, usuario, bloqueo) solo se cambia si trabaja únicamente en esta clínica.
        if (shared)
        {
            if (email != user.Email) return this.FieldConflict("email", SharedAccount);
            if (username != user.Username) return this.FieldConflict("username", SharedAccount);
            var personStatus = status == AccountStatuses.Blocked ? AccountStatuses.Blocked : AccountStatuses.Active;
            if (personStatus != user.Status) return this.FieldConflict(statusField, SharedAccount);
        }
        if (await CheckAsync(id, email, username, request.ProfessionalId, cancellationToken) is { } error) return error;

        // Roles (ADM-03): sin enviarlos se conservan.
        var currentRoleIds = await db.StaffMemberAccessRoles.Where(link => link.StaffMemberId == member.Id).Select(link => link.AccessRoleId).ToListAsync(cancellationToken);
        var roleIds = request.AccessRoleIds?.Distinct().ToList() ?? currentRoleIds;
        if (await CheckRolesAsync(roleIds, currentRoleIds, request.Role, member.Role, cancellationToken) is { } roleError) return roleError;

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

        var endSessions = member.Role != request.Role || (wasActive && status != AccountStatuses.Active);
        var blocked = status == AccountStatuses.Blocked && user.Status != AccountStatuses.Blocked;
        db.StaffMemberAccessRoles.RemoveRange(await db.StaffMemberAccessRoles.Where(link => link.StaffMemberId == member.Id && !roleIds.Contains(link.AccessRoleId)).ToListAsync(cancellationToken));
        db.StaffMemberAccessRoles.AddRange(roleIds.Except(currentRoleIds).Select(roleId => new StaffMemberAccessRole { StaffMemberId = member.Id, AccessRoleId = roleId }));
        user.Name = request.Name.Trim();
        user.Email = email;
        user.Username = username;
        // El bloqueo es de la persona (todas sus clínicas); la baja, de su ficha en esta clínica.
        user.Status = status == AccountStatuses.Blocked ? AccountStatuses.Blocked : AccountStatuses.Active;
        member.Status = status == AccountStatuses.Inactive ? StaffStatuses.Inactive : StaffStatuses.Active;
        member.Role = request.Role;
        // MC-03 D2: el administrador siempre ve toda la clínica.
        if (member.Role == Roles.Admin) member.Scope = StaffScopes.Clinica;
        member.UpdatedAt = DateTime.UtcNow;
        try
        {
            await db.SaveChangesAsync(cancellationToken);
            // ADM-05: si cambió el profesional vinculado, se juntan o se separan las fichas.
            await StaffPeople.LinkAsync(db, member, request.ProfessionalId, cancellationToken);
        }
        catch (DbUpdateException exception) when (this.ToConflict(exception) is { } conflict)
        {
            return conflict;
        }

        // Con otro rol o dada de baja, la sesión de esta clínica no se renueva; bloqueada, ninguna.
        if (blocked) await db.RevokeAllSessionsAsync(id, cancellationToken);
        else if (endSessions) await db.RevokeClinicSessionsAsync(id, cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        return await GetDtoAsync(id, cancellationToken);
    }

    /// <summary>
    /// POST /api/users/{id}/password-link → un enlace nuevo para elegir la contraseña (invitación vencida, olvido o
    /// "Restablecer acceso"). El anterior deja de valer. Con <c>{ "revokeSessions": true }</c> además se cierran sus
    /// sesiones. Una cuenta desactivada o bloqueada responde 409; una que también trabaja en otra clínica, también (D2).
    /// </summary>
    [HttpPost("{id:guid}/password-link")]
    [RequireModule(AccessModules.Accesos)]
    public async Task<ActionResult<PasswordLinkDto>> CreatePasswordLink(
        Guid id,
        [FromBody(EmptyBodyBehavior = EmptyBodyBehavior.Allow)] PasswordLinkRequest? request,
        CancellationToken cancellationToken)
    {
        var member = await StaffPeople.OfUserAsync(db, id, cancellationToken);
        var user = member is null ? null : await db.Users.AsNoTracking().FirstOrDefaultAsync(entry => entry.Id == id, cancellationToken);
        if (member is null || user is null) return UserNotFound();
        // Con el enlace se elige la contraseña de esa cuenta: no se puede pedir para una con más permisos.
        if (await CheckCanManageAsync(id, member.Role, cancellationToken) is { } forbidden) return forbidden;
        if (await WorksElsewhereAsync(id, cancellationToken)) return this.FieldConflict("active", SharedAccount);
        if (user.Status == AccountStatuses.Blocked) return this.FieldConflict("active", "La cuenta está bloqueada: desbloquéala antes de generar un enlace");
        if (user.Status != AccountStatuses.Active || member.Status != StaffStatuses.Active)
        {
            return this.FieldConflict("active", "La cuenta está desactivada: actívala antes de generar un enlace");
        }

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

    /// <summary>¿La persona tiene ficha en otra clínica? (D2). Se mira sin el filtro de la clínica, a propósito.</summary>
    private Task<bool> WorksElsewhereAsync(Guid userId, CancellationToken cancellationToken) =>
        db.StaffMembers.IgnoreQueryFilters().AnyAsync(member => member.UserId == userId && member.InstitutionId != db.CurrentInstitutionId, cancellationToken);

    /// <summary>Encola el correo con el enlace (MSG-01, C11) y lo guarda. Devuelve el enlace con <c>EmailQueued</c>.</summary>
    private async Task<PasswordLinkDto> SendLinkAsync(Guid userId, string type, PasswordLinkDto link, TimeSpan lifetime, CancellationToken cancellationToken)
    {
        var queued = await messaging.EnqueueAsync(new StaffEmailRequest(type, userId, link.Url, link.ExpiresAt, lifetime), cancellationToken);
        if (queued is null) return link;
        await db.SaveChangesAsync(cancellationToken);
        return link with { EmailQueued = true };
    }

    /// <summary>
    /// Roles pedidos (P6): existen en la clínica, al menos uno, los nuevos están activos y solo dan módulos que tiene
    /// quien hace el cambio. Solo una cuenta con rol base admin da el rol base admin o el rol de sistema Administrador.
    /// Los roles que la cuenta ya tenía se pueden conservar aunque estén inactivos. Devuelve el error, o null.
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
    private async Task<ObjectResult?> CheckCanManageAsync(Guid targetId, string targetRole, CancellationToken cancellationToken)
    {
        if (User.GetUserId() is not { } actorId || actorId == targetId) return null;
        if (await db.RoleOfAsync(actorId, cancellationToken) == Roles.Admin) return null;
        if (targetRole == Roles.Admin) return Problem(statusCode: StatusCodes.Status403Forbidden, title: CannotManage);

        var own = await db.ModulesForUserAsync(actorId, cancellationToken);
        var theirs = await db.ModulesForUserAsync(targetId, cancellationToken);
        return theirs.Any(module => !own.Contains(module)) ? Problem(statusCode: StatusCodes.Status403Forbidden, title: CannotManage) : null;
    }

    /// <summary>
    /// Correo y nombre de usuario libres en todo el sistema, y profesional de la clínica y sin otra cuenta. Devuelve
    /// el error, o null. El correo de una cuenta de plataforma no se puede usar (P5), y el mensaje no dice por qué.
    /// </summary>
    private async Task<ObjectResult?> CheckAsync(Guid? userId, string email, string? username, Guid? professionalId, CancellationToken cancellationToken)
    {
        if (await Platform.PlatformAccounts.IsPlatformEmailAsync(db, email, cancellationToken))
        {
            ModelState.AddModelError("email", Platform.PlatformAccounts.EmailNotAllowed);
            return this.ValidationError(ModelState);
        }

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
            if (await db.StaffMembers.AnyAsync(member => member.ProfessionalId == wanted && member.UserId != null && member.UserId != userId, cancellationToken))
            {
                return this.FieldConflict("professionalId", "Ese profesional ya tiene una cuenta");
            }
        }

        return null;
    }

    private async Task<UserDto> GetDtoAsync(Guid id, CancellationToken cancellationToken) =>
        await Project(db.StaffMembers.AsNoTracking().Where(member => member.UserId == id)).SingleAsync(cancellationToken);

    private IQueryable<UserDto> Project(IQueryable<StaffMember> members) => UserProjection.Project(db, members);

    private ObjectResult UserNotFound() =>
        Problem(statusCode: StatusCodes.Status404NotFound, title: "Usuario no encontrado");
}

/// <summary>La forma de <see cref="UserDto"/>, compartida con el directorio del personal (ADM-05).</summary>
public static class UserProjection
{
    /// <summary>
    /// Las cuentas de esas fichas (las que tienen cuenta). El estado junta el de la persona y el de su ficha:
    /// bloqueada si la persona lo está; inactiva si su ficha (o la persona) lo está; si no, activa o pendiente.
    /// Proyección: no lee el perfil (su foto puede pesar cientos de KB) ni el hash de la contraseña.
    /// </summary>
    public static IQueryable<UserDto> Project(AppDbContext db, IQueryable<StaffMember> members) =>
        members.Where(member => member.UserId != null)
            .Join(db.Users, member => member.UserId, user => user.Id, (member, user) => new { member, user })
            .OrderBy(row => row.user.Name)
            .Select(row => new UserDto(
                row.user.Id,
                row.user.Name,
                row.user.Email,
                row.user.Username,
                row.member.Role,
                row.member.ProfessionalId,
                db.Professionals.Where(professional => professional.Id == row.member.ProfessionalId).Select(professional => professional.Name).FirstOrDefault(),
                row.user.Active && row.member.Status == StaffStatuses.Active,
                row.user.Status == AccountStatuses.Blocked ? AccountStatuses.Blocked
                    : row.user.Status == AccountStatuses.Inactive || row.member.Status == StaffStatuses.Inactive ? AccountStatuses.Inactive
                    : row.user.PasswordSetAt == null ? AccountStatuses.Pending : AccountStatuses.Active,
                row.user.PasswordSetAt,
                row.user.CreatedAt,
                row.user.LastLoginAt,
                db.StaffMemberAccessRoles.Where(link => link.StaffMemberId == row.member.Id).Select(link => link.AccessRoleId).ToArray()));
}

using ClinicApp.Api.Data;
using Microsoft.EntityFrameworkCore;

namespace ClinicApp.Api.Modules.Auth;

/// <summary>Un rol tal como quedaría después de un cambio, para comprobar las reglas antes de guardarlo.</summary>
public sealed record RoleState(Guid Id, bool Active, IReadOnlyCollection<string> Modules);

/// <summary>Una cuenta tal como quedaría después de un cambio: si sigue activa y con qué roles.</summary>
public sealed record AccountState(Guid UserId, bool Active, IReadOnlyCollection<Guid> RoleIds);

/// <summary>
/// Reglas de roles y módulos que comparten <see cref="AccessRolesController"/> y <see cref="UsersController"/>
/// (ADM-03, P6 y P7).
/// </summary>
public static class AccessRoleRules
{
    public const string AdministrationLost =
        "Debe quedar al menos una cuenta activa con acceso a Personal y accesos y a Administración";
    public const string SelfAccessLost = "No puedes quitarte el acceso a Personal y accesos";
    public const string NotYourModules = "Solo puedes dar acceso a módulos que tú tienes";
    public const string OnlyAdminGrantsAdmin = "Solo un administrador puede dar el rol de Administrador";

    /// <summary>
    /// Los cambios de roles y de cuentas que pueden dejar a la clínica sin administración se atienden de a uno:
    /// así dos cambios simultáneos no pasan las dos comprobaciones a la vez.
    /// </summary>
    public static Task LockAccessControlAsync(this AppDbContext db, CancellationToken cancellationToken) =>
        db.Database.ExecuteSqlAsync($"SELECT pg_advisory_xact_lock(hashtext({"access-control:" + db.CurrentInstitutionId}))", cancellationToken);

    /// <summary>
    /// Unión de los módulos de los roles activos de la cuenta <b>en la clínica de la sesión</b> (los de su ficha), en el
    /// orden del catálogo.
    /// </summary>
    public static async Task<string[]> ModulesForUserAsync(this AppDbContext db, Guid userId, CancellationToken cancellationToken)
    {
        var modules = await db.StaffMembers
            .Where(member => member.UserId == userId)
            .Join(db.StaffMemberAccessRoles, member => member.Id, link => link.StaffMemberId, (_, link) => link.AccessRoleId)
            .Join(db.AccessRoles.Where(role => role.Active), roleId => roleId, role => role.Id, (_, role) => role.Modules)
            .ToListAsync(cancellationToken);
        return AccessModules.Sorted(modules.SelectMany(list => list));
    }

    /// <summary>El rol de sistema de la clínica de la sesión que corresponde a un rol base, o null.</summary>
    public static Task<Guid?> BuiltinRoleIdAsync(this AppDbContext db, string baseRole, CancellationToken cancellationToken) =>
        db.AccessRoles.Where(role => role.Builtin == (baseRole == Roles.Admin || baseRole == Roles.Medico ? baseRole : Roles.Recepcion))
            .Select(role => (Guid?)role.Id).FirstOrDefaultAsync(cancellationToken);

    /// <summary>
    /// El rol base de la cuenta en la clínica de la sesión, leído de su ficha (no del token, que puede tener hasta 15
    /// minutos).
    /// </summary>
    public static Task<string?> RoleOfAsync(this AppDbContext db, Guid? userId, CancellationToken cancellationToken) =>
        db.StaffMembers.Where(member => member.UserId == userId).Select(member => member.Role).FirstOrDefaultAsync(cancellationToken);

    /// <summary>
    /// Los módulos que tendría la cuenta con el cambio de rol o de cuenta indicado (o como está, si no se indica).
    /// </summary>
    public static async Task<IReadOnlySet<string>> ModulesAfterAsync(
        this AppDbContext db, Guid userId, RoleState? changedRole, AccountState? changedUser, CancellationToken cancellationToken)
    {
        var (roles, links, _) = await LoadAsync(db, changedRole, changedUser, cancellationToken);
        return ModulesOf(links.GetValueOrDefault(userId) ?? [], roles);
    }

    /// <summary>¿Queda al menos una cuenta activa con <c>accesos</c> y <c>administracion</c> después del cambio? (P7)</summary>
    public static async Task<bool> AdministrationRemainsAsync(
        this AppDbContext db, RoleState? changedRole, AccountState? changedUser, CancellationToken cancellationToken)
    {
        var (roles, links, active) = await LoadAsync(db, changedRole, changedUser, cancellationToken);
        return active.Any(userId =>
        {
            var modules = ModulesOf(links.GetValueOrDefault(userId) ?? [], roles);
            return AccessModules.Administration.All(modules.Contains);
        });
    }

    private static HashSet<string> ModulesOf(IEnumerable<Guid> roleIds, IReadOnlyDictionary<Guid, RoleState> roles) =>
        roleIds.Select(roles.GetValueOrDefault).Where(role => role is { Active: true }).SelectMany(role => role!.Modules).ToHashSet();

    // Son pocas filas (decenas de cuentas y de roles): se arma todo en memoria.
    private static async Task<(Dictionary<Guid, RoleState> Roles, Dictionary<Guid, List<Guid>> Links, HashSet<Guid> Active)> LoadAsync(
        AppDbContext db, RoleState? changedRole, AccountState? changedUser, CancellationToken cancellationToken)
    {
        var roles = (await db.AccessRoles.AsNoTracking().Select(role => new { role.Id, role.Active, role.Modules }).ToListAsync(cancellationToken))
            .ToDictionary(role => role.Id, role => new RoleState(role.Id, role.Active, role.Modules));
        if (changedRole is not null) roles[changedRole.Id] = changedRole;

        // Las fichas con cuenta de la clínica de la sesión: activa si la cuenta y la ficha lo están.
        var members = await db.StaffMembers.AsNoTracking().Where(member => member.UserId != null)
            .Select(member => new { member.Id, UserId = member.UserId!.Value, Active = member.Status == Staff.StaffStatuses.Active && db.Users.Any(user => user.Id == member.UserId && user.Active) })
            .ToListAsync(cancellationToken);
        var userOf = members.ToDictionary(member => member.Id, member => member.UserId);
        var links = (await db.StaffMemberAccessRoles.AsNoTracking().ToListAsync(cancellationToken))
            .Where(link => userOf.ContainsKey(link.StaffMemberId))
            .GroupBy(link => userOf[link.StaffMemberId])
            .ToDictionary(group => group.Key, group => group.Select(link => link.AccessRoleId).ToList());
        var active = members.Where(member => member.Active).Select(member => member.UserId).ToHashSet();

        if (changedUser is not null)
        {
            links[changedUser.UserId] = [.. changedUser.RoleIds];
            if (changedUser.Active) active.Add(changedUser.UserId);
            else active.Remove(changedUser.UserId);
        }

        return (roles, links, active);
    }
}

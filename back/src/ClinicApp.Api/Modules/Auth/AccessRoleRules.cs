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
        db.Database.ExecuteSqlAsync($"SELECT pg_advisory_xact_lock(hashtext({"access-control"}))", cancellationToken);

    /// <summary>Unión de los módulos de los roles activos de la cuenta, en el orden del catálogo.</summary>
    public static async Task<string[]> ModulesForUserAsync(this AppDbContext db, Guid userId, CancellationToken cancellationToken)
    {
        var modules = await db.UserAccessRoles
            .Where(link => link.UserId == userId)
            .Join(db.AccessRoles.Where(role => role.Active), link => link.AccessRoleId, role => role.Id, (_, role) => role.Modules)
            .ToListAsync(cancellationToken);
        return AccessModules.Sorted(modules.SelectMany(list => list));
    }

    /// <summary>El rol base de la cuenta que hace la petición, leído de la base (no del token, que puede tener hasta 15 minutos).</summary>
    public static Task<string?> RoleOfAsync(this AppDbContext db, Guid? userId, CancellationToken cancellationToken) =>
        db.Users.Where(user => user.Id == userId).Select(user => user.Role).FirstOrDefaultAsync(cancellationToken);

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

        var links = (await db.UserAccessRoles.AsNoTracking().ToListAsync(cancellationToken))
            .GroupBy(link => link.UserId)
            .ToDictionary(group => group.Key, group => group.Select(link => link.AccessRoleId).ToList());
        var active = (await db.Users.AsNoTracking().Where(user => user.Active).Select(user => user.Id).ToListAsync(cancellationToken)).ToHashSet();

        if (changedUser is not null)
        {
            links[changedUser.UserId] = [.. changedUser.RoleIds];
            if (changedUser.Active) active.Add(changedUser.UserId);
            else active.Remove(changedUser.UserId);
        }

        return (roles, links, active);
    }
}

using ClinicApp.Api.Common;
using ClinicApp.Api.Data;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace ClinicApp.Api.Modules.Auth;

/// <summary>
/// Roles de acceso: /api/access-roles (ADM-03). Módulo <c>accesos</c>.
/// <list type="bullet">
/// <item>Solo se pueden dar módulos que tiene quien hace el cambio (P6).</item>
/// <item>El rol de sistema Administrador no se renombra, no se desactiva y conserva <c>accesos</c> y
/// <c>administracion</c>. Siempre queda al menos una cuenta activa con esos dos módulos, y nadie se quita a sí mismo
/// <c>accesos</c> (P7).</item>
/// <item>Los roles no se borran: se desactivan.</item>
/// </list>
/// </summary>
[ApiController]
[Route("api/access-roles")]
[RequireModule(AccessModules.Accesos)]
public sealed class AccessRolesController(AppDbContext db) : ControllerBase
{
    private const string DuplicateName = "Ya existe un rol con ese nombre";

    /// <summary>GET /api/access-roles/modules → el catálogo fijo de módulos, en orden.</summary>
    [HttpGet("modules")]
    public IReadOnlyList<AccessModuleDto> ModuleCatalog() => AccessModules.Catalog;

    /// <summary>GET /api/access-roles → primero los de sistema (Administrador, Recepción, Médico) y luego por nombre.</summary>
    [HttpGet]
    public async Task<List<AccessRoleDto>> List(CancellationToken cancellationToken)
    {
        var roles = await Project(db.AccessRoles.AsNoTracking()).ToListAsync(cancellationToken);
        return [.. roles.OrderBy(role => role.Builtin switch { Roles.Admin => 0, Roles.Recepcion => 1, Roles.Medico => 2, Roles.Inventario => 3, _ => 4 })
            .ThenBy(role => role.Name, StringComparer.Create(System.Globalization.CultureInfo.GetCultureInfo("es"), ignoreCase: true))];
    }

    /// <summary>POST /api/access-roles → 201 con el rol nuevo.</summary>
    [HttpPost]
    public async Task<ActionResult<AccessRoleDto>> Create(AccessRoleRequest request, CancellationToken cancellationToken)
    {
        var modules = AccessModules.Sorted(request.Modules!);
        if (await MissingModulesAsync(modules, cancellationToken) is { } error) return error;

        var now = DateTime.UtcNow;
        var role = new AccessRole
        {
            Id = Guid.CreateVersion7(),
            Name = Clean(request.Name),
            NormalizedName = CatalogNames.Normalize(request.Name),
            Description = Validation.Clean(request.Description),
            Active = request.Active,
            Modules = [.. modules],
            CreatedAt = now,
            UpdatedAt = now,
        };
        db.AccessRoles.Add(role);
        if (await SaveAsync(cancellationToken) is { } conflict) return conflict;

        return StatusCode(StatusCodes.Status201Created, await GetDtoAsync(role.Id, cancellationToken));
    }

    /// <summary>PUT /api/access-roles/{id}: nombre, descripción, activo y módulos.</summary>
    [HttpPut("{id:guid}")]
    public async Task<ActionResult<AccessRoleDto>> Update(Guid id, AccessRoleRequest request, CancellationToken cancellationToken)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        await db.LockAccessControlAsync(cancellationToken);

        var role = await db.AccessRoles.FirstOrDefaultAsync(entry => entry.Id == id, cancellationToken);
        if (role is null) return Problem(statusCode: StatusCodes.Status404NotFound, title: "Rol no encontrado");

        var modules = AccessModules.Sorted(request.Modules!);
        var name = Clean(request.Name);

        if (role.Builtin == Roles.Admin)
        {
            if (name != role.Name) return this.FieldConflict("name", "El rol Administrador no se puede renombrar");
            if (!request.Active) return this.FieldConflict("active", "El rol Administrador no se puede desactivar");
            if (!AccessModules.Administration.All(modules.Contains))
            {
                return this.FieldConflict("modules", "El rol Administrador debe conservar Personal y accesos y Administración");
            }
        }

        // Quitar módulos que no tienes está permitido; agregarlos, no.
        if (await MissingModulesAsync(modules.Except(role.Modules), cancellationToken) is { } error) return error;

        var after = new RoleState(role.Id, request.Active, modules);
        var field = role.Active && !request.Active ? "active" : "modules";
        if (!await db.AdministrationRemainsAsync(after, null, cancellationToken)) return this.FieldConflict(field, AccessRoleRules.AdministrationLost);
        if (User.GetUserId() is { } actorId
            && (await db.ModulesForUserAsync(actorId, cancellationToken)).Contains(AccessModules.Accesos)
            && !(await db.ModulesAfterAsync(actorId, after, null, cancellationToken)).Contains(AccessModules.Accesos))
        {
            return this.FieldConflict(field, AccessRoleRules.SelfAccessLost);
        }

        role.Name = name;
        role.NormalizedName = CatalogNames.Normalize(request.Name);
        role.Description = Validation.Clean(request.Description);
        role.Active = request.Active;
        role.Modules = [.. modules];
        role.UpdatedAt = DateTime.UtcNow;
        if (await SaveAsync(cancellationToken) is { } conflict) return conflict;
        await transaction.CommitAsync(cancellationToken);

        return await GetDtoAsync(id, cancellationToken);
    }

    /// <summary>409 en <c>modules</c> si alguno no lo tiene quien hace el cambio (P6), o null.</summary>
    private async Task<ObjectResult?> MissingModulesAsync(IEnumerable<string> modules, CancellationToken cancellationToken)
    {
        var own = User.GetUserId() is { } actorId ? await db.ModulesForUserAsync(actorId, cancellationToken) : [];
        return modules.Any(module => !own.Contains(module)) ? this.FieldConflict("modules", AccessRoleRules.NotYourModules) : null;
    }

    /// <summary>Guarda; un nombre repetido (también por dos altas simultáneas) responde 409 en <c>name</c>.</summary>
    private async Task<ObjectResult?> SaveAsync(CancellationToken cancellationToken)
    {
        try
        {
            await db.SaveChangesAsync(cancellationToken);
            return null;
        }
        catch (DbUpdateException exception) when (exception.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            return this.FieldConflict("name", DuplicateName);
        }
    }

    private static string Clean(string name) => string.Join(' ', name.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));

    private Task<AccessRoleDto> GetDtoAsync(Guid id, CancellationToken cancellationToken) =>
        Project(db.AccessRoles.AsNoTracking().Where(role => role.Id == id)).SingleAsync(cancellationToken);

    private IQueryable<AccessRoleDto> Project(IQueryable<AccessRole> roles) =>
        roles.Select(role => new AccessRoleDto(
            role.Id,
            role.Name,
            role.Description,
            role.Active,
            role.Builtin,
            role.Modules.ToArray(),
            db.StaffMemberAccessRoles.Count(link => link.AccessRoleId == role.Id)));
}

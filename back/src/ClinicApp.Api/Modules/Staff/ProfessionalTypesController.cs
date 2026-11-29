using ClinicApp.Api.Common;
using ClinicApp.Api.Data;
using ClinicApp.Api.Modules.Auth;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace ClinicApp.Api.Modules.Staff;

/// <summary>
/// Tipos de profesionales: /api/professional-types (ADM-04). Leer: cualquier sesión (perfil profesional y filtros del
/// directorio). Crear y editar: módulo <c>administracion</c>. No se borran: se desactivan.
/// </summary>
[ApiController]
[Route("api/professional-types")]
public sealed class ProfessionalTypesController(AppDbContext db) : ControllerBase
{
    private const string DuplicateName = "Ya existe un tipo profesional con ese nombre";

    /// <summary>GET /api/professional-types → todos, también los inactivos, por nombre.</summary>
    [HttpGet]
    [AnyAuthenticated]
    public async Task<List<ProfessionalTypeDto>> List(CancellationToken cancellationToken) =>
        [.. (await Project(db.ProfessionalTypes.AsNoTracking()).ToListAsync(cancellationToken)).OrderBy(type => type.Name, CatalogOrder.Spanish)];

    /// <summary>POST /api/professional-types → 201.</summary>
    [HttpPost]
    [RequireModule(AccessModules.Administracion)]
    public async Task<ActionResult<ProfessionalTypeDto>> Create(ProfessionalTypeRequest request, CancellationToken cancellationToken)
    {
        var now = DateTime.UtcNow;
        var type = new ProfessionalType { Id = Guid.CreateVersion7(), CreatedAt = now };
        Apply(type, request, now);
        db.ProfessionalTypes.Add(type);
        if (await SaveAsync(cancellationToken) is { } conflict) return conflict;

        return StatusCode(StatusCodes.Status201Created, await GetDtoAsync(type.Id, cancellationToken));
    }

    /// <summary>PUT /api/professional-types/{id}: nombre, descripción y activo.</summary>
    [HttpPut("{id:guid}")]
    [RequireModule(AccessModules.Administracion)]
    public async Task<ActionResult<ProfessionalTypeDto>> Update(Guid id, ProfessionalTypeRequest request, CancellationToken cancellationToken)
    {
        var type = await db.ProfessionalTypes.FirstOrDefaultAsync(entry => entry.Id == id, cancellationToken);
        if (type is null) return Problem(statusCode: StatusCodes.Status404NotFound, title: "Tipo profesional no encontrado");

        Apply(type, request, DateTime.UtcNow);
        if (await SaveAsync(cancellationToken) is { } conflict) return conflict;

        return await GetDtoAsync(id, cancellationToken);
    }

    private static void Apply(ProfessionalType type, ProfessionalTypeRequest request, DateTime now)
    {
        type.Name = CatalogOrder.Clean(request.Name);
        type.NormalizedName = CatalogNames.Normalize(request.Name);
        type.Description = Validation.Clean(request.Description);
        type.Active = request.Active;
        type.UpdatedAt = now;
    }

    /// <summary>Un nombre repetido (también por dos altas simultáneas) responde 409 en <c>name</c>.</summary>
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

    private Task<ProfessionalTypeDto> GetDtoAsync(Guid id, CancellationToken cancellationToken) =>
        Project(db.ProfessionalTypes.AsNoTracking().Where(type => type.Id == id)).SingleAsync(cancellationToken);

    private IQueryable<ProfessionalTypeDto> Project(IQueryable<ProfessionalType> types) =>
        types.Select(type => new ProfessionalTypeDto(
            type.Id, type.Name, type.Description, type.Active,
            db.Professionals.Count(professional => professional.ProfessionalTypeId == type.Id)));
}

/// <summary>Orden y limpieza de los nombres de catálogo.</summary>
public static class CatalogOrder
{
    public static readonly StringComparer Spanish = StringComparer.Create(System.Globalization.CultureInfo.GetCultureInfo("es"), ignoreCase: true);

    /// <summary>Sin espacios al inicio ni al final, y espacios internos simples.</summary>
    public static string Clean(string name) => string.Join(' ', name.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
}

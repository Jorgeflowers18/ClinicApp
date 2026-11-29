using ClinicApp.Api.Common;
using ClinicApp.Api.Data;
using ClinicApp.Api.Modules.Auth;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace ClinicApp.Api.Modules.Staff;

/// <summary>
/// Especialidades: /api/specialties (ADM-04). Leer: cualquier sesión. Crear y editar: módulo <c>administracion</c>.
/// <list type="bullet">
/// <item>No se borran: se desactivan. Los profesionales que la tienen la conservan (E5).</item>
/// <item>Los tipos compatibles (E4) limitan las asignaciones nuevas; cambiarlos no quita nada a nadie.</item>
/// <item>Al renombrarla, el texto de especialidades de sus profesionales se vuelve a calcular (E1).</item>
/// </list>
/// </summary>
[ApiController]
[Route("api/specialties")]
public sealed class SpecialtiesController(AppDbContext db) : ControllerBase
{
    private const string DuplicateName = "Ya existe esta especialidad";

    /// <summary>GET /api/specialties → todas, también las inactivas, por nombre.</summary>
    [HttpGet]
    [AnyAuthenticated]
    public async Task<List<SpecialtyDto>> List(CancellationToken cancellationToken) =>
        [.. (await Project(db.Specialties.AsNoTracking()).ToListAsync(cancellationToken)).OrderBy(specialty => specialty.Name, CatalogOrder.Spanish)];

    /// <summary>POST /api/specialties → 201.</summary>
    [HttpPost]
    [RequireModule(AccessModules.Administracion)]
    public async Task<ActionResult<SpecialtyDto>> Create(SpecialtyRequest request, CancellationToken cancellationToken)
    {
        var typeIds = request.ProfessionalTypeIds?.Distinct().ToList() ?? [];
        if (await CheckTypesAsync(typeIds, [], cancellationToken) is { } error) return error;

        var now = DateTime.UtcNow;
        var specialty = new Specialty { Id = Guid.CreateVersion7(), CreatedAt = now };
        Apply(specialty, request, now);
        db.Specialties.Add(specialty);
        db.SpecialtyProfessionalTypes.AddRange(typeIds.Select(typeId => new SpecialtyProfessionalType { SpecialtyId = specialty.Id, ProfessionalTypeId = typeId }));
        if (await SaveAsync(cancellationToken) is { } conflict) return conflict;

        return StatusCode(StatusCodes.Status201Created, await GetDtoAsync(specialty.Id, cancellationToken));
    }

    /// <summary>PUT /api/specialties/{id}: nombre, descripción, activo y tipos compatibles.</summary>
    [HttpPut("{id:guid}")]
    [RequireModule(AccessModules.Administracion)]
    public async Task<ActionResult<SpecialtyDto>> Update(Guid id, SpecialtyRequest request, CancellationToken cancellationToken)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        var specialty = await db.Specialties.FirstOrDefaultAsync(entry => entry.Id == id, cancellationToken);
        if (specialty is null) return Problem(statusCode: StatusCodes.Status404NotFound, title: "Especialidad no encontrada");

        var current = await db.SpecialtyProfessionalTypes.Where(link => link.SpecialtyId == id).ToListAsync(cancellationToken);
        var typeIds = request.ProfessionalTypeIds?.Distinct().ToList() ?? [];
        if (await CheckTypesAsync(typeIds, current.Select(link => link.ProfessionalTypeId).ToList(), cancellationToken) is { } error) return error;

        var renamed = CatalogOrder.Clean(request.Name) != specialty.Name;
        Apply(specialty, request, DateTime.UtcNow);
        db.SpecialtyProfessionalTypes.RemoveRange(current.Where(link => !typeIds.Contains(link.ProfessionalTypeId)));
        db.SpecialtyProfessionalTypes.AddRange(typeIds.Where(typeId => current.All(link => link.ProfessionalTypeId != typeId))
            .Select(typeId => new SpecialtyProfessionalType { SpecialtyId = id, ProfessionalTypeId = typeId }));
        if (renamed) await ProfessionalSpecialtyRules.RefreshTextsAsync(db, id, cancellationToken);
        if (await SaveAsync(cancellationToken) is { } conflict) return conflict;
        await transaction.CommitAsync(cancellationToken);

        return await GetDtoAsync(id, cancellationToken);
    }

    /// <summary>Los tipos existen (400) y los nuevos están activos (409). Los que ya tenía se conservan aunque se desactiven.</summary>
    private async Task<ObjectResult?> CheckTypesAsync(List<Guid> typeIds, List<Guid> current, CancellationToken cancellationToken)
    {
        var types = await db.ProfessionalTypes.AsNoTracking().Where(type => typeIds.Contains(type.Id)).ToListAsync(cancellationToken);
        if (types.Count != typeIds.Count)
        {
            ModelState.AddModelError("professionalTypeIds", "Uno de los tipos profesionales no existe");
            return this.ValidationError(ModelState);
        }
        return types.Any(type => !type.Active && !current.Contains(type.Id))
            ? this.FieldConflict("professionalTypeIds", "Selecciona tipos profesionales activos")
            : null;
    }

    private static void Apply(Specialty specialty, SpecialtyRequest request, DateTime now)
    {
        specialty.Name = CatalogOrder.Clean(request.Name);
        specialty.NormalizedName = CatalogNames.Normalize(request.Name);
        specialty.Description = Validation.Clean(request.Description);
        specialty.Active = request.Active;
        specialty.UpdatedAt = now;
    }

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

    private Task<SpecialtyDto> GetDtoAsync(Guid id, CancellationToken cancellationToken) =>
        Project(db.Specialties.AsNoTracking().Where(specialty => specialty.Id == id)).SingleAsync(cancellationToken);

    private IQueryable<SpecialtyDto> Project(IQueryable<Specialty> specialties) =>
        specialties.Select(specialty => new SpecialtyDto(
            specialty.Id, specialty.Name, specialty.Description, specialty.Active,
            db.SpecialtyProfessionalTypes.Where(link => link.SpecialtyId == specialty.Id).Select(link => link.ProfessionalTypeId).ToArray(),
            db.ProfessionalSpecialties.Count(link => link.SpecialtyId == specialty.Id)));
}

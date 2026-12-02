using ClinicApp.Api.Common;
using ClinicApp.Api.Data;
using ClinicApp.Api.Modules.Auth;
using ClinicApp.Api.Modules.Institution;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace ClinicApp.Api.Modules.Appointments;

/// <summary>
/// Catálogo de consultorios: /api/rooms
/// Leer: los tres roles. Crear y editar: solo admin.
/// </summary>
[ApiController]
[Route("api/rooms")]
public class RoomsController(AppDbContext db, ClinicClock clock) : ControllerBase
{
    private const string DuplicateName = "Ya existe un consultorio activo con ese nombre";

    /// <summary>GET /api/rooms → todos, también los inactivos, por nombre.</summary>
    [HttpGet]
    [AnyAuthenticated]
    public async Task<ActionResult<List<RoomDto>>> List([FromQuery] Guid? branchId, CancellationToken cancellationToken)
    {
        var (branch, branchError) = await db.FilterAsync(this, branchId, cancellationToken);
        if (branchError is not null) return branchError;
        var rooms = await db.Rooms.AsNoTracking().Where(room => branch == null || room.BranchId == branch)
            .OrderBy(room => room.Name).ToListAsync(cancellationToken);
        return rooms.Select(RoomDto.FromEntity).ToList();
    }

    /// <summary>POST /api/rooms → 201. Solo admin.</summary>
    [HttpPost]
    [RequireModule(AccessModules.Administracion)]
    public async Task<ActionResult<RoomDto>> Create(RoomRequest request, CancellationToken cancellationToken)
    {
        var branch = await db.ResolveAsync(this, request.BranchId, cancellationToken);
        if (branch.Error is not null) return branch.Error;
        var name = request.Name.Trim();
        if (request.Active && await NameInUseAsync(name, branch.BranchId, exceptId: null, cancellationToken))
        {
            return this.FieldConflict("name", DuplicateName);
        }

        var room = new Room { Id = Guid.CreateVersion7(), BranchId = branch.BranchId, Name = name, Active = request.Active, CreatedAt = clock.UtcNow };
        db.Rooms.Add(room);
        await db.SaveChangesAsync(cancellationToken);

        return StatusCode(StatusCodes.Status201Created, RoomDto.FromEntity(room));
    }

    /// <summary>PUT /api/rooms/{id}. Solo admin. Se desactiva en lugar de borrarse.</summary>
    [HttpPut("{id:guid}")]
    [RequireModule(AccessModules.Administracion)]
    public async Task<ActionResult<RoomDto>> Update(Guid id, RoomRequest request, CancellationToken cancellationToken)
    {
        var room = await db.Rooms.FirstOrDefaultAsync(entry => entry.Id == id, cancellationToken);
        if (room is null) return Problem(statusCode: StatusCodes.Status404NotFound, title: "Consultorio no encontrado");

        var branchId = room.BranchId;
        if (!string.IsNullOrWhiteSpace(request.BranchId) && request.BranchId != room.BranchId.ToString())
        {
            var branch = await db.ResolveAsync(this, request.BranchId, cancellationToken);
            if (branch.Error is not null) return branch.Error;
            branchId = branch.BranchId;
        }
        var name = request.Name.Trim();
        if (request.Active && await NameInUseAsync(name, branchId, exceptId: id, cancellationToken))
        {
            return this.FieldConflict("name", DuplicateName);
        }

        room.BranchId = branchId;
        room.Name = name;
        room.Active = request.Active;
        await db.SaveChangesAsync(cancellationToken);

        return RoomDto.FromEntity(room);
    }

    /// <summary>¿Hay otro consultorio activo con ese nombre? (sin distinguir mayúsculas)</summary>
    /// <summary>El nombre no se repite entre los consultorios activos de la sede (MC-02).</summary>
    private Task<bool> NameInUseAsync(string name, Guid branchId, Guid? exceptId, CancellationToken cancellationToken)
    {
        var lowered = name.ToLower();
        return db.Rooms.AnyAsync(room => room.Active && room.BranchId == branchId && room.Id != exceptId && room.Name.ToLower() == lowered, cancellationToken);
    }
}

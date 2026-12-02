using ClinicApp.Api.Common;
using ClinicApp.Api.Data;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace ClinicApp.Api.Modules.Auth;

/// <summary>
/// Revisión de las solicitudes de acceso: /api/access-requests. Solo admin. Las solicitudes se crean con el
/// endpoint público <c>POST /api/auth/access-requests</c>.
/// <list type="bullet">
/// <item>Cambios de estado permitidos: <see cref="AccessRequestStatus.CanChange"/>. Lo demás responde 409.</item>
/// <item>A <c>created</c> solo se llega creando la cuenta (<c>POST /api/users</c> con <c>accessRequestId</c>) o
/// vinculando una que ya existe (<c>POST …/link</c>), y la solicitud tiene que estar aprobada.</item>
/// </list>
/// </summary>
[ApiController]
[Route("api/access-requests")]
[RequireModule(AccessModules.Accesos)]
public sealed class AccessRequestsController(AppDbContext db) : ControllerBase
{
    /// <summary>
    /// GET /api/access-requests?status=&amp;search= → de la última actualizada a la más antigua, sin paginar.
    /// <c>search</c> busca en el nombre, el correo y el usuario propuesto, sin distinguir tildes ni mayúsculas.
    /// </summary>
    [HttpGet]
    public async Task<ActionResult<List<AccessRequestDto>>> List([FromQuery] string? status, [FromQuery] string? search, CancellationToken cancellationToken)
    {
        var requests = db.AccessRequests.AsNoTracking();

        if (!string.IsNullOrWhiteSpace(status))
        {
            if (!AccessRequestStatus.All.Contains(status))
            {
                ModelState.AddModelError("status", "Estado desconocido");
                return this.ValidationError(ModelState);
            }
            requests = requests.Where(request => request.Status == status);
        }

        if (!string.IsNullOrWhiteSpace(search))
        {
            var pattern = TextSearch.ContainsPattern(search);
            requests = requests.Where(request =>
                EF.Functions.ILike(TextSearch.Unaccent(request.FullName), TextSearch.Unaccent(pattern))
                || EF.Functions.ILike(request.Email, pattern)
                || (request.RequestedUsername != null && EF.Functions.ILike(request.RequestedUsername, pattern)));
        }

        return await Project(db, requests.OrderByDescending(request => request.UpdatedAt)).ToListAsync(cancellationToken);
    }

    /// <summary>
    /// PATCH /api/access-requests/{id}/status → revisada, aprobada o rechazada. Al aprobar se puede anotar la persona
    /// elegida (cuenta o profesional sin cuenta).
    /// </summary>
    [HttpPatch("{id:guid}/status")]
    public async Task<ActionResult<AccessRequestDto>> ChangeStatus(Guid id, AccessRequestStatusRequest body, CancellationToken cancellationToken)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        var request = await LockAsync(db, id, cancellationToken);
        if (request is null) return NotFoundRequest();

        if (!AccessRequestStatus.CanChange(request.Status, body.Status))
        {
            return this.FieldConflict("status", request.Status == AccessRequestStatus.Created
                ? "La solicitud ya está vinculada a una cuenta"
                : request.Status == AccessRequestStatus.Rejected
                    ? "Vuelve a revisar la solicitud rechazada antes de aprobarla"
                    : "Ese cambio de estado no está permitido");
        }

        if (body.SuggestedUserId is { } userId && !await db.Users.AnyAsync(user => user.Id == userId, cancellationToken))
        {
            ModelState.AddModelError("suggestedUserId", "La cuenta no existe");
            return this.ValidationError(ModelState);
        }
        if (body.SuggestedProfessionalId is { } professionalId && !await db.Professionals.AnyAsync(professional => professional.Id == professionalId, cancellationToken))
        {
            ModelState.AddModelError("suggestedProfessionalId", "El profesional no existe");
            return this.ValidationError(ModelState);
        }

        var now = DateTime.UtcNow;
        request.Status = body.Status;
        // Solo al aprobar se anota (o se cambia) la persona; los demás estados la conservan.
        if (body.Status == AccessRequestStatus.Approved)
        {
            request.SuggestedUserId = body.SuggestedUserId;
            request.SuggestedProfessionalId = body.SuggestedProfessionalId;
        }
        request.ReviewedAt = now;
        request.ReviewedByUserId = User.GetUserId();
        request.UpdatedAt = now;
        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        return await GetDtoAsync(db, id, cancellationToken);
    }

    /// <summary>
    /// POST /api/access-requests/{id}/link → vincula la solicitud aprobada con una cuenta que ya existe y la deja en
    /// <c>created</c>. Repetirlo con la misma cuenta no cambia nada.
    /// </summary>
    [HttpPost("{id:guid}/link")]
    public async Task<ActionResult<AccessRequestDto>> Link(Guid id, AccessRequestLinkRequest body, CancellationToken cancellationToken)
    {
        var userId = body.UserId!.Value;
        if (!await db.Users.AnyAsync(user => user.Id == userId, cancellationToken))
        {
            return Problem(statusCode: StatusCodes.Status404NotFound, title: "Usuario no encontrado");
        }

        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        var request = await LockAsync(db, id, cancellationToken);
        if (request is null) return NotFoundRequest();

        if (LinkError(request, userId) is { } error) return this.FieldConflict("status", error);
        MarkLinked(request, userId, User.GetUserId());
        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        return await GetDtoAsync(db, id, cancellationToken);
    }

    // ───────────── Compartido con UsersController (crear la cuenta desde la solicitud) ─────────────

    /// <summary>
    /// Lee la solicitud bloqueando su fila hasta el final de la transacción: dos vinculaciones simultáneas se
    /// atienden una detrás de otra, y la segunda ve el estado que dejó la primera.
    /// </summary>
    public static Task<AccessRequest?> LockAsync(AppDbContext db, Guid id, CancellationToken cancellationToken) =>
        db.AccessRequests.FromSql($"SELECT * FROM access_requests WHERE id = {id} AND institution_id = {db.CurrentInstitutionId} FOR UPDATE")
            .IgnoreQueryFilters().FirstOrDefaultAsync(cancellationToken);

    /// <summary>Por qué no se puede vincular la solicitud con esa cuenta, o null si se puede.</summary>
    public static string? LinkError(AccessRequest request, Guid? userId) => request.Status switch
    {
        AccessRequestStatus.Created when userId is not null && request.LinkedUserId == userId => null,
        AccessRequestStatus.Created => "La solicitud ya está vinculada a otra cuenta",
        AccessRequestStatus.Approved => null,
        _ => "Aprueba la solicitud antes de crear o vincular la cuenta",
    };

    public static void MarkLinked(AccessRequest request, Guid userId, Guid? actorId)
    {
        if (request.Status == AccessRequestStatus.Created && request.LinkedUserId == userId) return;

        var now = DateTime.UtcNow;
        request.Status = AccessRequestStatus.Created;
        request.LinkedUserId = userId;
        request.ReviewedAt = now;
        request.ReviewedByUserId = actorId;
        request.UpdatedAt = now;
    }

    private static Task<AccessRequestDto> GetDtoAsync(AppDbContext db, Guid id, CancellationToken cancellationToken) =>
        Project(db, db.AccessRequests.AsNoTracking().Where(request => request.Id == id)).SingleAsync(cancellationToken);

    private static IQueryable<AccessRequestDto> Project(AppDbContext db, IQueryable<AccessRequest> requests) =>
        requests.Select(request => new AccessRequestDto(
            request.Id,
            request.FirstName,
            request.LastName,
            request.FullName,
            request.Email,
            request.RequestedUsername,
            request.Institution,
            request.Message,
            request.Status,
            request.CreatedAt,
            request.UpdatedAt,
            request.ReviewedAt,
            db.Users.Where(user => user.Id == request.ReviewedByUserId).Select(user => user.Name).FirstOrDefault(),
            request.SuggestedUserId,
            request.SuggestedProfessionalId,
            request.LinkedUserId,
            db.Users.Where(user => user.Id == request.LinkedUserId).Select(user => user.Name).FirstOrDefault()));

    private ObjectResult NotFoundRequest() =>
        Problem(statusCode: StatusCodes.Status404NotFound, title: "Solicitud no encontrada");
}

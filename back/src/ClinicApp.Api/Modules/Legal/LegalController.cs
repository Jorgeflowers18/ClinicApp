using System.Linq.Expressions;
using ClinicApp.Api.Common;
using ClinicApp.Api.Common.Tenancy;
using ClinicApp.Api.Data;
using ClinicApp.Api.Modules.Auth;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace ClinicApp.Api.Modules.Legal;

/// <summary>
/// Los textos legales para leer (públicos) y lo que el admin de una clínica tiene que aceptar o ver (PL-03 § 2). La
/// clínica acepta por medio de su admin; el resto del personal no acepta nada.
/// </summary>
[ApiController]
[Route("api/legal")]
[AnyAuthenticated]
public sealed class LegalController(AppDbContext db, TenantContext tenant, InstitutionTimeZones zones, TimeProvider time) : ControllerBase
{
    private DateOnly Today => ClinicClock.For(zones.Default, time).Today;

    /// <summary>La versión que rige hoy de cada tipo. La usan <c>/terminos</c> y <c>/privacidad</c>.</summary>
    [HttpGet("current")]
    [AllowAnonymous]
    public async Task<ActionResult<List<LegalDocumentPublicDto>>> Current(CancellationToken cancellationToken)
    {
        var ids = LegalRules.InForce(await LegalRules.PublishedAsync(db, cancellationToken), Today).Select(document => document.Id).ToList();
        return (await PublicQuery(document => ids.Contains(document.Id)).ToListAsync(cancellationToken)).OrderBy(document => document.Kind).ToList();
    }

    /// <summary>Una versión publicada (la que rige, una anunciada o una anterior), para el enlace de un aviso.</summary>
    [HttpGet("{id:guid}")]
    [AllowAnonymous]
    public async Task<ActionResult<LegalDocumentPublicDto>> Get(Guid id, CancellationToken cancellationToken) =>
        await PublicQuery(document => document.Id == id).FirstOrDefaultAsync(cancellationToken) is { } document
            ? document
            : Problem(statusCode: StatusCodes.Status404NotFound, title: LegalRules.NotFoundMessage);

    /// <summary>
    /// Lo que tiene pendiente el admin en esta clínica: las versiones que tiene que aceptar y los avisos sin cerrar. Si
    /// alguna es <c>blocking</c>, el front no lo deja seguir hasta aceptarla.
    /// </summary>
    [HttpGet("pending")]
    [Authorize(Roles = Roles.Admin)]
    public async Task<ActionResult<List<LegalPendingDto>>> Pending(CancellationToken cancellationToken)
    {
        var published = await LegalRules.PublishedAsync(db, cancellationToken);
        var accepted = await LegalRules.AcceptedAsync(db, tenant.InstitutionId, cancellationToken);
        var requirements = LegalRules.Requirements(published, accepted, Today).ToDictionary(requirement => requirement.DocumentId);

        // Los avisos, solo de la última versión de cada tipo (una anterior ya quedó reemplazada) y si no la aceptó.
        var latest = LegalRules.Latest(published).Select(document => document.Id).ToHashSet();
        var userId = User.GetUserId()!.Value;
        var notices = (await db.LegalNotifications.AsNoTracking()
                .Where(notification => notification.UserId == userId && notification.SeenAt == null)
                .Select(notification => notification.DocumentId)
                .ToListAsync(cancellationToken))
            .Where(id => latest.Contains(id) && !accepted.Contains(id))
            .ToHashSet();

        var ids = requirements.Keys.Concat(notices).Distinct().ToList();
        var documents = await PublicQuery(document => ids.Contains(document.Id)).ToListAsync(cancellationToken);
        return documents
            .OrderBy(document => document.Kind).ThenBy(document => document.EffectiveFrom)
            .Select(document => new LegalPendingDto(document.Id, document.Kind, document.Version, document.Title, document.ContentHtml,
                document.ChangeSummary, document.EffectiveFrom, requirements.ContainsKey(document.Id),
                requirements.TryGetValue(document.Id, out var requirement) && requirement.Blocking, notices.Contains(document.Id)))
            .ToList();
    }

    /// <summary>Cierra el aviso de una versión. Si ya estaba cerrado, no cambia nada.</summary>
    [HttpPost("{id:guid}/seen")]
    [Authorize(Roles = Roles.Admin)]
    public async Task<IActionResult> Seen(Guid id, CancellationToken cancellationToken)
    {
        var userId = User.GetUserId()!.Value;
        var notification = await db.LegalNotifications.FirstOrDefaultAsync(entry => entry.DocumentId == id && entry.UserId == userId, cancellationToken);
        if (notification is null) return Problem(statusCode: StatusCodes.Status404NotFound, title: "No tienes un aviso de este texto");
        notification.SeenAt ??= DateTime.UtcNow;
        await db.SaveChangesAsync(cancellationToken);
        return NoContent();
    }

    /// <summary>
    /// La clínica acepta una versión, por medio de su admin. Solo vale para lo que tiene que aceptar (la primera vez de
    /// la clínica, o una versión que lo pide); si ya la aceptó, no cambia nada. Cierra su aviso.
    /// </summary>
    [HttpPost("{id:guid}/accept")]
    [Authorize(Roles = Roles.Admin)]
    public async Task<IActionResult> Accept(Guid id, CancellationToken cancellationToken)
    {
        var institutionId = tenant.InstitutionId;
        var userId = User.GetUserId()!.Value;

        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        await LegalRules.LockInstitutionAsync(db, institutionId, cancellationToken);
        var published = await LegalRules.PublishedAsync(db, cancellationToken);
        var document = published.FirstOrDefault(entry => entry.Id == id);
        if (document is null) return Problem(statusCode: StatusCodes.Status404NotFound, title: LegalRules.NotFoundMessage);

        var accepted = await LegalRules.AcceptedAsync(db, institutionId, cancellationToken);
        if (accepted.Contains(id)) return NoContent();
        if (LegalRules.Requirements(published, accepted, Today).All(requirement => requirement.DocumentId != id))
        {
            return Problem(statusCode: StatusCodes.Status409Conflict, title: "Esta versión no se tiene que aceptar",
                detail: "Solo se acepta la que rige la primera vez que entras, o una versión nueva que lo pide.");
        }

        var now = DateTime.UtcNow;
        db.LegalAcceptances.Add(new LegalAcceptance { Id = Guid.CreateVersion7(), DocumentId = id, UserId = userId, AcceptedAt = now });

        // La primera vez de la clínica en este tipo: si ya hay una versión posterior anunciada, se le avisa a este admin
        // (al publicarla, la clínica todavía no tenía nada aceptado, o no existía).
        var firstOfKind = published.Where(entry => entry.Kind == document.Kind).All(entry => !accepted.Contains(entry.Id));
        var toNotice = firstOfKind
            ? published.Where(entry => entry.Kind == document.Kind).SkipWhile(entry => entry.Id != id).Skip(1).Select(entry => entry.Id).ToList()
            : [];
        var existing = await db.LegalNotifications
            .Where(entry => entry.UserId == userId && (entry.DocumentId == id || toNotice.Contains(entry.DocumentId)))
            .ToListAsync(cancellationToken);
        foreach (var notification in existing.Where(entry => entry.DocumentId == id)) notification.SeenAt ??= now;
        foreach (var later in toNotice.Where(laterId => existing.All(entry => entry.DocumentId != laterId)))
        {
            db.LegalNotifications.Add(new LegalNotification { Id = Guid.CreateVersion7(), DocumentId = later, UserId = userId, CreatedAt = now });
        }

        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return NoContent();
    }

    /// <summary>Las versiones publicadas que cumplen el filtro. Se filtra antes de armar el DTO, para que EF lo traduzca.</summary>
    private IQueryable<LegalDocumentPublicDto> PublicQuery(Expression<Func<LegalDocument, bool>> filter) =>
        db.LegalDocuments.AsNoTracking()
            .Where(document => document.Status != LegalStatuses.Borrador)
            .Where(filter)
            .Select(document => new LegalDocumentPublicDto(document.Id, document.Kind, document.Version, document.Title, document.ContentHtml,
                document.ChangeSummary, document.EffectiveFrom));
}

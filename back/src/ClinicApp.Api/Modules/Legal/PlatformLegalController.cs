using System.Linq.Expressions;
using ClinicApp.Api.Common;
using ClinicApp.Api.Data;
using ClinicApp.Api.Modules.Auth;
using ClinicApp.Api.Modules.Platform;
using ClinicApp.Api.Modules.Staff;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.EntityFrameworkCore;

namespace ClinicApp.Api.Modules.Legal;

/// <summary>
/// "Textos legales" de la plataforma (PL-03 § 2): los borradores, la vista previa y la publicación. ⚖️ El contenido lo
/// escribe VALO con su asesoría legal; la app lo guarda limpio, lo versiona y registra las aceptaciones.
/// </summary>
[ApiController]
[Route("api/platform/legal-documents")]
[RequirePlatform]
public sealed class PlatformLegalController(AppDbContext db, InstitutionTimeZones zones, TimeProvider time) : ControllerBase
{
    private DateOnly Today => ClinicClock.For(zones.Default, time).Today;

    /// <summary>Todas las versiones de cada tipo, la más nueva primero.</summary>
    [HttpGet]
    public async Task<ActionResult<List<LegalDocumentSummaryDto>>> List(CancellationToken cancellationToken) =>
        (await SummariesAsync(_ => true, cancellationToken))
            .OrderBy(document => document.Kind).ThenByDescending(document => document.Status == LegalStatuses.Borrador)
            .ThenByDescending(document => document.EffectiveFrom).ThenByDescending(document => document.PublishedAt)
            .ToList();

    [HttpGet("{id:guid}")]
    public async Task<ActionResult<LegalDocumentDetailDto>> Get(Guid id, CancellationToken cancellationToken) =>
        await DetailAsync(id, cancellationToken) is { } detail ? detail : NotFoundDocument();

    /// <summary>Un borrador nuevo (201). El HTML se guarda limpio.</summary>
    [HttpPost]
    public async Task<ActionResult<LegalDocumentDetailDto>> Create(LegalDocumentRequest request, CancellationToken cancellationToken)
    {
        var document = new LegalDocument { Id = Guid.CreateVersion7(), CreatedAt = DateTime.UtcNow, CreatedByUserId = User.GetUserId() };
        if (await ApplyAsync(document, request, cancellationToken) is { } error) return error;
        db.LegalDocuments.Add(document);
        if (await SaveAsync(cancellationToken) is { } conflict) return conflict;
        return StatusCode(StatusCodes.Status201Created, await DetailAsync(document.Id, cancellationToken));
    }

    /// <summary>Editar un borrador. Una versión publicada ya no se edita (409): se publica otra.</summary>
    [HttpPut("{id:guid}")]
    public async Task<ActionResult<LegalDocumentDetailDto>> Update(Guid id, LegalDocumentRequest request, CancellationToken cancellationToken)
    {
        var document = await db.LegalDocuments.FirstOrDefaultAsync(entry => entry.Id == id, cancellationToken);
        if (document is null) return NotFoundDocument();
        if (document.Status != LegalStatuses.Borrador) return AlreadyPublished();
        if (await ApplyAsync(document, request, cancellationToken) is { } error) return error;
        if (await SaveAsync(cancellationToken) is { } conflict) return conflict;
        return await DetailAsync(id, cancellationToken) ?? (ActionResult<LegalDocumentDetailDto>)NotFoundDocument();
    }

    /// <summary>Borrar un borrador que no se va a publicar. Una versión publicada no se borra (409).</summary>
    [HttpDelete("{id:guid}")]
    public async Task<IActionResult> Delete(Guid id, CancellationToken cancellationToken)
    {
        var document = await db.LegalDocuments.FirstOrDefaultAsync(entry => entry.Id == id, cancellationToken);
        if (document is null) return NotFoundDocument();
        if (document.Status != LegalStatuses.Borrador) return AlreadyPublished();
        db.LegalDocuments.Remove(document);
        await db.SaveChangesAsync(cancellationToken);
        return NoContent();
    }

    /// <summary>El HTML como se va a ver, ya limpio, sin guardarlo (la vista previa mientras se escribe).</summary>
    [HttpPost("preview")]
    public ActionResult<LegalPreviewDto> Preview(LegalPreviewRequest request)
    {
        var clean = LegalHtml.Clean(request.ContentHtml);
        return new LegalPreviewDto(clean, clean != request.ContentHtml.Trim());
    }

    /// <summary>
    /// Publica un borrador. La versión anterior del tipo pasa a <c>reemplazada</c> (y rige hasta que rija esta). Si ya
    /// había una, cada admin de cada clínica activa recibe un aviso en la app. La primera versión de un tipo no avisa:
    /// cada clínica la acepta la primera vez que entra su admin.
    /// </summary>
    [HttpPost("{id:guid}/publish")]
    public async Task<ActionResult<LegalPublishedDto>> Publish(Guid id, CancellationToken cancellationToken)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        var kind = await db.LegalDocuments.Where(entry => entry.Id == id).Select(entry => entry.Kind).FirstOrDefaultAsync(cancellationToken);
        if (kind is null) return NotFoundDocument();
        await LegalRules.LockKindAsync(db, kind, cancellationToken);

        var document = await db.LegalDocuments.FirstAsync(entry => entry.Id == id, cancellationToken);
        if (document.Status != LegalStatuses.Borrador) return AlreadyPublished();

        var previous = await db.LegalDocuments
            .Where(entry => entry.Kind == kind && entry.Status != LegalStatuses.Borrador)
            .ToListAsync(cancellationToken);
        var errors = new ModelStateDictionary();
        if (document.EffectiveFrom < Today) errors.AddModelError("effectiveFrom", "No puede regir desde antes de hoy");
        var last = previous.OrderBy(entry => entry.EffectiveFrom).ThenBy(entry => entry.PublishedAt).LastOrDefault();
        if (last is not null)
        {
            if (document.EffectiveFrom < last.EffectiveFrom)
            {
                errors.AddModelError("effectiveFrom", $"No puede regir antes que la versión {last.Version} ({last.EffectiveFrom:yyyy-MM-dd})");
            }
            if (document.NoticeMode is null) errors.AddModelError("noticeMode", "Elige si la versión nueva solo se avisa o se tiene que aceptar");
            if (string.IsNullOrWhiteSpace(document.ChangeSummary)) errors.AddModelError("changeSummary", "Resume qué cambió: va en el aviso a las clínicas");
        }
        if (errors.ErrorCount > 0) return this.ValidationError(errors, "No se puede publicar todavía");

        var now = DateTime.UtcNow;
        foreach (var entry in previous.Where(entry => entry.Status == LegalStatuses.Publicada)) entry.Status = LegalStatuses.Reemplazada;
        document.Status = LegalStatuses.Publicada;
        document.PublishedAt = now;
        document.PublishedByUserId = User.GetUserId();
        document.UpdatedAt = now;
        // La primera de un tipo no lleva modo: toda clínica la acepta al entrar.
        if (last is null) document.NoticeMode = null;

        var notified = 0;
        if (last is not null)
        {
            var admins = await (
                    from member in db.StaffMembers.IgnoreQueryFilters()
                    join institution in db.Institutions on member.InstitutionId equals institution.Id
                    join user in db.Users on member.UserId equals user.Id
                    where institution.Active && member.Role == Roles.Admin && member.Status == StaffStatuses.Active
                        && user.Status == AccountStatuses.Active
                    select new { UserId = user.Id, member.InstitutionId })
                .Distinct()
                .ToListAsync(cancellationToken);
            db.LegalNotifications.AddRange(admins.Select(admin => new LegalNotification
            {
                Id = Guid.CreateVersion7(), DocumentId = id, UserId = admin.UserId, InstitutionId = admin.InstitutionId, CreatedAt = now,
            }));
            notified = admins.Count;
        }

        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        var summary = (await SummariesAsync(entry => entry.Id == id, cancellationToken)).Single();
        return new LegalPublishedDto(summary, notified);
    }

    /// <summary>Copia los datos del pedido al borrador, con el HTML limpio. Devuelve el 400 si algo no vale.</summary>
    private async Task<ObjectResult?> ApplyAsync(LegalDocument document, LegalDocumentRequest request, CancellationToken cancellationToken)
    {
        var errors = new ModelStateDictionary();
        var content = LegalHtml.Clean(request.ContentHtml);
        if (!LegalHtml.HasText(content)) errors.AddModelError("contentHtml", "El texto no tiene nada para leer después de limpiarlo");
        if (content.Length > LegalRules.ContentMaxLength) errors.AddModelError("contentHtml", "El texto es demasiado largo");
        var version = request.Version.Trim();
        if (version.Length == 0) errors.AddModelError("version", "Ingresa la versión");
        var title = request.Title.Trim();
        if (title.Length == 0) errors.AddModelError("title", "Ingresa el título");
        if (errors.ErrorCount > 0) return this.ValidationError(errors);

        if (await db.LegalDocuments.AnyAsync(entry => entry.Id != document.Id && entry.Kind == request.Kind && entry.Version == version, cancellationToken))
        {
            return this.FieldConflict("version", $"Ya existe la versión {version} de este texto");
        }

        document.Kind = request.Kind;
        document.Version = version;
        document.Title = title;
        document.ContentHtml = content;
        document.ChangeSummary = Validation.Clean(request.ChangeSummary);
        document.EffectiveFrom = Validation.ParseDate(request.EffectiveFrom)!.Value;
        document.NoticeMode = request.NoticeMode;
        document.UpdatedAt = DateTime.UtcNow;
        return null;
    }

    /// <summary>Guarda; dos borradores con la misma versión a la vez chocan en el índice único (409).</summary>
    private async Task<ObjectResult?> SaveAsync(CancellationToken cancellationToken)
    {
        try
        {
            await db.SaveChangesAsync(cancellationToken);
            return null;
        }
        catch (DbUpdateException exception) when (exception.InnerException is Npgsql.PostgresException { SqlState: Npgsql.PostgresErrorCodes.UniqueViolation })
        {
            return this.FieldConflict("version", "Ya existe esa versión de este texto");
        }
    }

    private async Task<LegalDocumentDetailDto?> DetailAsync(Guid id, CancellationToken cancellationToken)
    {
        var summary = (await SummariesAsync(entry => entry.Id == id, cancellationToken)).SingleOrDefault();
        if (summary is null) return null;
        var content = await db.LegalDocuments.Where(entry => entry.Id == id).Select(entry => entry.ContentHtml).FirstAsync(cancellationToken);
        return new LegalDocumentDetailDto(summary, content);
    }

    /// <summary>Las versiones que cumplen el filtro, con quién las publicó y cuántos avisos y aceptaciones tienen.</summary>
    private async Task<List<LegalDocumentSummaryDto>> SummariesAsync(Expression<Func<LegalDocument, bool>> filter, CancellationToken cancellationToken)
    {
        var rows = await (
                from document in db.LegalDocuments.AsNoTracking().Where(filter)
                join publisher in db.Users.AsNoTracking() on document.PublishedByUserId equals publisher.Id into publishers
                from publisher in publishers.DefaultIfEmpty()
                select new
                {
                    Document = new
                    {
                        document.Id, document.Kind, document.Version, document.Title, document.ChangeSummary, document.EffectiveFrom,
                        document.NoticeMode, document.Status, document.CreatedAt, document.UpdatedAt, document.PublishedAt,
                    },
                    PublishedByName = publisher == null ? null : publisher.Name,
                    Notified = db.LegalNotifications.IgnoreQueryFilters().Count(notification => notification.DocumentId == document.Id),
                    Seen = db.LegalNotifications.IgnoreQueryFilters().Count(notification => notification.DocumentId == document.Id && notification.SeenAt != null),
                    Accepted = db.LegalAcceptances.IgnoreQueryFilters().Count(acceptance => acceptance.DocumentId == document.Id),
                })
            .ToListAsync(cancellationToken);

        var inForce = LegalRules.InForce(await LegalRules.PublishedAsync(db, cancellationToken), Today).Select(document => document.Id).ToHashSet();
        return [.. rows.Select(row => new LegalDocumentSummaryDto(
            row.Document.Id, row.Document.Kind, row.Document.Version, row.Document.Title, row.Document.ChangeSummary, row.Document.EffectiveFrom,
            row.Document.NoticeMode, row.Document.Status, inForce.Contains(row.Document.Id), row.Document.CreatedAt, row.Document.UpdatedAt,
            row.Document.PublishedAt, row.PublishedByName, row.Notified, row.Seen, row.Accepted))];
    }

    private ObjectResult NotFoundDocument() => Problem(statusCode: StatusCodes.Status404NotFound, title: LegalRules.NotFoundMessage);

    private ObjectResult AlreadyPublished() => Problem(statusCode: StatusCodes.Status409Conflict,
        title: "Esta versión ya está publicada y no se cambia", detail: "Para cambiar el texto, crea una versión nueva.");
}

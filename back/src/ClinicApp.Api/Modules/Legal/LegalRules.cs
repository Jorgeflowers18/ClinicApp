using ClinicApp.Api.Data;
using Microsoft.EntityFrameworkCore;

namespace ClinicApp.Api.Modules.Legal;

/// <summary>
/// Las reglas de los textos legales (PL-03 § 4): cuál rige hoy y qué tiene pendiente cada clínica.
/// <para>Las versiones publicadas de un tipo se ordenan por <c>effective_from</c> y, a igual fecha, por
/// <c>published_at</c>. <b>Rige</b> la última con <c>effective_from</c> de hoy o antes; una publicada con fecha futura
/// queda anunciada y rige desde ese día.</para>
/// <para>Lo que la clínica tiene que aceptar, por tipo:</para>
/// <list type="bullet">
/// <item><b>Si nunca aceptó una versión de ese tipo</b> (la primera vez que entra su admin): la que rige, o la
/// anunciada si todavía no rige ninguna.</item>
/// <item><b>Si ya aceptó una</b>: la última, solo si alguna posterior a la aceptada se publicó como
/// <see cref="LegalNoticeModes.RequiereAceptacion"/>.</item>
/// </list>
/// <para>Es <b>bloqueante</b> cuando ya rige: el admin no sigue hasta aceptarla. Antes, la puede aceptar desde el aviso.</para>
/// </summary>
public static class LegalRules
{
    public const int VersionMaxLength = 40;
    public const int TitleMaxLength = 200;
    public const int ChangeSummaryMaxLength = 2000;
    public const int ContentMaxLength = 500_000;

    public const string NotFoundMessage = "El texto legal no existe";

    /// <summary>Una versión publicada, con lo necesario para ordenar y decidir.</summary>
    public sealed record Published(Guid Id, string Kind, DateOnly EffectiveFrom, DateTime PublishedAt, string? NoticeMode);

    /// <summary>Lo que se le pide a la clínica de una versión.</summary>
    public readonly record struct Requirement(Guid DocumentId, bool Blocking);

    /// <summary>Las versiones publicadas (de todos los tipos), en orden.</summary>
    public static async Task<List<Published>> PublishedAsync(AppDbContext db, CancellationToken cancellationToken) =>
        (await db.LegalDocuments.AsNoTracking()
            .Where(document => document.Status != LegalStatuses.Borrador)
            .Select(document => new Published(document.Id, document.Kind, document.EffectiveFrom, document.PublishedAt!.Value, document.NoticeMode))
            .ToListAsync(cancellationToken))
        .OrderBy(document => document.EffectiveFrom).ThenBy(document => document.PublishedAt).ToList();

    /// <summary>La versión que rige hoy de cada tipo (los que tienen una).</summary>
    public static IEnumerable<Published> InForce(IEnumerable<Published> published, DateOnly today) =>
        published.Where(document => document.EffectiveFrom <= today)
            .GroupBy(document => document.Kind)
            .Select(group => group.Last());

    /// <summary>La última publicada de cada tipo, rija o no.</summary>
    public static IEnumerable<Published> Latest(IEnumerable<Published> published) =>
        published.GroupBy(document => document.Kind).Select(group => group.Last());

    /// <summary>Lo que la clínica tiene que aceptar, según lo que ya aceptó (ver la descripción de la clase).</summary>
    public static List<Requirement> Requirements(IReadOnlyList<Published> published, ISet<Guid> accepted, DateOnly today)
    {
        var requirements = new List<Requirement>();
        foreach (var group in published.GroupBy(document => document.Kind))
        {
            var versions = group.ToList();
            var acceptedIndex = versions.FindLastIndex(document => accepted.Contains(document.Id));
            if (acceptedIndex < 0)
            {
                var entry = versions.LastOrDefault(document => document.EffectiveFrom <= today) ?? versions[^1];
                requirements.Add(new Requirement(entry.Id, entry.EffectiveFrom <= today));
                continue;
            }

            var demanding = versions.Skip(acceptedIndex + 1).Where(document => document.NoticeMode == LegalNoticeModes.RequiereAceptacion).ToList();
            if (demanding.Count == 0) continue;
            requirements.Add(new Requirement(versions[^1].Id, demanding.Any(document => document.EffectiveFrom <= today)));
        }
        return requirements;
    }

    /// <summary>Lo que aceptó la clínica (ids de versiones).</summary>
    public static async Task<HashSet<Guid>> AcceptedAsync(AppDbContext db, Guid institutionId, CancellationToken cancellationToken) =>
        [.. await db.LegalAcceptances.IgnoreQueryFilters().AsNoTracking()
            .Where(acceptance => acceptance.InstitutionId == institutionId)
            .Select(acceptance => acceptance.DocumentId)
            .ToListAsync(cancellationToken)];

    /// <summary>Bloqueo por tipo: dos publicaciones del mismo tipo no se cruzan.</summary>
    public static Task LockKindAsync(AppDbContext db, string kind, CancellationToken cancellationToken) =>
        db.Database.ExecuteSqlInterpolatedAsync($"SELECT pg_advisory_xact_lock(hashtext({"legal-documents:" + kind}))", cancellationToken);

    /// <summary>Bloqueo por clínica, para aceptar sin duplicar.</summary>
    public static Task LockInstitutionAsync(AppDbContext db, Guid institutionId, CancellationToken cancellationToken) =>
        db.Database.ExecuteSqlInterpolatedAsync($"SELECT pg_advisory_xact_lock(hashtext({"legal-acceptances:" + institutionId}))", cancellationToken);
}

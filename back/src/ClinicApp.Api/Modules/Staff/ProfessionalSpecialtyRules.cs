using System.Globalization;
using ClinicApp.Api.Common;
using ClinicApp.Api.Data;
using ClinicApp.Api.Modules.Appointments;
using Microsoft.EntityFrameworkCore;

namespace ClinicApp.Api.Modules.Staff;

/// <summary>Un error de una selección de tipo o especialidades: en qué campo, con qué mensaje y si es 400 o 409.</summary>
public sealed record SelectionError(string Field, string Message, bool Conflict);

/// <summary>
/// Especialidades y tipo de un profesional (ADM-04). Las usan <see cref="ProfessionalsController"/>, el seeder y los
/// catálogos.
/// <list type="bullet">
/// <item>El texto <c>professionals.specialty</c> se calcula con los nombres en orden alfabético, unidos con " · " (E1).</item>
/// <item>Un texto sin ids (compatibilidad) se separa por " · ": cada nombre se vincula con su especialidad o, si no
/// existe, se crea sin clasificar (E2).</item>
/// <item>Lo nuevo de una selección tiene que estar activo y ser compatible con el tipo; lo que el profesional ya tenía
/// se conserva aunque se haya desactivado (E4, E5). Es la regla <c>specialtySelectionError</c> del frontend.</item>
/// </list>
/// </summary>
public static class ProfessionalSpecialtyRules
{
    public const int TextMaxLength = 250;
    public const string Separator = " · ";

    private static readonly StringComparer Spanish = StringComparer.Create(CultureInfo.GetCultureInfo("es"), ignoreCase: true);

    /// <summary>"Endodoncia · Ortodoncia": los nombres en orden alfabético.</summary>
    public static string TextOf(IEnumerable<string> names) => string.Join(Separator, names.Order(Spanish));

    /// <summary>Los nombres de un texto viejo: separados por "·", sin espacios sobrantes y sin repetir.</summary>
    public static List<string> SplitText(string text) =>
        [.. text.Split('·', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(name => string.Join(' ', name.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)))
            .Where(name => name.Length > 0)
            .DistinctBy(CatalogNames.Normalize)];

    /// <summary>
    /// Las especialidades de un texto viejo (E2): las que existen por nombre (sin tildes ni mayúsculas) y las que faltan,
    /// creadas sin clasificar. Las nuevas se insertan ya, con <c>ON CONFLICT DO NOTHING</c>: si otro guardado crea la
    /// misma a la vez, la base espera al primero y los dos quedan con la misma especialidad.
    /// </summary>
    public static async Task<List<Guid>> FromTextAsync(AppDbContext db, string text, CancellationToken cancellationToken)
    {
        var names = SplitText(text).Select(name => name.Length > 80 ? name[..80] : name).ToList();
        var keys = names.Select(name => Truncate(CatalogNames.Normalize(name))).ToList();
        var existing = await ExistingAsync(db, keys, cancellationToken);

        var now = DateTime.UtcNow;
        var created = false;
        for (var index = 0; index < names.Count; index++)
        {
            if (existing.ContainsKey(keys[index])) continue;
            await db.Database.ExecuteSqlAsync($"""
                INSERT INTO specialties (id, institution_id, name, normalized_name, description, active, created_at, updated_at)
                VALUES ({Guid.CreateVersion7()}, {db.CurrentInstitutionId}, {names[index]}, {keys[index]}, '', true, {now}, {now})
                ON CONFLICT (institution_id, normalized_name) DO NOTHING
                """, cancellationToken);
            created = true;
        }
        if (created) existing = await ExistingAsync(db, keys, cancellationToken);

        return [.. keys.Select(key => existing[key]).Distinct()];
    }

    private static string Truncate(string key) => key.Length > 80 ? key[..80] : key;

    private static Task<Dictionary<string, Guid>> ExistingAsync(AppDbContext db, List<string> keys, CancellationToken cancellationToken) =>
        db.Specialties.AsNoTracking().Where(specialty => keys.Contains(specialty.NormalizedName))
            .ToDictionaryAsync(specialty => specialty.NormalizedName, specialty => specialty.Id, cancellationToken);

    /// <summary>
    /// ¿Es válida la selección? Ids que existen, lo nuevo activo y compatible con el tipo. <paramref name="previousIds"/>
    /// y <paramref name="previousTypeId"/> son lo que el profesional ya tenía (vacío al crear).
    /// </summary>
    public static async Task<SelectionError?> CheckAsync(
        AppDbContext db, IReadOnlyCollection<Guid> specialtyIds, Guid? typeId,
        IReadOnlyCollection<Guid> previousIds, Guid? previousTypeId, CancellationToken cancellationToken)
    {
        if (specialtyIds.Count == 0) return new("specialtyIds", "Selecciona al menos una especialidad", false);

        if (typeId is { } wantedType)
        {
            var type = await db.ProfessionalTypes.AsNoTracking().FirstOrDefaultAsync(entry => entry.Id == wantedType, cancellationToken);
            if (type is null) return new("professionalTypeId", "El tipo profesional no existe", false);
            if (!type.Active && wantedType != previousTypeId) return new("professionalTypeId", "Selecciona un tipo profesional activo", true);
        }

        var specialties = await db.Specialties.AsNoTracking().Where(specialty => specialtyIds.Contains(specialty.Id)).ToListAsync(cancellationToken);
        if (specialties.Count != specialtyIds.Count) return new("specialtyIds", "Una especialidad ya no está disponible. Revisa la selección", false);

        var compatibility = (await db.SpecialtyProfessionalTypes.AsNoTracking().Where(link => specialtyIds.Contains(link.SpecialtyId)).ToListAsync(cancellationToken))
            .ToLookup(link => link.SpecialtyId, link => link.ProfessionalTypeId);
        foreach (var specialty in specialties)
        {
            var kept = previousIds.Contains(specialty.Id);
            if (!specialty.Active && !kept) return new("specialtyIds", "Selecciona especialidades activas", true);

            var types = compatibility[specialty.Id].ToList();
            var compatible = types.Count == 0 || (typeId is { } current && types.Contains(current));
            if (!compatible && !(kept && typeId == previousTypeId))
            {
                return new("specialtyIds", "Revisa las especialidades: alguna no es compatible con el tipo profesional seleccionado", true);
            }
        }

        var text = TextOf(specialties.Select(specialty => specialty.Name));
        return text.Length > TextMaxLength ? new("specialtyIds", $"Las especialidades juntas superan {TextMaxLength} caracteres. Reduce la selección", false) : null;
    }

    /// <summary>
    /// Deja al profesional con esas especialidades y recalcula su texto. No guarda. Las especialidades pueden estar
    /// recién agregadas al contexto (sin guardar).
    /// </summary>
    public static async Task ApplyAsync(AppDbContext db, Professional professional, IReadOnlyCollection<Guid> specialtyIds, CancellationToken cancellationToken)
    {
        var current = await db.ProfessionalSpecialties.Where(link => link.ProfessionalId == professional.Id).ToListAsync(cancellationToken);
        db.ProfessionalSpecialties.RemoveRange(current.Where(link => !specialtyIds.Contains(link.SpecialtyId)));
        db.ProfessionalSpecialties.AddRange(specialtyIds.Distinct().Where(id => current.All(link => link.SpecialtyId != id))
            .Select(id => new ProfessionalSpecialty { ProfessionalId = professional.Id, SpecialtyId = id }));

        var saved = await db.Specialties.AsNoTracking().Where(specialty => specialtyIds.Contains(specialty.Id)).Select(specialty => new { specialty.Id, specialty.Name }).ToListAsync(cancellationToken);
        var pending = db.ChangeTracker.Entries<Specialty>().Where(entry => entry.State == EntityState.Added && specialtyIds.Contains(entry.Entity.Id))
            .Select(entry => new { entry.Entity.Id, entry.Entity.Name });
        professional.Specialty = TextOf(saved.Concat(pending).DistinctBy(item => item.Id).Select(item => item.Name));
    }

    /// <summary>Al renombrar una especialidad, el texto de los profesionales que la tienen se vuelve a calcular. No guarda.</summary>
    public static async Task RefreshTextsAsync(AppDbContext db, Guid specialtyId, CancellationToken cancellationToken)
    {
        var professionalIds = await db.ProfessionalSpecialties.Where(link => link.SpecialtyId == specialtyId).Select(link => link.ProfessionalId).ToListAsync(cancellationToken);
        var professionals = await db.Professionals.Where(professional => professionalIds.Contains(professional.Id)).ToListAsync(cancellationToken);
        var names = (await db.ProfessionalSpecialties.Where(link => professionalIds.Contains(link.ProfessionalId))
                .Join(db.Specialties, link => link.SpecialtyId, specialty => specialty.Id, (link, specialty) => new { link.ProfessionalId, specialty.Id, specialty.Name })
                .ToListAsync(cancellationToken))
            .ToLookup(item => item.ProfessionalId);
        var renamed = db.ChangeTracker.Entries<Specialty>().FirstOrDefault(entry => entry.Entity.Id == specialtyId)?.Entity.Name;

        foreach (var professional in professionals)
        {
            var text = TextOf(names[professional.Id].Select(item => item.Id == specialtyId && renamed is not null ? renamed : item.Name));
            // Un nombre más largo puede pasar el límite: el texto solo se muestra, así que se acorta.
            professional.Specialty = text.Length > TextMaxLength ? text[..(TextMaxLength - 1)] + "…" : text;
        }
    }
}

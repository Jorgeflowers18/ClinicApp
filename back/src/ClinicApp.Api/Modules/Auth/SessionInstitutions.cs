using ClinicApp.Api.Data;
using ClinicApp.Api.Modules.Institution;
using ClinicApp.Api.Modules.Staff;
using Microsoft.EntityFrameworkCore;

namespace ClinicApp.Api.Modules.Auth;

/// <summary>Una clínica para elegir al entrar o en "Cambiar de clínica" (MC-01 § 6).</summary>
public record InstitutionChoiceDto(Guid Id, string Name, string LogoText, string? LogoImage, string Role, bool LastSelected);

/// <summary>La clínica de la sesión, en <see cref="AuthUserDto.Institution"/>.</summary>
public record CurrentInstitutionDto(Guid Id, string Name, string LogoText, string? LogoImage);

/// <summary>
/// Las clínicas en las que una persona puede entrar: sus fichas activas en clínicas activas (MC-01, MC-00 C13).
/// Se leen <b>sin</b> el filtro de la clínica, a propósito: se usan antes de tener una (login, renovación, elección).
/// </summary>
public static class SessionInstitutions
{
    public const string NoActiveInstitution = "No tienes una clínica activa";
    public const string NoActiveInstitutionDetail = "Comunícate con el administrador de tu clínica.";

    private sealed record Row(StaffMember Member, string Name, string LogoText, string? LogoImage);

    /// <summary>Las fichas activas de la persona en clínicas activas: la última usada primero, luego por nombre.</summary>
    public static async Task<List<InstitutionChoiceDto>> ChoicesAsync(AppDbContext db, Guid userId, CancellationToken cancellationToken)
    {
        var rows = await ActiveQuery(db, userId).ToListAsync(cancellationToken);
        var last = rows.Where(row => row.Member.LastSelectedAt != null).MaxBy(row => row.Member.LastSelectedAt);
        return [.. rows
            .OrderByDescending(row => row.Member.LastSelectedAt ?? DateTime.MinValue)
            .ThenBy(row => row.Name, StringComparer.CurrentCultureIgnoreCase)
            .Select(row => new InstitutionChoiceDto(row.Member.InstitutionId, row.Name, row.LogoText, row.LogoImage, row.Member.Role, row == last))];
    }

    /// <summary>La ficha activa de la persona en esa clínica, si la clínica está activa; o null.</summary>
    public static Task<StaffMember?> ActiveMemberAsync(AppDbContext db, Guid userId, Guid institutionId, CancellationToken cancellationToken) =>
        db.StaffMembers.IgnoreQueryFilters()
            .Where(member => member.UserId == userId && member.InstitutionId == institutionId && member.Status == StaffStatuses.Active)
            .Where(member => db.Institutions.Any(institution => institution.Id == member.InstitutionId && institution.Active))
            .FirstOrDefaultAsync(cancellationToken);

    /// <summary>La clínica de la sesión para la respuesta.</summary>
    public static Task<CurrentInstitutionDto?> CurrentAsync(AppDbContext db, Guid institutionId, CancellationToken cancellationToken) =>
        db.Institutions.AsNoTracking().Where(institution => institution.Id == institutionId)
            .Select(institution => new CurrentInstitutionDto(institution.Id, institution.Name, institution.LogoText, institution.LogoImage))
            .FirstOrDefaultAsync(cancellationToken);

    private static IQueryable<Row> ActiveQuery(AppDbContext db, Guid userId) =>
        db.StaffMembers.IgnoreQueryFilters()
            .Where(member => member.UserId == userId && member.Status == StaffStatuses.Active)
            .Join(db.Institutions.Where(institution => institution.Active), member => member.InstitutionId, institution => institution.Id,
                (member, institution) => new Row(member, institution.Name, institution.LogoText, institution.LogoImage));
}

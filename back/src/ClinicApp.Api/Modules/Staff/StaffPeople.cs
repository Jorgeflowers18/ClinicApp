using ClinicApp.Api.Data;
using ClinicApp.Api.Modules.Auth;
using Microsoft.EntityFrameworkCore;

namespace ClinicApp.Api.Modules.Staff;

/// <summary>
/// Las fichas del personal (ADM-05, F1; MC-01 D1). En cada clínica, una cuenta tiene como máximo una ficha, y una cuenta
/// y su profesional son la <b>misma</b> ficha (<see cref="StaffMember.ProfessionalId"/>). Todo trabaja sobre la clínica de
/// la sesión: el filtro global deja ver solo sus fichas.
/// <list type="bullet">
/// <item><b>Se desvinculan:</b> la ficha se queda con la cuenta, y el profesional recibe una ficha nueva con los
/// mismos nombres (el documento no se copia: es único en la clínica).</item>
/// <item><b>Se vinculan</b> y cada uno tenía su ficha: queda la de la cuenta, con lo que le faltaba (documento,
/// teléfono) y las sedes de las dos; la del profesional se borra.</item>
/// </list>
/// </summary>
public static class StaffPeople
{
    /// <summary>Primera palabra como nombres y el resto como apellidos (como <c>initialPersonNames</c> del frontend).</summary>
    public static (string FirstName, string LastName) SplitName(string name)
    {
        var parts = name.Split(' ', 2, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        var first = parts.ElementAtOrDefault(0) ?? "";
        var last = parts.ElementAtOrDefault(1) ?? "";
        return (first.Length > 80 ? first[..80] : first, last.Length > 80 ? last[..80] : last);
    }

    /// <summary>"Nombres Apellidos", el nombre para mostrar de la cuenta y del profesional (F2).</summary>
    public static string FullName(string firstName, string lastName) => $"{firstName.Trim()} {lastName.Trim()}".Trim();

    /// <summary>La ficha de la cuenta en la clínica de la sesión, o null si no trabaja en ella.</summary>
    public static Task<StaffMember?> OfUserAsync(AppDbContext db, Guid userId, CancellationToken cancellationToken) =>
        db.StaffMembers.FirstOrDefaultAsync(member => member.UserId == userId, cancellationToken);

    /// <summary>
    /// Crea la ficha de una cuenta en la clínica de la sesión, con su rol base y sus nombres (o los de su cuenta).
    /// La guarda.
    /// </summary>
    public static async Task<StaffMember> AddForUserAsync(
        AppDbContext db, User user, string role, string? firstName, string? lastName, CancellationToken cancellationToken)
    {
        var (first, last) = string.IsNullOrWhiteSpace(firstName) ? SplitName(user.Name) : (firstName.Trim(), lastName?.Trim() ?? "");
        var now = DateTime.UtcNow;
        var member = new StaffMember
        {
            Id = Guid.CreateVersion7(), UserId = user.Id, Role = role, FirstName = first, LastName = last,
            CreatedAt = now, UpdatedAt = now,
        };
        db.StaffMembers.Add(member);
        await db.SaveChangesAsync(cancellationToken);
        return member;
    }

    /// <summary>
    /// Deja la ficha de la cuenta vinculada al profesional pedido, o a ninguno. Si tenía otro, ese recibe su propia
    /// ficha; si el profesional tenía la suya (sin cuenta), se junta con esta; si estaba en la ficha de otra cuenta, la
    /// suelta. Guarda. Llamarlo dentro de la transacción del cambio.
    /// </summary>
    public static async Task LinkAsync(AppDbContext db, StaffMember account, Guid? professionalId, CancellationToken cancellationToken)
    {
        if (account.ProfessionalId == professionalId) return;

        if (account.ProfessionalId is { } previous)
        {
            account.ProfessionalId = null;
            account.UpdatedAt = DateTime.UtcNow;
            await db.SaveChangesAsync(cancellationToken);
            await AddForProfessionalAsync(db, previous, account.FirstName, account.LastName, cancellationToken);
        }

        if (professionalId is not { } wanted) return;

        var holder = await db.StaffMembers.FirstOrDefaultAsync(member => member.ProfessionalId == wanted && member.Id != account.Id, cancellationToken);
        if (holder is { UserId: not null })
        {
            // Estaba en la ficha de otra cuenta: la suelta.
            holder.ProfessionalId = null;
            holder.UpdatedAt = DateTime.UtcNow;
            await db.SaveChangesAsync(cancellationToken);
        }
        else if (holder is not null)
        {
            await MergeAsync(db, account, holder, cancellationToken);
        }

        account.ProfessionalId = wanted;
        account.UpdatedAt = DateTime.UtcNow;
        await db.SaveChangesAsync(cancellationToken);
    }

    /// <summary>Suelta al profesional de la ficha de su cuenta, si la tiene: el profesional recibe su propia ficha.</summary>
    public static async Task UnlinkProfessionalAsync(AppDbContext db, Guid professionalId, CancellationToken cancellationToken)
    {
        var holder = await db.StaffMembers.FirstOrDefaultAsync(member => member.ProfessionalId == professionalId && member.UserId != null, cancellationToken);
        if (holder is not null) await LinkAsync(db, holder, null, cancellationToken);
    }

    /// <summary>Le da su ficha a un profesional que no la tiene (uno recién creado). Guarda.</summary>
    public static async Task EnsureProfessionalAsync(AppDbContext db, Guid professionalId, CancellationToken cancellationToken)
    {
        if (await db.StaffMembers.AnyAsync(member => member.ProfessionalId == professionalId, cancellationToken)) return;
        var name = await db.Professionals.Where(professional => professional.Id == professionalId).Select(professional => professional.Name).FirstAsync(cancellationToken);
        var (first, last) = SplitName(name);
        await AddForProfessionalAsync(db, professionalId, first, last, cancellationToken);
    }

    private static async Task AddForProfessionalAsync(AppDbContext db, Guid professionalId, string firstName, string lastName, CancellationToken cancellationToken)
    {
        var now = DateTime.UtcNow;
        db.StaffMembers.Add(new StaffMember
        {
            Id = Guid.CreateVersion7(), ProfessionalId = professionalId, Role = Roles.Medico, FirstName = firstName, LastName = lastName,
            CreatedAt = now, UpdatedAt = now,
        });
        await db.SaveChangesAsync(cancellationToken);
    }

    /// <summary>Pasa a <paramref name="keep"/> lo que le falta de <paramref name="remove"/> y las sedes, y borra <paramref name="remove"/>.</summary>
    private static async Task MergeAsync(AppDbContext db, StaffMember keep, StaffMember remove, CancellationToken cancellationToken)
    {
        var (documentType, documentNumber, phone) = (remove.DocumentType, remove.DocumentNumber, remove.Phone);
        var branches = await db.StaffBranchAssignments.Where(link => link.StaffMemberId == remove.Id || link.StaffMemberId == keep.Id)
            .Select(link => link.BranchId).Distinct().ToListAsync(cancellationToken);

        // Primero se borra (libera el profesional y el documento en los índices únicos) y después se completa la otra.
        db.StaffMembers.Remove(remove);
        await db.SaveChangesAsync(cancellationToken);

        if (keep.DocumentNumber.Length == 0 && documentNumber.Length > 0)
        {
            keep.DocumentType = documentType;
            keep.DocumentNumber = documentNumber;
        }
        if (keep.Phone.Length == 0) keep.Phone = phone;
        var current = await db.StaffBranchAssignments.Where(link => link.StaffMemberId == keep.Id).Select(link => link.BranchId).ToListAsync(cancellationToken);
        db.StaffBranchAssignments.AddRange(branches.Except(current).Select(branchId => new StaffBranchAssignment { StaffMemberId = keep.Id, BranchId = branchId }));
        await db.SaveChangesAsync(cancellationToken);
    }
}

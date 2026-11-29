using ClinicApp.Api.Data;
using Microsoft.EntityFrameworkCore;

namespace ClinicApp.Api.Modules.Staff;

/// <summary>
/// Mantiene la regla de ADM-05 (F1): cada cuenta y cada profesional tienen su persona (<see cref="StaffMember"/>), y
/// una cuenta y el profesional vinculado a ella (<c>users.professional_id</c>) son la <b>misma</b> persona.
/// <para>Se llama después de cualquier cambio de vínculo: crear o editar una cuenta o un profesional, y los seeders.</para>
/// <list type="bullet">
/// <item><b>Se desvinculan:</b> la persona se queda con la cuenta, y el profesional recibe una persona nueva con los
/// mismos nombres (el documento no se copia: es único).</item>
/// <item><b>Se vinculan</b> y cada uno tenía su persona: queda la de la cuenta, con lo que le faltaba (documento,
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

    /// <summary>
    /// Deja en regla las personas de esas cuentas y esos profesionales (y de los que estén vinculados a ellos). Guarda
    /// los cambios, en varios pasos para no chocar con los índices únicos. Llamarlo dentro de la transacción del cambio.
    /// </summary>
    public static async Task ReconcileAsync(AppDbContext db, IEnumerable<Guid> userIds, IEnumerable<Guid> professionalIds, CancellationToken cancellationToken)
    {
        var users = userIds.ToHashSet();
        var professionals = professionalIds.ToHashSet();

        // Se amplía a los vinculados: las cuentas de esos profesionales, sus profesionales y los dueños de sus personas.
        for (var round = 0; round < 2; round++)
        {
            var linked = await db.Users.AsNoTracking()
                .Where(user => users.Contains(user.Id) || (user.ProfessionalId != null && professionals.Contains(user.ProfessionalId.Value)))
                .Select(user => new { user.Id, user.ProfessionalId }).ToListAsync(cancellationToken);
            users.UnionWith(linked.Select(user => user.Id));
            professionals.UnionWith(linked.Where(user => user.ProfessionalId != null).Select(user => user.ProfessionalId!.Value));

            var owners = await db.StaffMembers.AsNoTracking()
                .Where(member => (member.UserId != null && users.Contains(member.UserId.Value)) || (member.ProfessionalId != null && professionals.Contains(member.ProfessionalId.Value)))
                .Select(member => new { member.UserId, member.ProfessionalId }).ToListAsync(cancellationToken);
            users.UnionWith(owners.Where(owner => owner.UserId != null).Select(owner => owner.UserId!.Value));
            professionals.UnionWith(owners.Where(owner => owner.ProfessionalId != null).Select(owner => owner.ProfessionalId!.Value));
        }

        var accounts = await db.Users.AsNoTracking().Where(user => users.Contains(user.Id))
            .Select(user => new { user.Id, user.Name, user.ProfessionalId }).ToDictionaryAsync(user => user.Id, cancellationToken);
        var profiles = await db.Professionals.AsNoTracking().Where(professional => professionals.Contains(professional.Id))
            .Select(professional => new { professional.Id, professional.Name }).ToDictionaryAsync(professional => professional.Id, cancellationToken);
        var people = await db.StaffMembers
            .Where(member => (member.UserId != null && users.Contains(member.UserId.Value)) || (member.ProfessionalId != null && professionals.Contains(member.ProfessionalId.Value)))
            .ToListAsync(cancellationToken);
        var now = DateTime.UtcNow;

        // 1. Desvinculados: la persona se queda con la cuenta y suelta al profesional.
        var released = new List<StaffMember>();
        foreach (var member in people.Where(member => member.UserId is { } userId && member.ProfessionalId is { } professionalId
                     && accounts.TryGetValue(userId, out var account) && account.ProfessionalId != professionalId))
        {
            released.Add(new StaffMember
            {
                Id = Guid.CreateVersion7(), ProfessionalId = member.ProfessionalId, FirstName = member.FirstName, LastName = member.LastName,
                CreatedAt = now, UpdatedAt = now,
            });
            member.ProfessionalId = null;
            member.UpdatedAt = now;
        }
        if (released.Count > 0)
        {
            await db.SaveChangesAsync(cancellationToken);
            db.StaffMembers.AddRange(released);
            people.AddRange(released);
            await db.SaveChangesAsync(cancellationToken);
        }

        // 2. Vinculados: una sola persona para la cuenta y su profesional.
        foreach (var account in accounts.Values.Where(account => account.ProfessionalId is not null))
        {
            var professionalId = account.ProfessionalId!.Value;
            var ofAccount = people.FirstOrDefault(member => member.UserId == account.Id);
            var ofProfessional = people.FirstOrDefault(member => member.ProfessionalId == professionalId && member != ofAccount);

            if (ofAccount is not null && ofAccount.ProfessionalId == professionalId) continue;
            if (ofAccount is null && ofProfessional is null)
            {
                var (first, last) = SplitName(profiles.GetValueOrDefault(professionalId)?.Name ?? account.Name);
                var created = new StaffMember { Id = Guid.CreateVersion7(), UserId = account.Id, ProfessionalId = professionalId, FirstName = first, LastName = last, CreatedAt = now, UpdatedAt = now };
                db.StaffMembers.Add(created);
                people.Add(created);
            }
            else if (ofAccount is null)
            {
                ofProfessional!.UserId = account.Id;
                ofProfessional.UpdatedAt = now;
            }
            else if (ofProfessional is null)
            {
                ofAccount.ProfessionalId = professionalId;
                ofAccount.UpdatedAt = now;
            }
            else
            {
                await MergeAsync(db, ofAccount, ofProfessional, cancellationToken);
                people.Remove(ofProfessional);
                ofAccount.ProfessionalId = professionalId;
                ofAccount.UpdatedAt = now;
            }
            await db.SaveChangesAsync(cancellationToken);
        }

        // 3. Cuentas y profesionales sin persona.
        foreach (var account in accounts.Values.Where(account => people.All(member => member.UserId != account.Id)))
        {
            var (first, last) = SplitName(account.Name);
            var created = new StaffMember { Id = Guid.CreateVersion7(), UserId = account.Id, FirstName = first, LastName = last, CreatedAt = now, UpdatedAt = now };
            db.StaffMembers.Add(created);
            people.Add(created);
        }
        foreach (var profile in profiles.Values.Where(profile => people.All(member => member.ProfessionalId != profile.Id)))
        {
            var (first, last) = SplitName(profile.Name);
            var created = new StaffMember { Id = Guid.CreateVersion7(), ProfessionalId = profile.Id, FirstName = first, LastName = last, CreatedAt = now, UpdatedAt = now };
            db.StaffMembers.Add(created);
            people.Add(created);
        }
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
    }
}

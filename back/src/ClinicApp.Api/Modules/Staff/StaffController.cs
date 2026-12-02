using ClinicApp.Api.Common;
using ClinicApp.Api.Data;
using ClinicApp.Api.Modules.Appointments;
using ClinicApp.Api.Modules.Auth;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace ClinicApp.Api.Modules.Staff;

/// <summary>
/// Ficha del personal: /api/staff (ADM-05). Módulo <c>accesos</c>.
/// <list type="bullet">
/// <item>El directorio junta en una fila a cada persona con su cuenta y su profesional (F6).</item>
/// <item><c>PUT</c> guarda en una transacción los datos personales, las sedes, el perfil profesional y el nombre de la
/// cuenta (F5): si falla una regla, no cambia nada.</item>
/// <item>"Registrar profesional" es <c>POST</c>: crea la persona y su profesional (F7).</item>
/// </list>
/// </summary>
[ApiController]
[Route("api/staff")]
[RequireModule(AccessModules.Accesos)]
public sealed class StaffController(AppDbContext db, ClinicClock clock) : ControllerBase
{
    private const string DuplicateDocument = "Ya existe una persona con ese documento";

    /// <summary>GET /api/staff → todo el personal, por nombre. Sin paginar: son decenas.</summary>
    [HttpGet]
    public async Task<List<StaffMemberDto>> List(CancellationToken cancellationToken) =>
        [.. (await StaffQueries.LoadAsync(db, clock, null, cancellationToken)).OrderBy(member => member.DisplayName, CatalogOrder.Spanish)];

    /// <summary>GET /api/staff/{id}</summary>
    [HttpGet("{id:guid}")]
    public async Task<ActionResult<StaffMemberDto>> Get(Guid id, CancellationToken cancellationToken) =>
        (await StaffQueries.LoadAsync(db, clock, [id], cancellationToken)).SingleOrDefault() is { } member ? member : NotFoundMember();

    /// <summary>POST /api/staff → "Registrar profesional": la persona y su profesional. 201.</summary>
    [HttpPost]
    public async Task<ActionResult<StaffMemberDto>> Create(StaffMemberRequest request, CancellationToken cancellationToken)
    {
        if (request.Professional is null)
        {
            ModelState.AddModelError("professional", "Completa el perfil profesional");
            return this.ValidationError(ModelState);
        }

        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        var now = DateTime.UtcNow;
        var member = new StaffMember { Id = Guid.CreateVersion7(), CreatedAt = now };
        if (await ApplyPersonAsync(member, request, isNew: true, cancellationToken) is { } invalid) return invalid;

        var professional = new Professional { Id = Guid.CreateVersion7(), CreatedAt = now, Name = member.FullName() };
        db.Professionals.Add(professional);
        if (await ApplyProfessionalAsync(professional, request.Professional, [], null, cancellationToken) is { } profileError) return profileError;
        member.ProfessionalId = professional.Id;
        db.StaffMembers.Add(member);
        await ApplyBranchesAsync(member, request.BranchIds ?? [], cancellationToken);
        if (ApplyScope(member, request.Scope, request.BranchIds?.Count ?? 0) is { } scopeError) return scopeError;

        if (await SaveAsync(cancellationToken) is { } conflict) return conflict;
        await transaction.CommitAsync(cancellationToken);

        return StatusCode(StatusCodes.Status201Created, (await StaffQueries.LoadAsync(db, clock, [member.Id], cancellationToken)).Single());
    }

    /// <summary>
    /// PUT /api/staff/{id}: la ficha completa. Con <c>professional</c>, actualiza su profesional o, si no tenía, lo crea
    /// y lo vincula con su cuenta. Responde la persona y <c>futureAppointments</c> si se desactivó su profesional.
    /// </summary>
    [HttpPut("{id:guid}")]
    public async Task<ActionResult<StaffMemberSavedDto>> Update(Guid id, StaffMemberRequest request, CancellationToken cancellationToken)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        var member = await db.StaffMembers.FirstOrDefaultAsync(entry => entry.Id == id, cancellationToken);
        if (member is null) return NotFoundMember();

        var namesChanged = member.FirstName != request.FirstName.Trim() || member.LastName != request.LastName.Trim();
        if (await ApplyPersonAsync(member, request, isNew: false, cancellationToken) is { } invalid) return invalid;

        var user = member.UserId is { } userId ? await db.Users.FirstAsync(entry => entry.Id == userId, cancellationToken) : null;
        var professional = member.ProfessionalId is { } professionalId ? await db.Professionals.FirstAsync(entry => entry.Id == professionalId, cancellationToken) : null;
        var deactivated = false;

        if (request.Professional is { } profile)
        {
            if (professional is null)
            {
                professional = new Professional { Id = Guid.CreateVersion7(), CreatedAt = DateTime.UtcNow, Name = member.FullName() };
                db.Professionals.Add(professional);
                if (await ApplyProfessionalAsync(professional, profile, [], null, cancellationToken) is { } profileError) return profileError;
                member.ProfessionalId = professional.Id;
            }
            else
            {
                var previousIds = await db.ProfessionalSpecialties.Where(link => link.ProfessionalId == professional.Id).Select(link => link.SpecialtyId).ToListAsync(cancellationToken);
                var wasActive = professional.Status == ProfessionalStatuses.Active;
                if (await ApplyProfessionalAsync(professional, profile, previousIds, professional.ProfessionalTypeId, cancellationToken) is { } profileError) return profileError;
                // Active la calcula la base al guardar: se mira el estado.
                deactivated = wasActive && professional.Status != ProfessionalStatuses.Active;
            }
        }

        // F2: con otros nombres, la cuenta y el profesional pasan a mostrarse como "Nombres Apellidos".
        if (namesChanged)
        {
            if (user is not null) user.Name = member.FullName();
            if (professional is not null) professional.Name = member.FullName();
        }

        var branchesChanged = false;
        if (request.BranchIds is { } branchIds)
        {
            if (await CheckBranchesAsync(branchIds, member.Id, cancellationToken) is { } branchError) return branchError;
            branchesChanged = await ApplyBranchesAsync(member, branchIds, cancellationToken);
        }
        var branchCount = request.BranchIds?.Distinct().Count()
            ?? await db.StaffBranchAssignments.CountAsync(link => link.StaffMemberId == member.Id, cancellationToken);
        var scopeChanged = request.Scope is not null && request.Scope != member.Scope;
        if (ApplyScope(member, request.Scope, branchCount) is { } scopeError) return scopeError;

        if (await SaveAsync(cancellationToken) is { } conflict) return conflict;
        // MC-03 D11: con otro alcance, o con otras sedes cuando el alcance es "sus sedes", la sesión de esta clínica
        // se renueva con los nuevos. Guardar la ficha sin cambiarlos no cierra nada.
        var sessionChanged = scopeChanged || (branchesChanged && member.Scope == StaffScopes.Sedes);
        if (sessionChanged && member.UserId is { } account) await db.RevokeClinicSessionsAsync(account, cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        var future = deactivated && professional is not null ? await ProfessionalAppointments.FutureCountAsync(db, clock, professional.Id, cancellationToken) : 0;
        return new StaffMemberSavedDto((await StaffQueries.LoadAsync(db, clock, [id], cancellationToken)).Single(), future);
    }

    /// <summary>Nombres, documento (F3) y teléfono. Devuelve el error, o null.</summary>
    private async Task<ObjectResult?> ApplyPersonAsync(StaffMember member, StaffMemberRequest request, bool isNew, CancellationToken cancellationToken)
    {
        var documentNumber = Validation.Clean(request.DocumentNumber);
        var documentChanged = isNew || member.DocumentType != request.DocumentType || member.DocumentNumber != documentNumber;

        // Como en el front, el documento solo se valida si cambió: un dato viejo no bloquea la ficha.
        if (documentChanged && documentNumber.Length > 0)
        {
            if (EcuadorianCedula.ValidateDocument(request.DocumentType, documentNumber) is { } message)
            {
                ModelState.AddModelError("documentNumber", message);
                return this.ValidationError(ModelState);
            }
            if (await db.StaffMembers.AnyAsync(other => other.Id != member.Id && other.DocumentType == request.DocumentType && other.DocumentNumber == documentNumber, cancellationToken))
            {
                return this.FieldConflict("documentNumber", DuplicateDocument);
            }
        }

        if (isNew && request.BranchIds is { } branchIds && await CheckBranchesAsync(branchIds, null, cancellationToken) is { } branchError) return branchError;

        member.FirstName = request.FirstName.Trim();
        member.LastName = request.LastName.Trim();
        member.DocumentType = request.DocumentType;
        member.DocumentNumber = documentNumber;
        member.Phone = Validation.Clean(request.Phone);
        member.UpdatedAt = DateTime.UtcNow;
        return null;
    }

    /// <summary>Registro, activo, tipo y especialidades (reglas de ADM-04). Devuelve el error, o null.</summary>
    private async Task<ObjectResult?> ApplyProfessionalAsync(
        Professional professional, StaffProfessionalRequest profile, IReadOnlyCollection<Guid> previousIds, Guid? previousType, CancellationToken cancellationToken)
    {
        var wanted = profile.SpecialtyIds.Distinct().ToList();
        if (await ProfessionalSpecialtyRules.CheckAsync(db, wanted, profile.ProfessionalTypeId, previousIds, previousType, cancellationToken) is { } issue)
        {
            if (issue.Conflict) return this.FieldConflict(issue.Field, issue.Message);
            ModelState.AddModelError(issue.Field, issue.Message);
            return this.ValidationError(ModelState);
        }

        professional.RegistrationNumber = Validation.Clean(profile.RegistrationNumber);
        professional.Status = profile.RequestedStatus;
        professional.ProfessionalTypeId = profile.ProfessionalTypeId;
        await ProfessionalSpecialtyRules.ApplyAsync(db, professional, wanted, cancellationToken);
        return null;
    }

    /// <summary>
    /// MC-03: el alcance pedido (o el que tenía). El administrador, siempre toda la clínica (D2); con "sus sedes", al
    /// menos una (D3). 400 en <c>scope</c>, o null.
    /// </summary>
    private ObjectResult? ApplyScope(StaffMember member, string? requested, int branchCount)
    {
        var scope = requested ?? member.Scope;
        if (scope == StaffScopes.Sedes && member.Role == Auth.Roles.Admin)
        {
            ModelState.AddModelError("scope", "El administrador siempre ve toda la clínica");
            return this.ValidationError(ModelState);
        }
        if (scope == StaffScopes.Sedes && branchCount == 0)
        {
            ModelState.AddModelError("scope", "Asigna al menos una sede");
            return this.ValidationError(ModelState);
        }
        member.Scope = scope;
        return null;
    }

    /// <summary>
    /// Las sedes existen (409 en <c>branchIds</c>) y las nuevas para la persona están activas (ADM-07, F4 de ADM-05):
    /// una sede inactiva que ya tenía asignada se conserva.
    /// </summary>
    private async Task<ObjectResult?> CheckBranchesAsync(List<Guid> branchIds, Guid? memberId, CancellationToken cancellationToken)
    {
        var distinct = branchIds.Distinct().ToList();
        var branches = await db.InstitutionBranches.AsNoTracking().Where(branch => distinct.Contains(branch.Id))
            .Select(branch => new { branch.Id, branch.Name, branch.Active }).ToListAsync(cancellationToken);
        if (branches.Count != distinct.Count) return this.FieldConflict("branchIds", "Una de las sedes ya no existe. Actualiza la ficha");

        var assigned = memberId is { } id
            ? await db.StaffBranchAssignments.Where(link => link.StaffMemberId == id).Select(link => link.BranchId).ToListAsync(cancellationToken)
            : [];
        var inactive = branches.FirstOrDefault(branch => !branch.Active && !assigned.Contains(branch.Id));
        return inactive is null ? null : this.FieldConflict("branchIds", string.IsNullOrWhiteSpace(inactive.Name) ? "Una de las sedes está inactiva. Elige una sede activa." : $"La sede «{inactive.Name}» está inactiva. Elige una sede activa.");
    }

    /// <summary>Deja las sedes pedidas. Devuelve si cambiaron.</summary>
    private async Task<bool> ApplyBranchesAsync(StaffMember member, List<Guid> branchIds, CancellationToken cancellationToken)
    {
        var wanted = branchIds.Distinct().ToList();
        var current = await db.StaffBranchAssignments.Where(link => link.StaffMemberId == member.Id).ToListAsync(cancellationToken);
        var removed = current.Where(link => !wanted.Contains(link.BranchId)).ToList();
        var added = wanted.Where(branchId => current.All(link => link.BranchId != branchId))
            .Select(branchId => new StaffBranchAssignment { StaffMemberId = member.Id, BranchId = branchId }).ToList();
        db.StaffBranchAssignments.RemoveRange(removed);
        db.StaffBranchAssignments.AddRange(added);
        return removed.Count > 0 || added.Count > 0;
    }

    /// <summary>Un documento repetido por dos guardados simultáneos responde el mismo 409.</summary>
    private async Task<ObjectResult?> SaveAsync(CancellationToken cancellationToken)
    {
        try
        {
            await db.SaveChangesAsync(cancellationToken);
            return null;
        }
        catch (DbUpdateException exception) when (exception.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation, ConstraintName: StaffMemberConfiguration.DocumentIndex })
        {
            return this.FieldConflict("documentNumber", DuplicateDocument);
        }
    }

    private ObjectResult NotFoundMember() => Problem(statusCode: StatusCodes.Status404NotFound, title: "Persona no encontrada");
}

public static class StaffMemberNames
{
    /// <summary>"Nombres Apellidos".</summary>
    public static string FullName(this StaffMember member) => StaffPeople.FullName(member.FirstName, member.LastName);
}

/// <summary>Arma las filas del directorio (F6).</summary>
public static class StaffQueries
{
    /// <summary>Las personas pedidas (o todas, con null), con su cuenta, su profesional y sus sedes.</summary>
    public static async Task<List<StaffMemberDto>> LoadAsync(AppDbContext db, ClinicClock clock, IReadOnlyCollection<Guid>? ids, CancellationToken cancellationToken)
    {
        var members = await db.StaffMembers.AsNoTracking().Where(member => ids == null || ids.Contains(member.Id)).ToListAsync(cancellationToken);
        var memberIds = members.Select(member => member.Id).ToList();
        var userIds = members.Where(member => member.UserId != null).Select(member => member.UserId!.Value).ToList();
        var professionalIds = members.Where(member => member.ProfessionalId != null).Select(member => member.ProfessionalId!.Value).ToList();

        var users = (await UserProjection.Project(db, db.StaffMembers.AsNoTracking().Where(member => member.UserId != null && userIds.Contains(member.UserId.Value))).ToListAsync(cancellationToken))
            .ToDictionary(user => user.Id);
        var professionals = (await ProfessionalQueries.ListAsync(db, clock, professionalIds, cancellationToken)).ToDictionary(professional => professional.Id);
        var branches = (await db.StaffBranchAssignments.AsNoTracking().Where(link => memberIds.Contains(link.StaffMemberId)).ToListAsync(cancellationToken))
            .ToLookup(link => link.StaffMemberId, link => link.BranchId);

        return [.. members.Select(member =>
        {
            var user = member.UserId is { } userId ? users.GetValueOrDefault(userId) : null;
            var professional = member.ProfessionalId is { } professionalId ? professionals.GetValueOrDefault(professionalId) : null;
            return new StaffMemberDto(
                member.Id, member.FirstName, member.LastName, professional?.Name ?? user?.Name ?? member.FullName(),
                member.DocumentType, member.DocumentNumber, member.Phone, [.. branches[member.Id]], user, professional, member.Scope);
        })];
    }
}

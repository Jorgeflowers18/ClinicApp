using ClinicApp.Api.Common;
using ClinicApp.Api.Data;
using ClinicApp.Api.Modules.Auth;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;

namespace ClinicApp.Api.Modules.Institution;

/// <summary>Perfil de la institución: /api/institution</summary>
[ApiController]
[Route("api/institution")]
public class InstitutionController(AppDbContext db, ClinicClock clock, InstitutionTimeZones timeZones) : ControllerBase
{
    /// <summary>
    /// GET /api/institution/public → { name, logoText, logoImage }, <b>sin sesión</b>, para la pantalla de
    /// inicio de sesión. Nunca devuelve el RUC, el contacto ni las notas.
    /// <para>MC-01 D3: con una sola clínica activa, la de esa clínica. Con varias, todo vacío: antes de entrar no se sabe
    /// a qué clínica va, y el login muestra solo la marca VALO.</para>
    /// </summary>
    [HttpGet("public")]
    [AllowAnonymous]
    [EnableRateLimiting(RateLimits.Public)]
    public async Task<PublicInstitutionDto> GetPublic(CancellationToken cancellationToken)
    {
        var active = await db.Institutions.AsNoTracking().Where(institution => institution.Active).Take(2)
            .Select(institution => new PublicInstitutionDto(institution.Name, institution.Subtitle, institution.LogoText, institution.LogoImage))
            .ToListAsync(cancellationToken);
        return active.Count == 1 ? active[0] : new PublicInstitutionDto("", "", "", null);
    }

    /// <summary>
    /// GET /api/branches/mine → las sedes activas que la sesión puede usar (MC-03): todas con alcance <c>clinica</c>, las
    /// suyas con <c>sedes</c>. Para los selectores del frontend. La principal, primero.
    /// </summary>
    [HttpGet("/api/branches/mine")]
    [AnyAuthenticated]
    public async Task<List<InstitutionBranchDto>> MyBranches(CancellationToken cancellationToken)
    {
        var scope = db.CurrentLimitsBranches ? db.CurrentBranchIds : null;
        var all = await db.InstitutionBranches.AsNoTracking().OrderBy(branch => branch.Position).ToListAsync(cancellationToken);
        return [.. all.Select((branch, index) => InstitutionBranchDto.FromEntity(branch, index + 1))
            .Where(branch => branch.Active && (scope == null || scope.Contains(branch.Id)))
            .OrderByDescending(branch => branch.IsMain)];
    }

    /// <summary>GET /api/institution/profile → el perfil completo con sus sedes. Los tres roles.</summary>
    [HttpGet("profile")]
    [AnyAuthenticated]
    public async Task<InstitutionProfileDto> GetProfile(CancellationToken cancellationToken) =>
        InstitutionProfileDto.FromEntity(await LoadAsync(tracking: false, cancellationToken));

    /// <summary>
    /// PUT /api/institution/profile → reemplaza el perfil completo. Solo admin.
    /// Las sedes con id se actualizan, las que vienen sin id se crean (el servidor les da un UUID v7) y las que
    /// no vienen se borran. Un id que no es de una sede de la clínica da 400 en <c>branches[i].id</c>.
    /// El <c>active</c> de cada sede no cambia aquí (ADM-07, B6): las nuevas quedan activas.
    /// </summary>
    [HttpPut("profile")]
    [RequireModule(AccessModules.PerfilInstitucional, AccessModules.Administracion)]
    [RequestSizeLimit(2 * 1024 * 1024)]
    public async Task<ActionResult<InstitutionProfileDto>> UpdateProfile(InstitutionProfileRequest request, CancellationToken cancellationToken)
    {
        var profile = await LoadAsync(tracking: true, cancellationToken);

        // MC-01 D5: la zona horaria es de cada clínica. Sin enviarla, se conserva.
        if (request.TimeZone is { } timeZone && timeZone.Trim() != profile.TimeZone)
        {
            if (!InstitutionProvisioning.IsValidTimeZone(timeZone.Trim()))
            {
                ModelState.AddModelError("timeZone", "Zona horaria no válida");
                return this.ValidationError(ModelState);
            }
            profile.TimeZone = timeZone.Trim();
        }

        profile.Name = request.Name.Trim();
        profile.Subtitle = Validation.Clean(request.Subtitle);
        profile.LegalName = Validation.Clean(request.LegalName);
        profile.Ruc = Validation.Clean(request.Ruc);
        profile.Phone = Validation.Clean(request.Phone);
        profile.Email = Validation.Clean(request.Email).ToLowerInvariant();
        profile.Address = Validation.Clean(request.Address);
        profile.Website = Validation.Clean(request.Website);
        profile.LogoText = Validation.Clean(request.LogoText);
        profile.LogoImage = string.IsNullOrWhiteSpace(request.LogoImage) ? null : request.LogoImage;
        profile.Notes = Validation.Clean(request.Notes);
        profile.Hours = Validation.Clean(request.Hours);
        profile.UpdatedAt = clock.UtcNow;
        profile.UpdatedByUserId = User.GetUserId();

        // ADM-05 y ADM-07 (B4): una sede con personal asignado no se borra (la llave foránea lo impediría con un 500).
        // Se desactiva. La sede quitada no viene en la lista, así que el error va en "branches" y la nombra.
        var kept = request.Branches.Select(branch => Guid.TryParse(branch.Id?.Trim(), out var id) ? id : Guid.Empty).ToHashSet();
        var removed = profile.Branches.Where(branch => !kept.Contains(branch.Id)).Select(branch => branch.Id).ToList();
        if (removed.Count > 0)
        {
            var staffed = await db.StaffBranchAssignments.Where(link => removed.Contains(link.BranchId)).Select(link => link.BranchId).FirstOrDefaultAsync(cancellationToken);
            if (staffed != Guid.Empty)
            {
                return this.FieldConflict("branches", $"La sede «{LabelOf(profile, staffed)}» tiene personal asignado. Desactívala para conservar su historial.");
            }

            // MC-02 D3: tampoco con consultorios, citas, stock, órdenes, ciclos, atenciones o cobros.
            if (await BranchWithDataAsync(removed, cancellationToken) is { } used)
            {
                return this.FieldConflict("branches", $"La sede «{LabelOf(profile, used)}» tiene consultorios, citas, stock u otros registros. Desactívala para conservar su historial.");
            }
            // Las filas de stock en cero no son historia: se borran con la sede.
            await db.InventoryStocks.Where(stock => removed.Contains(stock.BranchId) && stock.Stock == 0).ExecuteDeleteAsync(cancellationToken);
        }
        var previousBranches = profile.Branches.Select(branch => branch.Id).ToHashSet();

        // ADM-07 (B2): una sede inactiva no puede ser la principal.
        for (var index = 0; index < request.Branches.Count; index++)
        {
            if (request.Branches[index].IsMain && Guid.TryParse(request.Branches[index].Id?.Trim(), out var mainId)
                && profile.Branches.FirstOrDefault(branch => branch.Id == mainId) is { Active: false })
            {
                return this.FieldConflict($"branches[{index}].isMain", InactiveCannotBeMain);
            }
        }

        if (SyncBranches(profile, request.Branches) is { } unknown)
        {
            ModelState.AddModelError($"branches[{unknown}].id", "La sede no existe");
            return ValidationProblem(ModelState);
        }

        // En dos pasos: primero se guardan todas sin "principal" y después se marca la principal. Así el índice
        // único "una sola principal" no choca cuando la principal pasa de una sede a otra.
        var mains = profile.Branches.Where(branch => branch.IsMain).ToList();
        mains.ForEach(branch => branch.IsMain = false);

        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        await db.SaveChangesAsync(cancellationToken);
        mains.ForEach(branch => branch.IsMain = true);
        await db.SaveChangesAsync(cancellationToken);

        // MC-02: cada sede nueva recibe una fila de stock por insumo, con el mínimo por defecto.
        var added = profile.Branches.Where(branch => !previousBranches.Contains(branch.Id)).Select(branch => branch.Id).ToList();
        if (added.Count > 0)
        {
            var items = await db.InventoryItems.AsNoTracking().Select(item => new { item.Id, item.MinStock }).ToListAsync(cancellationToken);
            db.InventoryStocks.AddRange(added.SelectMany(branchId => items.Select(item =>
                new Inventory.InventoryStock { ItemId = item.Id, BranchId = branchId, MinStock = item.MinStock, UpdatedAt = DateTime.UtcNow })));
            await db.SaveChangesAsync(cancellationToken);
        }
        await transaction.CommitAsync(cancellationToken);
        timeZones.Invalidate(profile.Id);

        return InstitutionProfileDto.FromEntity(profile);
    }

    /// <summary>
    /// PATCH /api/institution/branches/{id}/status → { active }: activa o desactiva una sede (ADM-07, B6), sin reenviar
    /// el perfil. Desactivarla conserva su personal y su historial; solo deja de ofrecerse para asignaciones nuevas.
    /// La principal no se desactiva (409, B2): primero hay que marcar otra.
    /// </summary>
    [HttpPatch("branches/{id:guid}/status")]
    [RequireModule(AccessModules.Administracion)]
    public async Task<ActionResult<InstitutionBranchDto>> SetBranchStatus(Guid id, BranchStatusRequest request, CancellationToken cancellationToken)
    {
        var profile = await LoadAsync(tracking: true, cancellationToken);
        var branch = profile.Branches.FirstOrDefault(entry => entry.Id == id);
        if (branch is null) return Problem(statusCode: StatusCodes.Status404NotFound, title: "Sede no encontrada");

        var active = request.Active!.Value;
        if (!active && branch.IsMain) return this.FieldConflict("active", MainCannotBeDeactivated);

        if (branch.Active != active)
        {
            branch.Active = active;
            profile.UpdatedAt = clock.UtcNow;
            profile.UpdatedByUserId = User.GetUserId();
            try
            {
                await db.SaveChangesAsync(cancellationToken);
            }
            catch (DbUpdateException exception) when (exception.InnerException is Npgsql.PostgresException { ConstraintName: "ck_institution_branches_main_active" })
            {
                // Otro admin la marcó como principal mientras tanto.
                return this.FieldConflict("active", MainCannotBeDeactivated);
            }
        }
        return InstitutionBranchDto.FromEntity(branch, NumberOf(profile, branch.Id));
    }

    public const string MainCannotBeDeactivated = "Establece otra sede como principal antes de desactivarla.";
    public const string InactiveCannotBeMain = "Activa la sede antes de establecerla como principal.";

    /// <summary>El lugar de la sede en la lista (1, 2, 3…), que da el "Sede N" de las que no tienen nombre.</summary>
    private static int NumberOf(InstitutionProfile profile, Guid branchId) =>
        profile.Branches.OrderBy(branch => branch.Position).Select(branch => branch.Id).ToList().IndexOf(branchId) + 1;

    private static string LabelOf(InstitutionProfile profile, Guid branchId) =>
        InstitutionBranchDto.LabelFor(profile.Branches.Single(branch => branch.Id == branchId), NumberOf(profile, branchId));

    /// <summary>
    /// Sincroniza las sedes con la lista recibida. Devuelve el índice de la primera sede cuyo id no es de una sede
    /// de la clínica, o null si todas son válidas (en ese caso no se cambia nada).
    /// </summary>
    private int? SyncBranches(InstitutionProfile profile, List<InstitutionBranchRequest> requested)
    {
        // La validación del request ya garantiza que cada id es vacío o un UUID, sin repetidos.
        var ids = requested.Select(branch => Guid.TryParse(branch.Id?.Trim(), out var id) ? id : (Guid?)null).ToList();
        for (var index = 0; index < ids.Count; index++)
            if (ids[index] is { } id && profile.Branches.All(branch => branch.Id != id)) return index;

        foreach (var removed in profile.Branches.Where(branch => !ids.Contains(branch.Id)).ToList())
            profile.Branches.Remove(removed);

        for (var index = 0; index < requested.Count; index++)
        {
            var request = requested[index];
            var branch = ids[index] is { } id ? profile.Branches.Single(entry => entry.Id == id) : null;
            if (branch is null)
            {
                // db.Add y no solo profile.Branches.Add: con el id ya puesto, EF la tomaría por una fila existente.
                branch = new InstitutionBranch { Id = Guid.CreateVersion7(), InstitutionId = profile.Id };
                db.InstitutionBranches.Add(branch);
            }
            branch.Position = index;
            branch.Name = Validation.Clean(request.Name);
            branch.Address = Validation.Clean(request.Address);
            branch.Phone = Validation.Clean(request.Phone);
            branch.Hours = Validation.Clean(request.Hours);
            branch.IsMain = request.IsMain;
        }
        return null;
    }

    /// <summary>La primera de esas sedes que ya tiene registros propios (MC-02 D3), o null.</summary>
    private async Task<Guid?> BranchWithDataAsync(IReadOnlyCollection<Guid> branchIds, CancellationToken cancellationToken)
    {
        IQueryable<Guid>[] uses =
        [
            db.Rooms.Where(row => branchIds.Contains(row.BranchId)).Select(row => row.BranchId),
            db.Appointments.Where(row => branchIds.Contains(row.BranchId)).Select(row => row.BranchId),
            db.ScheduleBlocks.Where(row => row.BranchId != null && branchIds.Contains(row.BranchId.Value)).Select(row => row.BranchId!.Value),
            db.StockLots.Where(row => branchIds.Contains(row.BranchId)).Select(row => row.BranchId),
            db.StockMovements.Where(row => branchIds.Contains(row.BranchId)).Select(row => row.BranchId),
            db.InventoryStocks.Where(row => branchIds.Contains(row.BranchId) && row.Stock != 0).Select(row => row.BranchId),
            db.PurchaseOrders.Where(row => branchIds.Contains(row.BranchId)).Select(row => row.BranchId),
            db.SterilizationCycles.Where(row => branchIds.Contains(row.BranchId)).Select(row => row.BranchId),
            db.ClinicalEncounters.Where(row => branchIds.Contains(row.BranchId)).Select(row => row.BranchId),
            db.TreatmentAssignments.Where(row => branchIds.Contains(row.BranchId)).Select(row => row.BranchId),
            db.FinancialPayments.Where(row => branchIds.Contains(row.BranchId)).Select(row => row.BranchId),
        ];
        foreach (var use in uses)
        {
            var found = await use.Select(id => (Guid?)id).FirstOrDefaultAsync(cancellationToken);
            if (found is not null) return found;
        }
        return null;
    }

    /// <summary>El perfil de la clínica de la sesión (MC-01), con sus sedes.</summary>
    private async Task<InstitutionProfile> LoadAsync(bool tracking, CancellationToken cancellationToken)
    {
        var query = db.Institutions.Include(profile => profile.Branches).AsQueryable();
        if (!tracking) query = query.AsNoTracking();
        return await query.FirstOrDefaultAsync(profile => profile.Id == db.CurrentInstitutionId, cancellationToken)
            ?? throw new InvalidOperationException("La sesión no tiene una clínica.");
    }
}

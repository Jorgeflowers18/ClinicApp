using ClinicApp.Api.Common;
using ClinicApp.Api.Modules.Institution;
using ClinicApp.Api.Data;
using ClinicApp.Api.Modules.Auth;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace ClinicApp.Api.Modules.Inventory;

/// <summary>
/// Insumos, sus movimientos y sus lotes: /api/inventory/items
///
/// Permisos: la lista, el detalle, los movimientos y los lotes piden el módulo de inventario (MC-03: el médico no lo
/// tiene); los formularios de tratamientos y de la historia usan <c>/options</c>. Las escrituras piden además el rol base
/// admin, recepción o inventario (Roles.GestionInventario).
/// </summary>
[ApiController]
[Route("api/inventory/items")]
public class InventoryItemsController(AppDbContext db, StockService stock) : ControllerBase
{
    /// <summary>GET /api/inventory/items?page=1&amp;pageSize=10&amp;search=guantes</summary>
    [HttpGet]
    [RequireModule(AccessModules.Inventario)] // MC-03: el médico no ve el inventario (los formularios usan /options)
    public async Task<ActionResult<PagedResult<InventoryItemDto>>> List([FromQuery] PageQuery query, [FromQuery] Guid? branchId, CancellationToken cancellationToken)
    {
        var (branch, branchError) = await db.FilterAsync(this, branchId, cancellationToken);
        if (branchError is not null) return branchError;
        var items = db.InventoryItems.AsNoTracking();

        if (!string.IsNullOrWhiteSpace(query.Search))
        {
            // Igual que el mock: busca en nombre, categoría y proveedor.
            var pattern = $"%{query.Search.Trim()}%";
            items = items.Where(item =>
                EF.Functions.ILike(item.Name, pattern)
                || EF.Functions.ILike(item.Category, pattern)
                || (item.Supplier != null && EF.Functions.ILike(item.Supplier, pattern)));
        }

        var page = await items.OrderBy(item => item.Name).ThenBy(item => item.Id).ToPagedResultAsync(query, cancellationToken);
        var stocks = await InventoryBranches.LoadAsync(db, page.Items.Select(item => item.Id).ToList(), cancellationToken);

        return new PagedResult<InventoryItemDto>(
            page.Items.Select(item => InventoryItemDto.FromEntity(item, stocks.GetValueOrDefault(item.Id), branch, db.CurrentLimitsBranches)).ToList(),
            page.Page, page.PageSize, page.TotalItems, page.TotalPages);
    }

    /// <summary>
    /// GET /api/inventory/items/options → todos los insumos, sin paginar y por nombre, con solo
    /// <c>{ id, name, unit, kind }</c>: una sola petición para los selectores en vez de juntar páginas de 100.
    /// </summary>
    [HttpGet("options")]
    [RequireModule(AccessModules.Inventario, AccessModules.Tratamientos, AccessModules.HistoriaClinica)]
    public async Task<List<InventoryItemOptionDto>> Options(CancellationToken cancellationToken) =>
        await db.InventoryItems.AsNoTracking()
            .OrderBy(item => item.Name).ThenBy(item => item.Id)
            .Select(item => new InventoryItemOptionDto(item.Id, item.Name, item.Unit, item.Kind))
            .ToListAsync(cancellationToken);

    /// <summary>GET /api/inventory/items/{id}</summary>
    [HttpGet("{id:guid}")]
    [RequireModule(AccessModules.Inventario)]
    public async Task<ActionResult<InventoryItemDto>> Get(Guid id, [FromQuery] Guid? branchId, CancellationToken cancellationToken)
    {
        var (branch, branchError) = await db.FilterAsync(this, branchId, cancellationToken);
        if (branchError is not null) return branchError;
        var item = await db.InventoryItems.AsNoTracking().FirstOrDefaultAsync(entry => entry.Id == id, cancellationToken);
        if (item is null) return ItemNotFound();

        return await ToDtoAsync(item, branch, cancellationToken);
    }

    /// <summary>POST /api/inventory/items → 201. El insumo nace con stock 0.</summary>
    [HttpPost]
    [RequireModule(AccessModules.Inventario)]
    [Authorize(Roles = Roles.GestionInventario)]
    public async Task<ActionResult<InventoryItemDto>> Create(InventoryItemRequest request, CancellationToken cancellationToken)
    {
        var item = new InventoryItem { Id = Guid.CreateVersion7(), Stock = 0, CreatedAt = DateTime.UtcNow };
        request.ApplyTo(item);

        db.InventoryItems.Add(item);
        // MC-02: una fila de stock en cada sede, con el mínimo por defecto.
        foreach (var branchId in await db.InstitutionBranches.Select(branch => branch.Id).ToListAsync(cancellationToken))
        {
            db.InventoryStocks.Add(new InventoryStock { ItemId = item.Id, BranchId = branchId, MinStock = item.MinStock, UpdatedAt = DateTime.UtcNow });
        }
        await db.SaveChangesAsync(cancellationToken);

        return CreatedAtAction(nameof(Get), new { id = item.Id }, await ToDtoAsync(item, null, cancellationToken));
    }

    /// <summary>
    /// PUT /api/inventory/items/{id}. No toca el stock: EF Core solo actualiza las columnas que cambiaron,
    /// así que una salida que ocurra al mismo tiempo no se pierde.
    /// </summary>
    [HttpPut("{id:guid}")]
    [RequireModule(AccessModules.Inventario)]
    [Authorize(Roles = Roles.GestionInventario)]
    public async Task<ActionResult<InventoryItemDto>> Update(Guid id, InventoryItemRequest request, CancellationToken cancellationToken)
    {
        var item = await db.InventoryItems.FirstOrDefaultAsync(entry => entry.Id == id, cancellationToken);
        if (item is null) return ItemNotFound();

        var previousMin = item.MinStock;
        request.ApplyTo(item);
        await db.SaveChangesAsync(cancellationToken);
        // MC-02: el mínimo por defecto se aplica a todas las sedes; el de una sede se cambia con su endpoint.
        if (item.MinStock != previousMin)
        {
            await db.InventoryStocks.Where(stock => stock.ItemId == id)
                .ExecuteUpdateAsync(setters => setters.SetProperty(stock => stock.MinStock, item.MinStock), cancellationToken);
        }

        return await ToDtoAsync(item, null, cancellationToken);
    }

    /// <summary>
    /// PUT /api/inventory/items/{id}/branches/{branchId} → el mínimo del insumo en esa sede (MC-02 D9). Devuelve el
    /// insumo.
    /// </summary>
    [HttpPut("{id:guid}/branches/{branchId:guid}")]
    [RequireModule(AccessModules.Inventario)]
    [Authorize(Roles = Roles.GestionInventario)]
    public async Task<ActionResult<InventoryItemDto>> UpdateBranchMinimum(Guid id, Guid branchId, BranchMinStockRequest request, CancellationToken cancellationToken)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        var item = await stock.LockItemAsync(id, cancellationToken);
        if (item is null) return ItemNotFound();
        if (!await db.InstitutionBranches.AnyAsync(branch => branch.Id == branchId, cancellationToken))
        {
            return Problem(statusCode: StatusCodes.Status404NotFound, title: BranchRules.NotFound);
        }

        var row = await stock.StockAtAsync(item, branchId, cancellationToken);
        row.MinStock = request.MinStock;
        row.UpdatedAt = DateTime.UtcNow;
        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        return await ToDtoAsync(item, null, cancellationToken);
    }

    /// <summary>
    /// DELETE /api/inventory/items/{id} → 204.
    /// 409 si el insumo tiene historia (movimientos, órdenes, ciclos o tratamientos): borrarlo perdería el historial.
    /// </summary>
    [HttpDelete("{id:guid}")]
    [RequireModule(AccessModules.Inventario)]
    [Authorize(Roles = Roles.GestionInventario)]
    public async Task<IActionResult> Delete(Guid id, CancellationToken cancellationToken)
    {
        // Bloqueo: nadie registra un movimiento de este insumo mientras se decide si se puede borrar.
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        var item = await stock.LockItemAsync(id, cancellationToken);
        if (item is null) return ItemNotFound();

        var inUse =
            await db.StockMovements.AnyAsync(movement => movement.ItemId == id, cancellationToken)
            || await db.StockLots.AnyAsync(lot => lot.ItemId == id, cancellationToken)
            || await db.PurchaseOrderLines.AnyAsync(line => line.ItemId == id, cancellationToken)
            || await db.SterilizationCycleItems.AnyAsync(cycleItem => cycleItem.ItemId == id, cancellationToken)
            || await db.TreatmentConsumptions.AnyAsync(consumption => consumption.ItemId == id, cancellationToken);

        if (inUse)
        {
            return Problem(
                statusCode: StatusCodes.Status409Conflict,
                title: "No se puede eliminar: el insumo tiene movimientos o está en uso",
                detail: "El insumo aparece en movimientos de stock, órdenes de compra, ciclos de esterilización o tratamientos.");
        }

        db.InventoryItems.Remove(item);
        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        return NoContent();
    }

    /// <summary>GET /api/inventory/items/{id}/movements → del más reciente al más antiguo.</summary>
    [HttpGet("{id:guid}/movements")]
    [RequireModule(AccessModules.Inventario)]
    public async Task<ActionResult<List<StockMovementDto>>> ListMovements(Guid id, [FromQuery] Guid? branchId, CancellationToken cancellationToken)
    {
        var (branch, branchError) = await db.FilterAsync(this, branchId, cancellationToken);
        if (branchError is not null) return branchError;
        if (!await db.InventoryItems.AnyAsync(item => item.Id == id, cancellationToken)) return ItemNotFound();

        var movements = await db.StockMovements.AsNoTracking()
            .Where(movement => movement.ItemId == id && (branch == null || movement.BranchId == branch))
            .OrderByDescending(movement => movement.CreatedAt)
            .ThenByDescending(movement => movement.Id) // UUID v7: crece con el tiempo
            .ToListAsync(cancellationToken);

        return movements.Select(StockMovementDto.FromEntity).ToList();
    }

    /// <summary>
    /// POST /api/inventory/items/{id}/movements → 201 con el movimiento.
    /// Entrada: crea un lote. Salida: descuenta por FEFO; si abarca varios lotes crea un movimiento
    /// por lote y devuelve el primero (el frontend vuelve a pedir la lista después).
    /// </summary>
    [HttpPost("{id:guid}/movements")]
    [RequireModule(AccessModules.Inventario)]
    [Authorize(Roles = Roles.GestionInventario)]
    public async Task<ActionResult<StockMovementDto>> RegisterMovement(Guid id, MovementRequest request, CancellationToken cancellationToken)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        var item = await stock.LockItemAsync(id, cancellationToken);
        if (item is null) return ItemNotFound();
        var branch = await db.ResolveAsync(this, request.BranchId, cancellationToken);
        if (branch.Error is not null) return branch.Error;

        var info = new MovementInfo(request.Reason.Trim(), User.GetUserId());
        StockMovement movement;

        if (request.Type == MovementTypes.Entrada)
        {
            movement = await stock.AddEntryAsync(item, branch.BranchId, request.Quantity, Validation.ParseDate(request.ExpirationDate), info, cancellationToken);
        }
        else
        {
            // Salida manual: estricta, con el stock de esa sede (MC-02). Con el insumo bloqueado, es el valor real.
            var available = (await stock.StockAtAsync(item, branch.BranchId, cancellationToken)).Stock;
            if (request.Quantity > available)
            {
                ModelState.AddModelError("quantity", $"No puede superar el stock disponible ({available})");
                return this.ValidationError(ModelState, $"Stock insuficiente. Disponible: {available}");
            }

            var movements = await stock.ConsumeAsync(item, branch.BranchId, request.Quantity, info, cancellationToken);
            movement = movements[0];
        }

        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        return StatusCode(StatusCodes.Status201Created, StockMovementDto.FromEntity(movement));
    }

    /// <summary>GET /api/inventory/items/{id}/lots → en orden FEFO (el próximo a salir primero).</summary>
    [HttpGet("{id:guid}/lots")]
    [RequireModule(AccessModules.Inventario)]
    public async Task<ActionResult<List<StockLotDto>>> ListLots(Guid id, [FromQuery] Guid? branchId, CancellationToken cancellationToken)
    {
        var (branch, branchError) = await db.FilterAsync(this, branchId, cancellationToken);
        if (branchError is not null) return branchError;
        if (!await db.InventoryItems.AnyAsync(item => item.Id == id, cancellationToken)) return ItemNotFound();

        var lots = await db.StockLots.AsNoTracking()
            .Where(lot => lot.ItemId == id && (branch == null || lot.BranchId == branch))
            .OrderByFefo()
            .ToListAsync(cancellationToken);

        return lots.Select(StockLotDto.FromEntity).ToList();
    }

    private async Task<InventoryItemDto> ToDtoAsync(InventoryItem item, Guid? branchId, CancellationToken cancellationToken) =>
        InventoryItemDto.FromEntity(item, (await InventoryBranches.LoadAsync(db, [item.Id], cancellationToken)).GetValueOrDefault(item.Id), branchId, db.CurrentLimitsBranches);

    private ObjectResult ItemNotFound() =>
        Problem(statusCode: StatusCodes.Status404NotFound, title: "Insumo no encontrado");
}

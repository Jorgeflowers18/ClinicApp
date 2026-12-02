using ClinicApp.Api.Data;
using Microsoft.EntityFrameworkCore;

namespace ClinicApp.Api.Modules.Inventory;

/// <summary>El stock de cada insumo en cada sede (MC-02 D10), para las respuestas.</summary>
public static class InventoryBranches
{
    /// <summary>Por insumo: el stock y el mínimo en cada sede de la clínica, en el orden de las sedes.</summary>
    public static async Task<Dictionary<Guid, List<InventoryBranchStockDto>>> LoadAsync(
        AppDbContext db, IReadOnlyCollection<Guid> itemIds, CancellationToken cancellationToken)
    {
        if (itemIds.Count == 0) return [];

        var branches = await db.InstitutionBranches.AsNoTracking().OrderBy(branch => branch.Position)
            .Select(branch => new { branch.Id, branch.Name, branch.Position }).ToListAsync(cancellationToken);
        var labels = branches.Select((branch, index) => (branch.Id, Label: branch.Name.Length > 0 ? branch.Name : $"Sede {index + 1}"))
            .ToDictionary(branch => branch.Id, branch => branch.Label);
        var rows = await db.InventoryStocks.AsNoTracking().Where(stock => itemIds.Contains(stock.ItemId)).ToListAsync(cancellationToken);

        return rows
            .Where(row => labels.ContainsKey(row.BranchId))
            .GroupBy(row => row.ItemId)
            .ToDictionary(
                group => group.Key,
                group => group.OrderBy(row => branches.FindIndex(branch => branch.Id == row.BranchId))
                    .Select(row => new InventoryBranchStockDto(row.BranchId, labels[row.BranchId], row.Stock, row.MinStock, row.Stock <= row.MinStock))
                    .ToList());
    }
}

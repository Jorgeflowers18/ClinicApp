using ClinicApp.Api.Common.Tenancy;
using ClinicApp.Api.Modules.Institution;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ClinicApp.Api.Modules.Inventory;

/// <summary>
/// El stock de un insumo en una sede (MC-02 D8). Tabla <c>inventory_stock</c>. Solo lo cambia <see cref="StockService"/>:
/// es la suma de los lotes del insumo en esa sede. <see cref="InventoryItem.Stock"/> es la suma de todas las sedes.
/// </summary>
public class InventoryStock : ITenantEntity, IBranchEntity
{
    public Guid InstitutionId { get; set; }
    public Guid ItemId { get; set; }
    public Guid BranchId { get; set; }

    public int Stock { get; set; }

    /// <summary>El mínimo en esta sede (MC-02 D9): con <c>Stock &lt;= MinStock</c>, el insumo está crítico en ella.</summary>
    public int MinStock { get; set; }

    public DateTime UpdatedAt { get; set; }
}

public class InventoryStockConfiguration : IEntityTypeConfiguration<InventoryStock>
{
    public void Configure(EntityTypeBuilder<InventoryStock> builder)
    {
        builder.ToTable("inventory_stock", table =>
        {
            table.HasCheckConstraint("ck_inventory_stock_stock", "stock >= 0");
            table.HasCheckConstraint("ck_inventory_stock_min_stock", "min_stock >= 0");
        });
        builder.HasKey(stock => new { stock.ItemId, stock.BranchId });
        builder.HasOne<InventoryItem>().WithMany().HasForeignKey(stock => stock.ItemId).OnDelete(DeleteBehavior.Cascade);
        builder.HasOne<InstitutionBranch>().WithMany().HasForeignKey(stock => stock.BranchId).OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(stock => stock.BranchId);
    }
}

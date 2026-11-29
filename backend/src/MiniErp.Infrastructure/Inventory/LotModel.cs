using Microsoft.EntityFrameworkCore;
using MiniErp.Domain.Catalog;
using MiniErp.Domain.Inventory;

namespace MiniErp.Infrastructure.Inventory;

internal static class LotModel
{
    public static void Configure(ModelBuilder model)
    {
        model.Entity<LotTracking>(row =>
        {
            row.ToTable("LotTracking", "inventory");
            row.HasKey(x => x.ProductId);
            row.HasOne<Product>().WithMany().HasForeignKey(x => x.ProductId).OnDelete(DeleteBehavior.Restrict);
        });
        model.Entity<InventoryLot>(row =>
        {
            row.ToTable("Lots", "inventory", table =>
            {
                table.HasCheckConstraint("CK_Lots_Dates", "[ManufactureDate] IS NULL OR [ExpiryDate] IS NULL OR [ManufactureDate]<=[ExpiryDate]");
                table.HasCheckConstraint("CK_Lots_Code", "DATALENGTH([Code]) BETWEEN 1 AND 64 AND [Code] COLLATE Latin1_General_100_BIN2 NOT LIKE '%[^A-Z0-9._/-]%' AND DATALENGTH([Code])=LEN([Code])");
            });
            row.HasAlternateKey(x => new { x.ProductId, x.Id });
            row.HasIndex(x => new { x.ProductId, x.Code }).IsUnique();
            row.Property(x => x.Code).HasMaxLength(64).IsUnicode(false).UseCollation("Latin1_General_100_BIN2");
            row.HasOne<LotTracking>().WithMany().HasForeignKey(x => x.ProductId).OnDelete(DeleteBehavior.Restrict);
        });
        model.Entity<LotBalance>(row =>
        {
            row.ToTable("LotBalances", "inventory", table => table.HasCheckConstraint("CK_LotBalances_Quantity", "[OnHand] BETWEEN 0 AND 999999999999"));
            row.HasKey(x => new { x.WarehouseId, x.ProductId, x.LotId });
            row.Property(x => x.OnHand).HasPrecision(19, 4);
            row.Property(x => x.Version).IsRowVersion();
            row.HasOne(x => x.Lot).WithMany().HasForeignKey(x => new { x.ProductId, Id = x.LotId })
                .HasPrincipalKey(x => new { x.ProductId, x.Id }).OnDelete(DeleteBehavior.Restrict);
            row.HasOne<StockBalance>().WithMany().HasForeignKey(x => new { x.WarehouseId, x.ProductId }).OnDelete(DeleteBehavior.Restrict);
        });
        model.Entity<StockLotAllocation>(row =>
        {
            row.ToTable("StockLotAllocations", "inventory", table =>
            {
                table.HasCheckConstraint("CK_StockLotAllocations_Quantity", "[Quantity] BETWEEN 0 AND 999999999999");
                table.HasCheckConstraint("CK_StockLotAllocations_Dates", "[ManufactureDate] IS NULL OR [ExpiryDate] IS NULL OR [ManufactureDate]<=[ExpiryDate]");
            });
            row.HasKey(x => new { x.DocumentId, x.ProductId, x.LotCode });
            row.Property(x => x.LotCode).HasMaxLength(64).IsUnicode(false).UseCollation("Latin1_General_100_BIN2");
            row.Property(x => x.Quantity).HasPrecision(19, 4);
            row.HasOne<StockLine>().WithMany().HasForeignKey(x => new { x.DocumentId, x.ProductId }).OnDelete(DeleteBehavior.Restrict);
        });
        model.Entity<LotMovement>(row =>
        {
            row.ToTable("LotMovements", "inventory", table => table.HasCheckConstraint("CK_LotMovements_Quantity",
                "[QuantityDelta]<>0 AND [QuantityDelta] BETWEEN -999999999999 AND 999999999999 AND [BalanceAfter] BETWEEN 0 AND 999999999999"));
            row.HasIndex(x => new { x.DocumentId, x.WarehouseId, x.LotId }).IsUnique();
            row.HasIndex(x => new { x.WarehouseId, x.ProductId, x.Id });
            row.HasIndex(x => new { x.LotId, x.Id });
            row.Property(x => x.QuantityDelta).HasPrecision(19, 4);
            row.Property(x => x.BalanceAfter).HasPrecision(19, 4);
            row.HasOne<StockLine>().WithMany().HasForeignKey(x => new { x.DocumentId, x.ProductId }).OnDelete(DeleteBehavior.Restrict);
            row.HasOne<LotBalance>().WithMany().HasForeignKey(x => new { x.WarehouseId, x.ProductId, x.LotId }).OnDelete(DeleteBehavior.Restrict);
        });
    }
}

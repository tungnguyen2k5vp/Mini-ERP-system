using Microsoft.EntityFrameworkCore;
using MiniErp.Domain.Catalog;
using MiniErp.Domain.Inventory;
using MiniErp.Domain.Orders;

namespace MiniErp.Infrastructure.Inventory;

internal static class PlanningModel
{
    public static void Configure(ModelBuilder model)
    {
        model.Entity<InventoryPolicy>(policy =>
        {
            policy.ToTable("Policies", "inventory", table =>
            {
                table.HasCheckConstraint("CK_InventoryPolicies_Types", "[WarehouseKind]=3 AND [SupplierKind]=2");
                table.HasCheckConstraint("CK_InventoryPolicies_Thresholds", "[Minimum]>=0 AND [Minimum]<=[ReorderPoint] AND [Safety]>=0 AND [Safety]<=[ReorderPoint] AND [ReorderPoint]<=[Target] AND [Target]<=[Maximum] AND [Maximum]<=999999999999");
                table.HasCheckConstraint("CK_InventoryPolicies_Replenishment", "[LeadDays] BETWEEN 0 AND 365 AND [PurchaseMultiple]>0 AND [MinimumOrderQuantity]>0 AND [MinimumOrderQuantity] + (([PurchaseMultiple]-[MinimumOrderQuantity]%NULLIF([PurchaseMultiple],0))%NULLIF([PurchaseMultiple],0)) <= [Maximum]");
            });
            policy.HasKey(x => new { x.WarehouseId, x.ProductId });
            policy.Property(x => x.Version).IsRowVersion();
            foreach (var quantity in new[] { nameof(InventoryPolicy.Minimum), nameof(InventoryPolicy.Maximum), nameof(InventoryPolicy.Safety),
                nameof(InventoryPolicy.ReorderPoint), nameof(InventoryPolicy.Target), nameof(InventoryPolicy.MinimumOrderQuantity), nameof(InventoryPolicy.PurchaseMultiple) })
                policy.Property(quantity).HasPrecision(19, 4);
            policy.HasOne<Product>().WithMany().HasForeignKey(x => x.ProductId).OnDelete(DeleteBehavior.Restrict);
            policy.HasOne<CatalogLookup>().WithMany().HasForeignKey(x => new { Kind = x.WarehouseKind, Id = x.WarehouseId })
                .HasPrincipalKey(x => new { x.Kind, x.Id }).OnDelete(DeleteBehavior.Restrict);
            policy.HasOne<BusinessPartner>().WithMany().HasForeignKey(x => new { Kind = x.SupplierKind, Id = x.PreferredSupplierId })
                .HasPrincipalKey(x => new { x.Kind, x.Id }).OnDelete(DeleteBehavior.Restrict);
        });

        model.Entity<PlanningBatch>(batch =>
        {
            batch.ToTable("PlanningBatches", "inventory");
            batch.HasKey(x => x.RequestId);
            batch.Property(x => x.RequestId).ValueGeneratedNever();
            batch.Property(x => x.PayloadHash).HasMaxLength(64).IsUnicode(false).IsFixedLength();
        });
        model.Entity<PlanningBatchOrder>(order =>
        {
            order.ToTable("PlanningBatchOrders", "inventory");
            order.HasKey(x => x.OrderId);
            order.Property(x => x.OrderId).ValueGeneratedNever();
            order.HasOne<PlanningBatch>().WithMany().HasForeignKey(x => x.RequestId).OnDelete(DeleteBehavior.Restrict);
            order.HasOne<TradeOrder>().WithMany().HasForeignKey(x => x.OrderId).OnDelete(DeleteBehavior.Restrict);
        });
        model.Entity<PlanningBatchItem>(item =>
        {
            item.ToTable("PlanningBatchItems", "inventory", table => table.HasCheckConstraint("CK_PlanningBatchItems_Values",
                "[Quantity]>0 AND [Quantity]<=999999999999 AND [SupplierKind]=2"));
            item.HasKey(x => new { x.OrderId, x.ProductId });
            item.Property(x => x.Quantity).HasPrecision(19, 4);
            item.Property(x => x.PolicyVersion).HasMaxLength(8).IsFixedLength();
            item.HasOne<PlanningBatchOrder>().WithMany().HasForeignKey(x => x.OrderId).OnDelete(DeleteBehavior.Restrict);
            item.HasOne<InventoryPolicy>().WithMany().HasForeignKey(x => new { x.WarehouseId, x.ProductId }).OnDelete(DeleteBehavior.Restrict);
            item.HasOne<BusinessPartner>().WithMany().HasForeignKey(x => new { Kind = x.SupplierKind, Id = x.SupplierId })
                .HasPrincipalKey(x => new { x.Kind, x.Id }).OnDelete(DeleteBehavior.Restrict);
        });
    }
}

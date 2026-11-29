using Microsoft.EntityFrameworkCore;
using MiniErp.Domain.Catalog;
using MiniErp.Domain.Inventory;
using MiniErp.Domain.Orders;
namespace MiniErp.Infrastructure.Orders;
internal static class OrderModel
{
    public static void Configure(ModelBuilder model)
    {
        model.Entity<TradeOrder>(b =>
        {
            b.ToTable("Orders", "orders", t =>
            {
                t.HasCheckConstraint("CK_Orders_State", "[Kind] IN (1,2) AND [Status] BETWEEN 1 AND 8 AND [WarehouseKind] = 3");
                t.HasCheckConstraint("CK_Orders_Quotation", "([SourceQuotationId] IS NULL OR [Kind]=2) AND ([PaymentTermsDays] IS NULL OR [PaymentTermsDays] BETWEEN 0 AND 365)");
            });
            b.HasIndex(x => x.RequestId).IsUnique();
            b.HasIndex(x => x.SourceQuotationId).IsUnique();
            b.HasOne<Quotation>().WithMany().HasForeignKey(x => x.SourceQuotationId).OnDelete(DeleteBehavior.Restrict);
            b.Property(x => x.DeliveryAddress).HasMaxLength(250);
            b.HasIndex(x => new { x.Kind, x.PartnerId, x.Id });
            b.Property(x => x.Version).IsRowVersion();
            b.Property(x => x.Note).HasMaxLength(300);
            b.Property(x => x.CreatePayloadHash).HasMaxLength(64).IsUnicode(false);
            b.HasOne(x => x.Partner).WithMany().HasForeignKey(x => x.PartnerId).OnDelete(DeleteBehavior.Restrict);
            b.HasOne(x => x.Warehouse).WithMany().HasForeignKey(x => new { Kind = x.WarehouseKind, Id = x.WarehouseId })
                .HasPrincipalKey(x => new { x.Kind, x.Id }).OnDelete(DeleteBehavior.Restrict);
        });
        model.Entity<OrderLine>(b =>
        {
            b.ToTable("OrderLines", "orders", t =>
            {
                t.HasCheckConstraint("CK_OrderLines_Amounts", "[Quantity] > 0 AND [UnitPrice] >= 0 AND [FulfilledQuantity] BETWEEN 0 AND [Quantity] AND [ReturnedQuantity] BETWEEN 0 AND [FulfilledQuantity] AND [ReservedQuantity] >= 0 AND [ReservedQuantity] <= [Quantity] - [FulfilledQuantity]");
                t.HasCheckConstraint("CK_OrderLines_Pricing", "([NetAmount] IS NULL AND [LineDiscount] IS NULL AND [DocumentDiscount] IS NULL AND [UnitFactor] IS NULL) OR ([NetAmount] IS NOT NULL AND [NetAmount]>=0 AND [LineDiscount] IS NOT NULL AND [LineDiscount]>=0 AND [DocumentDiscount] IS NOT NULL AND [DocumentDiscount]>=0 AND [UnitFactor] IS NOT NULL AND [UnitFactor]>0)");
                t.HasCheckConstraint("CK_OrderLines_Units", "([EnteredQuantity] IS NULL AND [EnteredUnitPrice] IS NULL) OR ([SelectedUnitId] IS NOT NULL AND [BaseUnitId] IS NOT NULL AND [UnitFactor]>0 AND [EnteredQuantity]>0 AND [EnteredUnitPrice]>=0 AND [Quantity]=[EnteredQuantity]*[UnitFactor])");
            });
            b.HasKey(x => new { x.OrderId, x.ProductId });
            b.Ignore(x => x.Total);
            b.Property(x => x.Sku).HasMaxLength(32).IsUnicode(false);
            b.Property(x => x.ProductName).HasMaxLength(160);
            b.Property(x => x.UnitName).HasMaxLength(160);
            b.Property(x => x.UnitFactor).HasPrecision(19,4);
            b.Property(x => x.EnteredQuantity).HasPrecision(19,4);
            b.Property(x => x.EnteredUnitPrice).HasPrecision(19,4);
            b.Property(x => x.ReferencePrice).HasPrecision(19,4);
            b.Property(x => x.PriceListCode).HasMaxLength(32).IsUnicode(false);
            b.Property(x => x.PriceSource).HasMaxLength(160);
            b.HasOne<PriceList>().WithMany().HasForeignKey(x => x.PriceListId).OnDelete(DeleteBehavior.Restrict);
            foreach (var field in new[] { "NetAmount", "LineDiscount", "DocumentDiscount" }) b.Property(field).HasPrecision(19,2);
            foreach (var field in new[] { "Quantity", "UnitPrice", "FulfilledQuantity", "ReturnedQuantity", "ReservedQuantity" }) b.Property(field).HasPrecision(19,4);
            b.HasOne<TradeOrder>().WithMany(x => x.Lines).HasForeignKey(x => x.OrderId).OnDelete(DeleteBehavior.Restrict);
            b.HasOne<Product>().WithMany().HasForeignKey(x => x.ProductId).OnDelete(DeleteBehavior.Restrict);
            b.HasOne<CatalogLookup>().WithMany().HasForeignKey(x => x.SelectedUnitId).OnDelete(DeleteBehavior.Restrict);
            b.HasOne<CatalogLookup>().WithMany().HasForeignKey(x => x.BaseUnitId).OnDelete(DeleteBehavior.Restrict);
        });
        model.Entity<OrderFulfillment>(b =>
        {
            b.ToTable("Fulfillments", "orders", t => t.HasCheckConstraint("CK_Fulfillments_Amount", "[Amount] >= 0"));
            b.HasIndex(x => x.RequestId).IsUnique();
            b.HasIndex(x => x.StockDocumentId).IsUnique();
            b.HasIndex(x => x.ReversesId).IsUnique();
            b.Property(x => x.Amount).HasPrecision(19,2);
            b.HasOne<TradeOrder>().WithMany().HasForeignKey(x => x.OrderId).OnDelete(DeleteBehavior.Restrict);
            b.HasOne<StockDocument>().WithMany().HasForeignKey(x => x.StockDocumentId).OnDelete(DeleteBehavior.Restrict);
            b.HasOne<OrderFulfillment>().WithMany().HasForeignKey(x => x.ReversesId).OnDelete(DeleteBehavior.Restrict);
        });
    }
}

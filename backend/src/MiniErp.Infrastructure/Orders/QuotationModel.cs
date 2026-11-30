using Microsoft.EntityFrameworkCore;
using MiniErp.Domain.Catalog;
using MiniErp.Domain.Orders;
using MiniErp.Infrastructure.Auth;

namespace MiniErp.Infrastructure.Orders;

internal static class QuotationModel
{
    public static void Configure(ModelBuilder model)
    {
        model.Entity<Quotation>(b =>
        {
            b.ToTable("Quotations", "orders", table =>
            {
                table.HasCheckConstraint("CK_Quotations_State", "[Status] BETWEEN 1 AND 10 AND [WarehouseKind]=3");
                table.HasCheckConstraint("CK_Quotations_Terms", "[ValidUntil]>=[IssueDate] AND [PaymentTermsDays] BETWEEN 0 AND 365");
                table.HasCheckConstraint("CK_Quotations_Money", "[GrossAmount]>=0 AND [LineDiscount]>=0 AND [DocumentDiscount]>=0 AND [NetAmount]=[GrossAmount]-[LineDiscount]-[DocumentDiscount] AND [NetAmount]>=0 AND [DiscountPercent] BETWEEN 0 AND 100 AND [DiscountAmount]>=0");
            });
            b.HasIndex(x => x.RequestId).IsUnique();
            b.HasIndex(x => new { x.CustomerId, x.Id });
            b.Property(x => x.CreatePayloadHash).HasMaxLength(64).IsUnicode(false);
            b.Property(x => x.Version).IsRowVersion();
            b.Property(x => x.ResponsibleName).HasMaxLength(100);
            b.Property(x => x.DeliveryAddress).HasMaxLength(250);
            b.Property(x => x.Note).HasMaxLength(300);
            b.Property(x => x.CommercialTerms).HasMaxLength(1000);
            b.Property(x => x.DiscountPercent).HasPrecision(5, 2);
            foreach (var name in new[] { "DiscountAmount", "GrossAmount", "LineDiscount", "DocumentDiscount", "NetAmount" }) b.Property(name).HasPrecision(19, 2);
            b.HasOne<BusinessPartner>().WithMany().HasForeignKey(x => x.CustomerId).OnDelete(DeleteBehavior.Restrict);
            b.HasOne<CatalogLookup>().WithMany().HasForeignKey(x => new { Kind = x.WarehouseKind, Id = x.WarehouseId })
                .HasPrincipalKey(x => new { x.Kind, x.Id }).OnDelete(DeleteBehavior.Restrict);
            b.HasOne<ErpUser>().WithMany().HasForeignKey(x => x.ResponsibleUserId).OnDelete(DeleteBehavior.Restrict);
        });
        model.Entity<QuotationLine>(b =>
        {
            b.ToTable("QuotationLines", "orders", table =>
            {
                table.HasCheckConstraint("CK_QuotationLines_Money", "[Quantity]>0 AND [UnitPrice]>=0 AND [ReferencePrice]>=0 AND [UnitFactor]>0 AND [GrossAmount]>=0 AND [LineDiscount]>=0 AND [DocumentDiscount]>=0 AND [NetAmount]=[GrossAmount]-[LineDiscount]-[DocumentDiscount] AND [NetAmount]>=0 AND [DiscountPercent] BETWEEN 0 AND 100 AND [DiscountAmount]>=0 AND [UnitKind]=2");
                table.HasCheckConstraint("CK_QuotationLines_Units", "([EnteredQuantity] IS NULL AND [EnteredUnitPrice] IS NULL) OR ([BaseUnitId] IS NOT NULL AND [EnteredQuantity]>0 AND [EnteredUnitPrice]>=0 AND [Quantity]=[EnteredQuantity]*[UnitFactor])");
            });
            b.HasKey(x => new { x.QuotationId, x.ProductId });
            b.Property(x => x.Sku).HasMaxLength(32).IsUnicode(false);
            b.Property(x => x.ProductName).HasMaxLength(160);
            b.Property(x => x.UnitName).HasMaxLength(160);
            b.Property(x => x.DiscountPercent).HasPrecision(5, 2);
            b.Property(x => x.PriceListCode).HasMaxLength(32).IsUnicode(false);
            b.Property(x => x.PriceSource).HasMaxLength(160);
            b.HasOne<PriceList>().WithMany().HasForeignKey(x => x.PriceListId).OnDelete(DeleteBehavior.Restrict);
            b.Property(x => x.EnteredQuantity).HasPrecision(19,4);
            b.Property(x => x.EnteredUnitPrice).HasPrecision(19,4);
            foreach (var name in new[] { "UnitFactor", "Quantity", "UnitPrice", "ReferencePrice" }) b.Property(name).HasPrecision(19, 4);
            foreach (var name in new[] { "DiscountAmount", "GrossAmount", "LineDiscount", "DocumentDiscount", "NetAmount" }) b.Property(name).HasPrecision(19, 2);
            b.HasOne<Quotation>().WithMany(x => x.Lines).HasForeignKey(x => x.QuotationId).OnDelete(DeleteBehavior.Restrict);
            b.HasOne<Product>().WithMany().HasForeignKey(x => x.ProductId).OnDelete(DeleteBehavior.Restrict);
            b.HasOne<CatalogLookup>().WithMany().HasForeignKey(x => x.BaseUnitId).OnDelete(DeleteBehavior.Restrict);
            b.HasOne<CatalogLookup>().WithMany().HasForeignKey(x => new { Kind = x.UnitKind, Id = x.UnitId })
                .HasPrincipalKey(x => new { x.Kind, x.Id }).OnDelete(DeleteBehavior.Restrict);
        });
    }
}

using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;
using MiniErp.Domain.Catalog;

namespace MiniErp.Infrastructure.Catalog;

internal static class BarcodeModel
{
    public static void Configure(ModelBuilder model)
    {
        model.Entity<ProductBarcode>(b =>
        {
            b.ToTable("ProductBarcodes", "catalog", t =>
            {
                t.HasCheckConstraint("CK_ProductBarcodes_Code", "DATALENGTH([Code]) BETWEEN 1 AND 80 AND DATALENGTH([Code]) = LEN([Code]) AND [Code] NOT LIKE '%[^!-~]%'");
                t.HasCheckConstraint("CK_ProductBarcodes_Unit", "[UnitKind] = 2 AND [UnitFactor] > 0 AND [UnitFactor] <= 999999999999 AND ([BaseUnitId] <> [UnitId] OR [UnitFactor] = 1)");
            });
            b.HasKey(x => x.Code);
            b.Property(x => x.Code).HasMaxLength(80).IsUnicode(false).UseCollation("Latin1_General_100_BIN2");
            b.Property(x => x.Version).IsRowVersion();
            b.Property(x => x.UnitFactor).HasPrecision(19, 4).Metadata.SetAfterSaveBehavior(PropertySaveBehavior.Throw);
            b.Property(x => x.ProductId).Metadata.SetAfterSaveBehavior(PropertySaveBehavior.Throw);
            b.Property(x => x.BaseUnitId).Metadata.SetAfterSaveBehavior(PropertySaveBehavior.Throw);
            b.Property(x => x.UnitId).Metadata.SetAfterSaveBehavior(PropertySaveBehavior.Throw);
            b.HasOne<Product>().WithMany().HasForeignKey(x => x.ProductId).OnDelete(DeleteBehavior.Restrict);
            b.HasOne<CatalogLookup>().WithMany().HasForeignKey(x => new { Kind = x.UnitKind, Id = x.UnitId })
                .HasPrincipalKey(x => new { x.Kind, x.Id }).OnDelete(DeleteBehavior.Restrict);
            b.HasOne<CatalogLookup>().WithMany().HasForeignKey(x => new { Kind = x.UnitKind, Id = x.BaseUnitId })
                .HasPrincipalKey(x => new { x.Kind, x.Id }).OnDelete(DeleteBehavior.Restrict);
        });
    }
}

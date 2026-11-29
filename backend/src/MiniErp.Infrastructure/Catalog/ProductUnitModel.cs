using Microsoft.EntityFrameworkCore;
using MiniErp.Domain.Catalog;

namespace MiniErp.Infrastructure.Catalog;

internal static class ProductUnitModel
{
    public static void Configure(ModelBuilder model) => model.Entity<ProductUnit>(b =>
    {
        b.ToTable("ProductUnits", "catalog", t => t.HasCheckConstraint("CK_ProductUnits_Factor", "[Factor]>0 AND [Factor]<=999999999999 AND [UnitKind]=2"));
        b.HasKey(x => new { x.ProductId, x.UnitId });
        b.Property(x => x.Factor).HasPrecision(19, 4);
        b.Property(x => x.Version).IsRowVersion();
        b.HasOne<Product>().WithMany().HasForeignKey(x => x.ProductId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<CatalogLookup>().WithMany().HasForeignKey(x => new { Kind = x.UnitKind, Id = x.UnitId })
            .HasPrincipalKey(x => new { x.Kind, x.Id }).OnDelete(DeleteBehavior.Restrict);
    });
}

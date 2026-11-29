using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;
using MiniErp.Domain.Catalog;
using MiniErp.Domain.Orders;
using MiniErp.Infrastructure.Auth;

namespace MiniErp.Infrastructure.Orders;

internal static class PricingModel
{
    public static void Configure(ModelBuilder model)
    {
        const string normalizedCode = "[Code] COLLATE Latin1_General_100_BIN2 NOT LIKE '%[^A-Z0-9._-]%' AND LEN([Code]) BETWEEN 2 AND 32 AND DATALENGTH([Code]) = LEN([Code])";
        model.Entity<PriceList>(b =>
        {
            b.ToTable("PriceLists", "orders", t =>
            {
                t.HasCheckConstraint("CK_PriceLists_Code", normalizedCode);
                t.HasCheckConstraint("CK_PriceLists_Dates", "[ValidUntil] IS NULL OR [ValidUntil] >= [ValidFrom]");
                t.HasCheckConstraint("CK_PriceLists_Priority", "[Priority] BETWEEN 0 AND 1000");
                t.HasCheckConstraint("CK_PriceLists_Target", "[CustomerKind] = 1 AND ([CustomerId] IS NULL OR [CustomerGroupId] IS NULL)");
            });
            b.Property(x => x.Id).ValueGeneratedNever();
            b.HasIndex(x => x.Code).IsUnique();
            b.Property(x => x.Code).HasMaxLength(32).IsUnicode(false);
            b.Property(x => x.Name).HasMaxLength(160);
            b.Property(x => x.Version).IsRowVersion();
            b.Property(x => x.CreatePayloadHash).HasMaxLength(64).IsFixedLength().IsUnicode(false).Metadata.SetAfterSaveBehavior(PropertySaveBehavior.Throw);
            b.Property(x => x.CreatedBy).Metadata.SetAfterSaveBehavior(PropertySaveBehavior.Throw);
            b.HasOne<ErpUser>().WithMany().HasForeignKey(x => x.CreatedBy).OnDelete(DeleteBehavior.Restrict);
            b.HasOne<BusinessPartner>().WithMany().HasForeignKey(x => new { Kind = x.CustomerKind, Id = x.CustomerId })
                .HasPrincipalKey(x => new { x.Kind, x.Id }).OnDelete(DeleteBehavior.Restrict);
            b.HasOne<CustomerGroup>().WithMany().HasForeignKey(x => x.CustomerGroupId).OnDelete(DeleteBehavior.Restrict);
        });
        model.Entity<PriceTier>(b =>
        {
            b.Property(x => x.UnitFactor).HasPrecision(19, 4).HasDefaultValue(1m);
            b.ToTable("PriceTiers", "orders", t => t.HasCheckConstraint("CK_PriceTiers_Values",
                "[UnitKind] = 2 AND [MinimumQuantity] > 0 AND [MinimumQuantity] <= 999999999999 AND [UnitPrice] BETWEEN 0 AND 999999999999"));
            b.HasKey(x => new { x.PriceListId, x.ProductId, x.UnitId, x.MinimumQuantity });
            b.HasIndex(x => new { x.ProductId, x.UnitId, x.MinimumQuantity });
            b.Property(x => x.MinimumQuantity).HasPrecision(19, 4);
            b.Property(x => x.UnitPrice).HasPrecision(19, 4);
            b.HasOne<PriceList>().WithMany(x => x.Rows).HasForeignKey(x => x.PriceListId).OnDelete(DeleteBehavior.Restrict);
            b.HasOne<Product>().WithMany().HasForeignKey(x => x.ProductId).OnDelete(DeleteBehavior.Restrict);
            b.HasOne<CatalogLookup>().WithMany().HasForeignKey(x => new { Kind = x.UnitKind, Id = x.UnitId })
                .HasPrincipalKey(x => new { x.Kind, x.Id }).OnDelete(DeleteBehavior.Restrict);
        });
        model.Entity<CustomerGroup>(b =>
        {
            b.ToTable("CustomerGroups", "orders", t => t.HasCheckConstraint("CK_CustomerGroups_Code", normalizedCode));
            b.Property(x => x.Id).ValueGeneratedNever();
            b.HasIndex(x => x.Code).IsUnique();
            b.Property(x => x.Code).HasMaxLength(32).IsUnicode(false);
            b.Property(x => x.Name).HasMaxLength(160);
            b.Property(x => x.Version).IsRowVersion();
            b.Property(x => x.CreatePayloadHash).HasMaxLength(64).IsFixedLength().IsUnicode(false).Metadata.SetAfterSaveBehavior(PropertySaveBehavior.Throw);
            b.Property(x => x.CreatedBy).Metadata.SetAfterSaveBehavior(PropertySaveBehavior.Throw);
            b.HasOne<ErpUser>().WithMany().HasForeignKey(x => x.CreatedBy).OnDelete(DeleteBehavior.Restrict);
        });
        model.Entity<CustomerGroupMember>(b =>
        {
            b.ToTable("CustomerGroupMembers", "orders", t => t.HasCheckConstraint("CK_CustomerGroupMembers_Customer", "[CustomerKind] = 1"));
            b.HasKey(x => new { x.CustomerGroupId, x.CustomerId });
            b.HasOne<CustomerGroup>().WithMany(x => x.Members).HasForeignKey(x => x.CustomerGroupId).OnDelete(DeleteBehavior.Restrict);
            b.HasOne<BusinessPartner>().WithMany().HasForeignKey(x => new { Kind = x.CustomerKind, Id = x.CustomerId })
                .HasPrincipalKey(x => new { x.Kind, x.Id }).OnDelete(DeleteBehavior.Restrict);
        });
    }
}

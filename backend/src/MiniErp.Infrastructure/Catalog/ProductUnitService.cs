using Microsoft.EntityFrameworkCore;
using System.Text.Json;
using MiniErp.Application;
using MiniErp.Application.Catalog;
using MiniErp.Domain;
using MiniErp.Domain.Catalog;
using MiniErp.Infrastructure.Persistence;

namespace MiniErp.Infrastructure.Catalog;

public sealed class ProductUnitService(ErpDbContext db, TimeProvider clock)
{
    public async Task<ProductUnitChoice[]> ListAsync(Guid productId, CancellationToken ct)
    {
        await using var read = await db.BeginDocumentReadAsync(ct);
        var product = await db.Products.AsNoTracking().Include(p => p.Unit).SingleOrDefaultAsync(p => p.Id == productId, ct)
            ?? throw ErpException.Missing("product_missing", "Không tìm thấy sản phẩm.");
        var rows = await (from map in db.Set<ProductUnit>().AsNoTracking()
            join unit in db.Lookups on map.UnitId equals unit.Id
            where map.ProductId == productId
            orderby unit.Name, unit.Id
            select new ProductUnitChoice(unit.Id, unit.Name, map.Factor, false, map.IsActive && unit.IsActive, map.Version)).ToArrayAsync(ct);
        if (read is not null) await read.CommitAsync(ct);
        return [new(product.UnitId, product.Unit.Name, 1, true, product.IsActive && product.Unit.IsActive, null), .. rows];
    }

    public async Task<ProductUnitChoice[]> SaveAsync(Guid productId, Guid unitId, ProductUnitInput input, RequestActor actor, CancellationToken ct)
    {
        if (CatalogRules.NonNegative(input.Factor) == 0) throw ErpException.Invalid("invalid_unit_factor", "Hệ số quy đổi phải lớn hơn 0.");
        await using var tx = await db.BeginDocumentWriteAsync(ct);
        await LockPricingAsync("Exclusive", ct);
        var product = await db.Products.FromSqlInterpolated($"SELECT * FROM catalog.Products WITH (UPDLOCK,HOLDLOCK) WHERE Id={productId}").SingleOrDefaultAsync(ct)
            ?? throw ErpException.Missing("product_missing", "Không tìm thấy sản phẩm.");
        if (product.UnitId == unitId) throw ErpException.Invalid("base_unit_fixed", "Đơn vị cơ sở luôn có hệ số 1.");
        var map = await db.Set<ProductUnit>().SingleOrDefaultAsync(u => u.ProductId == productId && u.UnitId == unitId, ct);
        if (map is not null && (input.Version is null || !map.Version.AsSpan().SequenceEqual(input.Version)))
            throw ErpException.Conflict("stale_version", "Quy cách đã thay đổi. Tải lại trước khi sửa.");
        if (map is null && input.Version is not null) throw ErpException.Conflict("stale_version", "Quy cách không còn đúng phiên bản.");
        if (map is null && await db.Set<ProductUnit>().CountAsync(u => u.ProductId == productId, ct) >= 20)
            throw ErpException.Invalid("unit_limit", "Mỗi sản phẩm có tối đa 20 quy cách bổ sung.");
        if (!await db.Lookups.AnyAsync(u => u.Id == unitId && u.Kind == LookupKind.Unit && (u.IsActive || !input.IsActive && map != null), ct))
            throw ErpException.Invalid("invalid_unit", "Chọn đơn vị tính đang sử dụng.");
        var before = map is null ? null : new { map.UnitId, map.Factor, map.IsActive };
        map ??= new ProductUnit { ProductId = productId, UnitId = unitId };
        map.Factor = input.Factor; map.IsActive = input.IsActive;
        if (before is null) db.Add(map);
        db.AuditEntries.Add(AuditEntry.Change(actor, clock.GetUtcNow().UtcDateTime, "UpdateProductUnit", "Product", productId.ToString(), before,
            new { map.UnitId, map.Factor, map.IsActive }));
        await db.SaveChangesAsync(ct);
        var result = await ListAsync(productId, ct);
        await tx.CommitAsync(ct);
        return result;
    }

    public async Task<UnitSelection> ResolveAsync(Guid productId, Guid? selectedUnitId, CancellationToken ct)
    {
        return (await ResolveManyAsync([(productId, selectedUnitId)], ct)).Single();
    }

    public async Task<UnitSelection[]> ResolveManyAsync((Guid ProductId, Guid? UnitId)[] requested, CancellationToken ct)
    {
        if (db.Database.CurrentTransaction is null) throw new InvalidOperationException("Unit resolution requires a transaction.");
        if (requested.Length is < 1 or > 50 || requested.Select(r => r.ProductId).Distinct().Count() != requested.Length)
            throw ErpException.Invalid("invalid_unit_lines", "Chọn từ 1 đến 50 sản phẩm khác nhau.");
        await LockPricingAsync("Shared", ct);
        var payload = JsonSerializer.Serialize(requested.Select(r => new { r.ProductId, r.UnitId }), JsonSerializerOptions.Web);
        var rows = await db.Database.SqlQuery<UnitSelection>($"""
            SELECT p.Id ProductId,p.UnitId BaseUnitId,COALESCE(r.UnitId,p.UnitId) UnitId,u.Name UnitName,
                CASE WHEN r.UnitId IS NULL OR r.UnitId=p.UnitId THEN CAST(1 AS decimal(19,4)) ELSE m.Factor END Factor
            FROM OPENJSON({payload}) WITH(ProductId uniqueidentifier '$.productId',UnitId uniqueidentifier '$.unitId') r
            JOIN catalog.Products p WITH(HOLDLOCK) ON p.Id=r.ProductId AND p.IsActive=1
            JOIN catalog.Lookups u WITH(HOLDLOCK) ON u.Id=COALESCE(r.UnitId,p.UnitId) AND u.Kind=2 AND u.IsActive=1
            LEFT JOIN catalog.ProductUnits m WITH(HOLDLOCK) ON m.ProductId=p.Id AND m.UnitId=r.UnitId AND m.IsActive=1
            WHERE r.UnitId IS NULL OR r.UnitId=p.UnitId OR m.UnitId IS NOT NULL
            """).ToArrayAsync(ct);
        if (rows.Length != requested.Length) throw ErpException.Invalid("invalid_product_unit", "Sản phẩm hoặc quy cách chưa được thiết lập hay đã ngừng sử dụng.");
        return rows;
    }

    public Task LockPricingAsync(string mode, CancellationToken ct) => db.Database.ExecuteSqlInterpolatedAsync($"""
        DECLARE @result int;
        EXEC @result=sys.sp_getapplock @Resource='MiniErp.Pricing',@LockMode={mode},@LockOwner='Transaction',@LockTimeout=10000;
        IF @result<0 THROW 51002,'Pricing lock could not be acquired.',1;
        """, ct);
}

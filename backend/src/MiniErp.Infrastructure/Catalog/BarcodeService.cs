using Microsoft.EntityFrameworkCore;
using MiniErp.Application;
using MiniErp.Application.Catalog;
using MiniErp.Application.Inventory;
using MiniErp.Domain;
using MiniErp.Domain.Catalog;
using MiniErp.Infrastructure.Persistence;

namespace MiniErp.Infrastructure.Catalog;

public sealed class BarcodeService(ErpDbContext db, ProductUnitService units, TimeProvider clock)
{
    public async Task<BarcodeRow[]> ListAsync(Guid productId, CancellationToken ct)
    {
        if (!await db.Products.AnyAsync(x => x.Id == productId, ct))
            throw ErpException.Missing("product_missing", "Không tìm thấy sản phẩm.");
        return await Rows(db.Set<ProductBarcode>().Where(x => x.ProductId == productId).OrderBy(x => x.Code)).ToArrayAsync(ct);
    }

    public async Task<BarcodeRow> SaveAsync(Guid productId, BarcodeInput input, RequestActor actor, CancellationToken ct)
    {
        var code = ProductBarcode.Normalize(input.Code);
        if (input.Version is not null && input.Version.Length != 8)
            throw ErpException.Invalid("invalid_version", "Phiên bản mã vạch không hợp lệ.");
        await using var tx = await db.BeginDocumentWriteAsync(ct);
        await units.LockPricingAsync("Shared", ct);
        var barcode = await db.Set<ProductBarcode>()
            .FromSqlInterpolated($"SELECT * FROM catalog.ProductBarcodes WITH (UPDLOCK,HOLDLOCK) WHERE Code=CAST({code} AS varchar(80))")
            .SingleOrDefaultAsync(ct);
        var isNew = barcode is null;
        if (barcode is not null)
        {
            if (barcode.ProductId != productId || barcode.UnitId != input.UnitId)
                throw ErpException.Conflict("barcode_assigned", "Mã vạch đã được gắn cố định với sản phẩm và đơn vị khác.");
            if (input.Version is null && barcode.IsActive == input.IsActive)
            {
                var replay = await FindRowAsync(code, ct);
                await tx.CommitAsync(ct);
                return replay;
            }
            if (input.Version is null || !barcode.Version.AsSpan().SequenceEqual(input.Version))
                throw StaleVersion();
            if (input.IsActive)
                await RequireCurrentUnitAsync(barcode, ct);
        }
        else
        {
            if (input.Version is not null) throw StaleVersion();
            var selection = await units.ResolveAsync(productId, input.UnitId, ct);
            barcode = new ProductBarcode
            {
                Code = code, ProductId = productId, UnitId = selection.UnitId,
                BaseUnitId = selection.BaseUnitId, UnitFactor = selection.Factor
            };
            db.Add(barcode);
        }

        var before = isNew ? null : Snapshot(barcode);
        barcode.IsActive = input.IsActive;
        db.AuditEntries.Add(AuditEntry.Change(actor, clock.GetUtcNow().UtcDateTime,
            isNew ? "RegisterProductBarcode" : "UpdateProductBarcode", "Product", productId.ToString(),
            before, Snapshot(barcode), inputVersion: input.Version is null ? null : Convert.ToBase64String(input.Version)));
        await db.SaveChangesAsync(ct);
        var result = await FindRowAsync(code, ct);
        await tx.CommitAsync(ct);
        return result;
    }

    public async Task<BarcodeScanResult> ScanAsync(string? value, CancellationToken ct)
    {
        var code = ProductBarcode.Normalize(value);
        await using var read = await db.BeginDocumentReadAsync(ct);
        await units.LockPricingAsync("Shared", ct);
        var barcode = await LockedBarcodes().AsNoTracking().SingleOrDefaultAsync(x => x.Code == code, ct)
            ?? throw ErpException.Missing("barcode_missing", "Không tìm thấy mã vạch.");
        if (!barcode.IsActive) throw Retired();
        var selection = await RequireCurrentUnitAsync(barcode, ct);
        var product = await db.Products.Where(x => x.Id == barcode.ProductId).Select(x => new { x.Sku, x.Name }).SingleAsync(ct);
        var result = new BarcodeScanResult(code, barcode.ProductId, product.Sku, product.Name,
            barcode.UnitId, selection.UnitName, barcode.UnitFactor, barcode.BaseUnitId);
        if (read is not null) await read.CommitAsync(ct);
        return result;
    }

    public async Task RequireStockScansAsync(StockLineInput[] lines, CancellationToken ct)
    {
        var scanned = lines.Where(x => x.Barcode is not null)
            .Select(x => (x.ProductId, x.UnitId, Code: ProductBarcode.Normalize(x.Barcode))).ToArray();
        if (scanned.Length == 0) return;
        var codes = scanned.Select(x => x.Code).Distinct(StringComparer.Ordinal).ToArray();
        await units.LockPricingAsync("Shared", ct);
        var barcodes = await LockedBarcodes().AsNoTracking().Where(x => codes.Contains(x.Code)).ToDictionaryAsync(x => x.Code, ct);
        foreach (var line in scanned)
        {
            if (!barcodes.TryGetValue(line.Code, out var barcode) || barcode.ProductId != line.ProductId ||
                barcode.UnitId != line.UnitId || !barcode.IsActive)
                throw ErpException.Conflict("barcode_scan_changed", "Mã vạch không khớp với dòng hàng đang lưu. Quét lại hoặc chọn đơn vị thủ công.");
        }
        var selections = await units.ResolveManyAsync(scanned.Select(x => (x.ProductId, x.UnitId)).ToArray(), ct);
        foreach (var selection in selections)
        {
            var barcode = barcodes[scanned.Single(x => x.ProductId == selection.ProductId).Code];
            RequireFrozenSelection(barcode, selection);
        }
    }

    private IQueryable<ProductBarcode> LockedBarcodes() =>
        db.Set<ProductBarcode>().FromSqlRaw("SELECT * FROM catalog.ProductBarcodes WITH (HOLDLOCK)");

    private async Task<UnitSelection> RequireCurrentUnitAsync(ProductBarcode barcode, CancellationToken ct)
    {
        var selection = await units.ResolveAsync(barcode.ProductId, barcode.UnitId, ct);
        RequireFrozenSelection(barcode, selection);
        return selection;
    }

    private static void RequireFrozenSelection(ProductBarcode barcode, UnitSelection selection)
    {
        if (barcode.UnitFactor != selection.Factor || barcode.BaseUnitId != selection.BaseUnitId)
            throw ErpException.Conflict("barcode_unit_changed", "Quy cách của mã vạch đã thay đổi. Hãy dùng mã vạch mới.");
    }

    private Task<BarcodeRow> FindRowAsync(string code, CancellationToken ct) =>
        Rows(db.Set<ProductBarcode>().Where(x => x.Code == code)).SingleAsync(ct);

    private IQueryable<BarcodeRow> Rows(IQueryable<ProductBarcode> barcodes) =>
        from barcode in barcodes
        join product in db.Products on barcode.ProductId equals product.Id
        join unit in db.Lookups on new { Kind = barcode.UnitKind, Id = barcode.UnitId } equals new { unit.Kind, unit.Id }
        select new BarcodeRow(barcode.Code, barcode.ProductId, barcode.UnitId, unit.Name, barcode.UnitFactor, barcode.IsActive,
            barcode.IsActive && product.IsActive && unit.IsActive && product.UnitId == barcode.BaseUnitId &&
            (barcode.UnitId == product.UnitId || db.Set<ProductUnit>().Any(x => x.ProductId == barcode.ProductId &&
                x.UnitId == barcode.UnitId && x.IsActive && x.Factor == barcode.UnitFactor)), barcode.Version);

    private static object Snapshot(ProductBarcode barcode) => new
    {
        barcode.Code, barcode.UnitId, barcode.BaseUnitId, barcode.UnitFactor, barcode.IsActive
    };

    private static ErpException StaleVersion() =>
        ErpException.Conflict("stale_version", "Mã vạch đã thay đổi. Tải lại trước khi sửa.");

    private static ErpException Retired() =>
        ErpException.Conflict("barcode_inactive", "Mã vạch đã ngừng sử dụng.");
}

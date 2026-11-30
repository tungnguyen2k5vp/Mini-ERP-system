using System.Linq.Expressions;
using Microsoft.EntityFrameworkCore;
using MiniErp.Application;
using MiniErp.Application.Inventory;
using MiniErp.Domain;
using MiniErp.Domain.Catalog;
using MiniErp.Domain.Inventory;
using MiniErp.Infrastructure.Persistence;
using MiniErp.Infrastructure.Catalog;

namespace MiniErp.Infrastructure.Inventory;

public sealed class StockService(ErpDbContext db, TimeProvider clock)
{
    public async Task<Page<StockDocumentRow>> DocumentsAsync(StockKind? kind, StockStatus? status, Guid? warehouseId,
        int page, int size, CancellationToken ct)
    {
        var query = db.StockDocuments.AsNoTracking().Where(x =>
            (kind == null || x.Kind == kind) && (status == null || x.Status == status) &&
            (warehouseId == null || x.WarehouseId == warehouseId || x.DestinationId == warehouseId));
        var total = await query.CountAsync(ct);
        var items = await query.OrderByDescending(x => x.Id).Skip((page - 1) * size).Take(size).Select(RowProjection).ToListAsync(ct);
        return new Page<StockDocumentRow>(items, page, size, total);
    }

    public async Task<StockDocumentResponse> DetailAsync(int id, CancellationToken ct)
    {
        await using var transaction = await db.BeginDocumentReadAsync(ct);
        var row = await db.StockDocuments.FromSqlInterpolated($"SELECT * FROM inventory.Documents WITH (HOLDLOCK) WHERE Id={id}")
            .AsNoTracking().Select(RowProjection).SingleOrDefaultAsync(ct)
            ?? throw ErpException.Missing("stock_document_missing", "Không tìm thấy chứng từ kho.");
        var detail = await db.StockDocuments.AsNoTracking().Where(x => x.Id == id).Select(x => new
        {
            x.Note,
            x.DestinationId,
            Lines = x.Lines.OrderBy(l => l.Sku).Select(l =>
                new StockLineResponse(l.ProductId, l.Sku, l.ProductName, l.Quantity, l.UnitCost, l.UnitId, l.BaseUnitId,
                    l.UnitName, l.UnitFactor, l.EnteredQuantity, l.EnteredUnitCost, null)).ToArray()
        }).SingleAsync(ct);
        var lots = await new LotService(db, clock).DocumentLotsAsync(id, row.Status is StockStatus.Posted or StockStatus.Reversed, ct);
        var result = new StockDocumentResponse(row, detail.Note, detail.DestinationId,
            detail.Lines.Select(l => l with { Lots = lots.GetValueOrDefault(l.ProductId) }).ToArray(),
            await db.DocumentHistoryAsync("StockDocument", id, ct));
        if (transaction is not null) await transaction.CommitAsync(ct);
        return result;
    }

    public async Task<StockDocumentResponse> CreateAsync(StockDocumentInput input, RequestActor actor, CancellationToken ct)
    {
        Validate(input);
        var note = CatalogRules.OptionalText(input.Note);
        await using var transaction = await db.BeginDocumentWriteAsync(ct);
        await db.LockDocumentRequestAsync("stock-create-" + input.RequestId, ct);
        var previous = await db.StockDocuments.AsNoTracking().Include(x => x.Lines)
            .SingleOrDefaultAsync(x => x.RequestId == input.RequestId, ct);
        if (previous is not null)
        {
            if ((previous.CreatePayloadHash ?? Fingerprint(previous)) != Fingerprint(input))
                throw ErpException.Conflict("request_id_conflict", "Mã yêu cầu đã được dùng cho chứng từ khác.");
            return await DetailAsync(previous.Id, ct);
        }

        await new BarcodeService(db, new ProductUnitService(db, clock), clock).RequireStockScansAsync(input.Lines, ct);
        var productIds = input.Lines.Select(x => x.ProductId).ToArray();
        var (products, _) = await ActiveRecordsAsync(input.WarehouseId, input.DestinationId, productIds, ct);
        var units = input.Lines.Any(l => l.UnitId is not null) ? await new ProductUnitService(db, clock)
            .ResolveManyAsync(input.Lines.Select(l => (l.ProductId, l.UnitId)).ToArray(), ct) : [];
        var countVersions = input.Kind == StockKind.Count
            ? await db.StockBalances.Where(x => x.WarehouseId == input.WarehouseId && productIds.Contains(x.ProductId))
                .ToDictionaryAsync(x => x.ProductId, x => x.Version, ct)
            : [];
        var doc = new StockDocument
        {
            RequestId = input.RequestId,
            Kind = input.Kind,
            WarehouseId = input.WarehouseId,
            DestinationId = input.DestinationId,
            Note = note,
            CreatedAtUtc = clock.GetUtcNow().UtcDateTime,
            Lines = input.Lines.Select(line =>
            {
                var unit = units.SingleOrDefault(u => u.ProductId == line.ProductId);
                return new StockLine {
                ProductId = line.ProductId,
                Quantity = line.UnitId is null ? line.Quantity : UnitConversion.BaseQuantity(line.Quantity, unit!.Factor),
                UnitCost = line.UnitId is not null && line.UnitCost is { } enteredCost ? UnitConversion.BasePrice(enteredCost, unit!.Factor) : line.UnitCost,
                UnitId = line.UnitId, BaseUnitId = unit?.BaseUnitId, UnitName = line.UnitId is null ? null : unit?.UnitName,
                UnitFactor = line.UnitId is null ? null : unit?.Factor, EnteredQuantity = line.UnitId is null ? null : line.Quantity,
                EnteredUnitCost = line.UnitId is null ? null : line.UnitCost,
                Sku = products[line.ProductId].Sku,
                ProductName = products[line.ProductId].Name,
                CountVersion = countVersions.GetValueOrDefault(line.ProductId) };
            }).ToList()
        };
        doc.FreezeCreatePayload(Fingerprint(input));
        db.StockDocuments.Add(doc);
        await db.SaveChangesAsync(ct);
        await new LotService(db, clock).SaveDraftAsync(doc, input.Lines.ToDictionary(x => x.ProductId, x => x.Lots), ct);
        Audit(doc, actor, "CreateStockDocument");
        await db.SaveChangesAsync(ct);
        var detail = await DetailAsync(doc.Id, ct);
        await transaction.CommitAsync(ct);
        return detail;
    }

    public async Task<StockDocumentResponse> PostAsync(int id, RequestActor actor, CancellationToken ct, bool linked = false,
        byte[]? version = null, int? returnOrderId = null)
    {
        await using var transaction = linked ? null : await db.BeginDocumentWriteAsync(ct);
        var doc = await LoadAsync(id, ct);
        if (!linked && doc.Status == StockStatus.Posted && version is { Length: 8 })
        {
            var token = Convert.ToBase64String(version);
            var originalToken = await db.AuditEntries.Where(x => x.Entity == "StockDocument" &&
                    x.EntityId == id.ToString() && x.Action == "PostStockDocument" &&
                    x.UserId == actor.UserId && x.Result == "Succeeded")
                .Select(x => x.InputVersion).SingleOrDefaultAsync(ct);
            if (originalToken == token)
                return await DetailAsync(id, ct);
            throw ErpException.Conflict("post_replay_conflict", "Yêu cầu ghi sổ khác với lần ghi sổ trước.");
        }
        if (!linked)
        {
            if (version is not null) RequireVersion(doc, version);
            else if (doc.IsEdited) throw ErpException.Conflict("version_required", "Phiếu đã sửa cần phiên bản trước khi ghi sổ.");
        }
        if (doc.Status == StockStatus.Posted)
            return await DetailAsync(id, ct);
        var stamp = clock.GetUtcNow().UtcDateTime;
        doc.Post(stamp);
        var productIds = doc.Lines.Select(x => x.ProductId).ToArray();
        var (products, warehouseIds) = await ActiveRecordsAsync(doc.WarehouseId, doc.DestinationId, productIds, ct);
        var balances = await LoadBalancesAsync(warehouseIds, productIds, ct);

        foreach (var line in doc.Lines.OrderBy(x => x.ProductId))
        {
            var source = Balance(doc.WarehouseId, line.ProductId, balances);
            if (doc.Kind == StockKind.Count &&
                !source.Version.AsSpan().SequenceEqual(line.CountVersion ?? []))
            {
                throw ErpException.Conflict("stale_stock_count", "Kho đã biến động sau khi lập phiếu. Hãy kiểm kê lại.");
            }
            var delta = doc.Kind switch
            {
                StockKind.Issue or StockKind.Transfer => -line.Quantity,
                StockKind.Count => line.Quantity - source.OnHand,
                _ => line.Quantity
            };
            var destination = doc.DestinationId is { } destinationId ? Balance(destinationId, line.ProductId, balances) : null;
            if (await new LotService(db, clock).PostLineAsync(doc, line, source, destination, delta, stamp, ct, returnOrderId))
                db.Entry(source).Property(x => x.OnHand).IsModified = true;
            var defaultCost = source.OnHand > 0 ? source.AverageCost : products[line.ProductId].PurchasePrice;
            var cost = Apply(doc, source, delta, line.UnitCost ?? defaultCost, stamp);
            if (doc.DestinationId is not null)
            {
                Apply(doc, destination!, line.Quantity, cost, stamp);
            }
        }

        Audit(doc, actor, "PostStockDocument", version is null ? null : Convert.ToBase64String(version));
        await db.SaveChangesAsync(ct);
        var detail = await DetailAsync(id, ct);
        if (transaction is not null) await transaction.CommitAsync(ct);
        return detail;
    }

    public async Task<StockDocumentResponse> EditAsync(int id, StockDocumentEditInput input,
        RequestActor actor, bool canSetCost, CancellationToken ct)
    {
        await using var transaction = await db.BeginDocumentWriteAsync(ct);
        var doc = await LoadAsync(id, ct);
        RequireVersion(doc, input.Version);
        if (doc.Status != StockStatus.Draft)
            throw ErpException.Conflict("invalid_status", "Chỉ được sửa phiếu nháp.");
        if (doc.Kind == StockKind.Count && !input.Recount)
            throw ErpException.Conflict("recount_required", "Hãy kiểm kê lại và xác nhận số đếm mới trước khi sửa.");
        if (input.Lines is not { Length: >= 1 and <= 50 } || input.Lines.Any(x => x is null))
            throw ErpException.Invalid("invalid_document", "Chọn từ 1 đến 50 dòng sản phẩm.");
        if (!canSetCost && input.Lines.Any(x => x.UnitCost is not null))
            throw ErpException.Forbidden("financial_fields_forbidden", "Bạn không có quyền sửa giá vốn.");
        await new BarcodeService(db, new ProductUnitService(db, clock), clock).RequireStockScansAsync(input.Lines, ct);
        var ids = input.Lines.Select(x => x.ProductId).ToArray();
        var (products, _) = await ActiveRecordsAsync(input.WarehouseId, input.DestinationId, ids, ct);
        var lines = input.Lines;
        if (canSetCost && doc.Kind == StockKind.Receipt && lines.Any(l => l.UnitCost is null && !doc.Lines.Any(old => old.ProductId == l.ProductId && old.UnitCost is not null)))
            throw ErpException.Invalid("unit_cost_required", "Nhập giá vốn cho từng dòng hàng nhập mới.");
        var validations = lines.Select(x => x with { UnitCost = x.UnitCost ?? (doc.Kind == StockKind.Receipt ? 0m : null) }).ToArray();
        Validate(new StockDocumentInput(doc.RequestId, doc.Kind, input.WarehouseId, input.DestinationId, input.Note, validations));
        var priorLines = doc.Lines.ToDictionary(l => l.ProductId);
        bool Retained(StockLineInput line) => line.Barcode is null && priorLines.TryGetValue(line.ProductId, out var old) && old.UnitId == line.UnitId &&
            (old.EnteredQuantity ?? old.Quantity) == line.Quantity;
        var changed = lines.Where(l => l.UnitId is not null && !Retained(l)).ToArray();
        var selections = changed.Length == 0 ? [] : await new ProductUnitService(db, clock).ResolveManyAsync(changed.Select(l => (l.ProductId, l.UnitId)).ToArray(), ct);
        var editedLines = lines.Select(x =>
        {
            var old = priorLines.GetValueOrDefault(x.ProductId);
            var unit = Retained(x) && x.UnitId is not null ? new UnitSelection(x.ProductId, old!.BaseUnitId!.Value, old.UnitId!.Value, old.UnitName!, old.UnitFactor!.Value)
                : selections.SingleOrDefault(s => s.ProductId == x.ProductId);
            var factor = unit?.Factor ?? 1;
            var cost = x.UnitCost is { } entered ? UnitConversion.BasePrice(entered, factor) : old?.UnitCost
                ?? (doc.Kind == StockKind.Receipt && !canSetCost ? products[x.ProductId].PurchasePrice : null);
            return new StockLine { ProductId = x.ProductId, Quantity = UnitConversion.BaseQuantity(x.Quantity, factor), UnitCost = cost,
                Sku = products[x.ProductId].Sku, ProductName = products[x.ProductId].Name,
                UnitId = x.UnitId, BaseUnitId = unit?.BaseUnitId, UnitName = unit?.UnitName, UnitFactor = unit?.Factor,
                EnteredQuantity = unit is null ? null : x.Quantity,
                EnteredUnitCost = unit is null ? null : x.UnitCost ?? (old?.UnitId == unit.UnitId && old.UnitFactor == factor ? old.EnteredUnitCost : null)
                    ?? (cost is { } c ? UnitConversion.EnteredPrice(c, factor) : null) };
        }).ToArray();
        var counts = doc.Kind == StockKind.Count
            ? await db.StockBalances.Where(x => x.WarehouseId == input.WarehouseId && ids.Contains(x.ProductId))
                .ToDictionaryAsync(x => x.ProductId, x => x.Version, ct) : [];
        doc.FreezeCreatePayload(Fingerprint(doc));
        doc.Edit(input.WarehouseId, input.DestinationId, CatalogRules.OptionalText(input.Note));
        db.Entry(doc).Property(x => x.IsEdited).IsModified = true;
        // Delete first inside the transaction: retained SKUs share the composite key.
        await new LotService(db, clock).DeleteDraftAsync(doc.Id, ct);
        db.Set<StockLine>().RemoveRange(doc.Lines);
        await db.SaveChangesAsync(ct);
        doc.Lines.Clear();
        doc.Lines.AddRange(editedLines.Select(x => new StockLine { ProductId = x.ProductId, Quantity = x.Quantity, UnitCost = x.UnitCost,
            Sku = x.Sku, ProductName = x.ProductName, UnitId = x.UnitId, BaseUnitId = x.BaseUnitId, UnitName = x.UnitName,
            UnitFactor = x.UnitFactor, EnteredQuantity = x.EnteredQuantity, EnteredUnitCost = x.EnteredUnitCost, CountVersion = counts.GetValueOrDefault(x.ProductId) }));
        Audit(doc, actor, "EditStockDocument", Convert.ToBase64String(input.Version));
        await db.SaveChangesAsync(ct);
        await new LotService(db, clock).SaveDraftAsync(doc, input.Lines.ToDictionary(x => x.ProductId, x => x.Lots), ct);
        await db.SaveChangesAsync(ct);
        var detail = await DetailAsync(id, ct);
        await transaction.CommitAsync(ct);
        return detail;
    }

    public async Task<StockDocumentResponse> CancelAsync(int id, StockCancelInput input, RequestActor actor, CancellationToken ct)
    {
        var reason = CatalogRules.OptionalText(input.Reason);
        if (reason is null || reason.Length > 300 || input.Version is not { Length: 8 })
            throw ErpException.Invalid("invalid_cancellation", "Nhập phiên bản và lý do hủy tối đa 300 ký tự.");
        await using var transaction = await db.BeginDocumentWriteAsync(ct);
        var doc = await LoadAsync(id, ct);
        if (doc.Status == StockStatus.Cancelled)
        {
            var prior = await db.AuditEntries.AsNoTracking().Where(x => x.Entity == "StockDocument" &&
                x.EntityId == id.ToString() && x.Action == "CancelStockDocument").OrderByDescending(x => x.Id).FirstOrDefaultAsync(ct);
            if (prior?.Reason != reason || prior.InputVersion != Convert.ToBase64String(input.Version) || prior.UserId != actor.UserId)
                throw ErpException.Conflict("cancellation_conflict", "Yêu cầu hủy khác với lần hủy trước.");
            return await DetailAsync(id, ct);
        }
        RequireVersion(doc, input.Version);
        doc.Cancel();
        db.AuditEntries.Add(AuditEntry.Create(actor, clock.GetUtcNow().UtcDateTime, "CancelStockDocument",
            "StockDocument", id.ToString(), after: doc.Status.ToString(), reason: reason, inputVersion: Convert.ToBase64String(input.Version)));
        await db.SaveChangesAsync(ct);
        var detail = await DetailAsync(id, ct);
        await transaction.CommitAsync(ct);
        return detail;
    }

    private static void RequireVersion(StockDocument doc, byte[]? version)
    {
        if (version is not { Length: 8 }) throw ErpException.Invalid("invalid_version", "Phiên bản không hợp lệ.");
        if (!doc.Version.AsSpan().SequenceEqual(version))
            throw ErpException.Conflict("stale_document", "Phiếu đã thay đổi. Hãy tải lại.");
    }

    private static string Fingerprint(StockDocument doc) => Fingerprint(new StockDocumentInput(doc.RequestId,
        doc.Kind, doc.WarehouseId, doc.DestinationId, doc.Note,
        doc.Lines.Select(x => new StockLineInput(x.ProductId, x.EnteredQuantity ?? x.Quantity, x.EnteredUnitCost ?? x.UnitCost, x.UnitId)).ToArray()));

    private static string Fingerprint(StockDocumentInput input) => DocumentFingerprint.Compute(new
    {
        input.Kind, input.WarehouseId, input.DestinationId, Note = CatalogRules.OptionalText(input.Note),
        Lines = input.Lines.OrderBy(x => x.ProductId).Select(LineFingerprint).ToArray()
    });

    private static object LineFingerprint(StockLineInput line)
    {
        if (LotService.Normalize(line.Lots) is null && line.Barcode is null)
            return line.UnitId is null ? new { line.ProductId, line.Quantity, line.UnitCost } :
                new { line.ProductId, line.Quantity, line.UnitCost, line.UnitId };
        return new { line.ProductId, line.Quantity, line.UnitCost, line.UnitId, Lots = LotService.Normalize(line.Lots), line.Barcode };
    }

    public async Task<StockDocumentResponse> ReverseAsync(int id, RequestActor actor, CancellationToken ct, bool linked = false)
    {
        await using var transaction = linked ? null : await db.BeginDocumentWriteAsync(ct);
        var original = await LoadAsync(id, ct);
        // Read the source first: an in-flight order posting may not have inserted its source link yet.
        if (!linked && await db.OrderFulfillments.AnyAsync(x => x.StockDocumentId == id, ct))
            throw ErpException.Conflict("linked_document", "Đảo phiếu từ đơn hàng nguồn để đối soát công nợ.");
        if (original.Status == StockStatus.Reversed)
        {
            var existing = await db.StockDocuments.Where(x => x.ReversesId == id).Select(x => x.Id).SingleAsync(ct);
            return await DetailAsync(existing, ct);
        }
        original.MarkReversed();
        var prior = await db.StockMovements.AsNoTracking().Where(x => x.DocumentId == id).ToArrayAsync(ct);
        var warehouseIds = original.DestinationId is { } dest ? new[] { original.WarehouseId, dest } : new[] { original.WarehouseId };
        var productIds = original.Lines.Select(x => x.ProductId).ToArray();

        // Read balances before checking the ledger. A concurrent write after either read invalidates the balance rowversion.
        var balances = await LoadBalancesAsync(warehouseIds, productIds, ct);
        var latest = await db.StockMovements.Where(x => warehouseIds.Contains(x.WarehouseId) && productIds.Contains(x.ProductId))
            .GroupBy(x => new { x.WarehouseId, x.ProductId })
            .Select(group => new { group.Key.WarehouseId, group.Key.ProductId, Last = group.Max(x => x.Id) })
            .ToDictionaryAsync(x => (x.WarehouseId, x.ProductId), x => x.Last, ct);
        if (prior.Any(x => latest[(x.WarehouseId, x.ProductId)] != x.Id))
        {
            throw ErpException.Conflict("later_stock_movement", "Có biến động kho mới hơn. Hãy điều chỉnh tồn kho hiện tại.");
        }

        var stamp = clock.GetUtcNow().UtcDateTime;
        var reversal = new StockDocument
        {
            RequestId = Guid.NewGuid(),
            Kind = StockKind.Reversal,
            WarehouseId = original.WarehouseId,
            DestinationId = original.DestinationId,
            ReversesId = original.Id,
            CreatedAtUtc = stamp,
            Note = "Đảo chứng từ " + DocumentNumber(original.Kind, original.Id),
            Lines = original.Lines.Select(x => new StockLine
            {
                ProductId = x.ProductId,
                Sku = x.Sku,
                ProductName = x.ProductName,
                Quantity = x.Quantity,
                UnitCost = x.UnitCost
                ,UnitId = x.UnitId, BaseUnitId = x.BaseUnitId, UnitName = x.UnitName, UnitFactor = x.UnitFactor,
                EnteredQuantity = x.EnteredQuantity, EnteredUnitCost = x.EnteredUnitCost
            }).ToList()
        };
        reversal.Post(stamp);
        db.StockDocuments.Add(reversal);
        await db.SaveChangesAsync(ct);
        await new LotService(db, clock).ReverseAsync(original, reversal, balances, stamp, ct);
        foreach (var entry in prior)
        {
            var balance = balances[(entry.WarehouseId, entry.ProductId)];
            var previousCost = balance.AverageCost;
            balance.Reverse(entry.QuantityDelta, entry.PreviousAverageCost);
            RecordMovement(reversal, balance, -entry.QuantityDelta, entry.UnitCost, previousCost, stamp);
        }
        Audit(original, actor, "ReverseStockDocument");
        await db.SaveChangesAsync(ct);
        var detail = await DetailAsync(reversal.Id, ct);
        if (transaction is not null) await transaction.CommitAsync(ct);
        return detail;
    }

    public async Task<Page<StockMovementRow>> HistoryAsync(Guid? warehouseId, Guid? productId, int page, int size, CancellationToken ct)
    {
        var query = from entry in db.StockMovements.AsNoTracking()
                    join warehouse in db.Lookups on entry.WarehouseId equals warehouse.Id
                    join product in db.Products on entry.ProductId equals product.Id
                    where (warehouseId == null || entry.WarehouseId == warehouseId) &&
                        (productId == null || entry.ProductId == productId)
                    select new { entry, warehouse.Name, product.Sku };
        var total = await query.CountAsync(ct);
        var data = await query.OrderByDescending(x => x.entry.Id).Skip((page - 1) * size).Take(size)
            .Select(x => new StockMovementRow(x.entry.Id, x.entry.DocumentId, DocumentNumber(x.entry.Document.Kind, x.entry.DocumentId),
                x.entry.WarehouseId, x.Name, x.entry.ProductId, x.Sku, x.entry.QuantityDelta, x.entry.UnitCost,
                x.entry.BalanceAfter, new DateTimeOffset(x.entry.PostedAtUtc, TimeSpan.Zero))).ToListAsync(ct);
        return new Page<StockMovementRow>(data, page, size, total);
    }

    public Task<StockProductOption[]> ProductOptionsAsync(CancellationToken ct) =>
        db.Products.Where(x => x.IsActive).OrderBy(x => x.Sku)
            .Select(x => new StockProductOption(x.Id, x.Sku, x.Name, x.PurchasePrice, x.SalePrice)).ToArrayAsync(ct);

    private async Task<StockDocument> LoadAsync(int id, CancellationToken ct) =>
        await db.StockDocuments.Include(x => x.Lines).SingleOrDefaultAsync(x => x.Id == id, ct)
        ?? throw ErpException.Missing("stock_document_missing", "Không tìm thấy chứng từ kho.");

    private async Task<(Dictionary<Guid, Product> Products, Guid[] Warehouses)> ActiveRecordsAsync(
        Guid origin, Guid? destination, Guid[] productIds, CancellationToken ct)
    {
        Guid[] warehouseIds = destination is { } other ? [origin, other] : [origin];
        var warehouseCount = await db.Lookups.CountAsync(x => x.Kind == LookupKind.Warehouse &&
            x.IsActive && warehouseIds.Contains(x.Id), ct);
        var products = await db.Products.FromSqlRaw("SELECT * FROM catalog.Products WITH(HOLDLOCK)").AsNoTracking().Where(x => productIds.Contains(x.Id) && x.IsActive)
            .ToDictionaryAsync(x => x.Id, ct);
        if (warehouseCount != warehouseIds.Length || products.Count != productIds.Length)
        {
            throw ErpException.Invalid("inactive_stock_reference", "Chọn kho và sản phẩm đang sử dụng.");
        }
        return (products, warehouseIds);
    }

    private async Task<Dictionary<(Guid Warehouse, Guid Product), StockBalance>> LoadBalancesAsync(
        Guid[] warehouses, Guid[] products, CancellationToken ct)
    {
        foreach (var warehouse in warehouses.Order())
            foreach (var product in products.Order())
                await db.Database.ExecuteSqlInterpolatedAsync($"SELECT ProductId FROM inventory.Balances WITH (UPDLOCK,HOLDLOCK) WHERE WarehouseId={warehouse} AND ProductId={product}", ct);
        return await db.StockBalances.Where(x => warehouses.Contains(x.WarehouseId) && products.Contains(x.ProductId))
            .ToDictionaryAsync(x => (x.WarehouseId, x.ProductId), ct);
    }

    private StockBalance Balance(Guid warehouse, Guid product, Dictionary<(Guid, Guid), StockBalance> balances)
    {
        if (!balances.TryGetValue((warehouse, product), out var balance))
        {
            balance = new StockBalance { WarehouseId = warehouse, ProductId = product };
            db.StockBalances.Add(balance);
            balances.Add((warehouse, product), balance);
        }
        return balance;
    }

    private decimal Apply(StockDocument doc, StockBalance balance, decimal delta, decimal receiptCost, DateTime stamp)
    {
        if (delta == 0) return 0;
        var previousCost = balance.AverageCost;
        var unitCost = receiptCost;
        if (delta > 0) balance.Receive(delta, receiptCost);
        else unitCost = balance.Issue(-delta);
        RecordMovement(doc, balance, delta, unitCost, previousCost, stamp);
        return unitCost;
    }

    private void RecordMovement(StockDocument doc, StockBalance balance, decimal delta, decimal unitCost, decimal previousCost,
        DateTime stamp) => db.StockMovements.Add(new StockMovement
        {
            Document = doc,
            WarehouseId = balance.WarehouseId,
            ProductId = balance.ProductId,
            QuantityDelta = delta,
            UnitCost = unitCost,
            PreviousAverageCost = previousCost,
            BalanceAfter = balance.OnHand,
            PostedAtUtc = stamp
        });

    private void Audit(StockDocument doc, RequestActor actor, string action, string? inputVersion = null) =>
        db.AuditEntries.Add(AuditEntry.Create(actor, clock.GetUtcNow().UtcDateTime, action,
            "StockDocument", doc.Id.ToString(), after: doc.Status.ToString(), inputVersion: inputVersion));

    private static void Validate(StockDocumentInput input)
    {
        if (input.RequestId == Guid.Empty || input.WarehouseId == Guid.Empty ||
            input.Note?.Length > 300 || input.Lines is not { Length: >= 1 and <= 50 } ||
            input.Lines.Any(x => x is null || x.ProductId == Guid.Empty))
        {
            throw ErpException.Invalid("invalid_document", "Chọn kho và từ 1 đến 50 dòng sản phẩm.");
        }
        if (!Enum.IsDefined(input.Kind) || input.Kind == StockKind.Reversal ||
            (input.Kind != StockKind.Transfer && input.DestinationId is not null) ||
            (input.Kind == StockKind.Transfer && (input.DestinationId is null || input.DestinationId == input.WarehouseId)))
        {
            throw ErpException.Invalid("invalid_stock_kind", "Loại chứng từ hoặc kho đích không hợp lệ.");
        }
        if (input.Lines.Select(x => x.ProductId).Distinct().Count() != input.Lines.Length)
        {
            throw ErpException.Invalid("duplicate_stock_line", "Mỗi sản phẩm chỉ xuất hiện một lần trên phiếu.");
        }
        if (input.Kind is StockKind.Adjustment or StockKind.Count && string.IsNullOrWhiteSpace(input.Note))
        {
            throw ErpException.Invalid("missing_reason", "Nhập lý do điều chỉnh hoặc kiểm kê.");
        }
        foreach (var line in input.Lines)
        {
            if (input.Kind == StockKind.Count) CatalogRules.NonNegative(line.Quantity);
            else StockBalance.RequirePositive(input.Kind == StockKind.Adjustment ? Math.Abs(line.Quantity) : line.Quantity);
            if (input.Kind == StockKind.Receipt && line.UnitCost is null)
            {
                throw ErpException.Invalid("unit_cost_required", "Nhập giá vốn cho từng dòng hàng nhập.");
            }
            if (line.UnitCost is { } cost)
            {
                if (input.Kind is StockKind.Issue or StockKind.Transfer)
                {
                    throw ErpException.Invalid("unit_cost_computed", "Giá vốn xuất kho được xác định khi ghi sổ.");
                }
                CatalogRules.NonNegative(cost);
            }
        }
    }

    internal static string DocumentNumber(StockKind kind, int id)
    {
        var prefix = kind switch
        {
            StockKind.Receipt => "PN",
            StockKind.Issue => "PX",
            StockKind.Transfer => "CK",
            StockKind.Adjustment => "DC",
            StockKind.Count => "KK",
            _ => "DA"
        };
        return $"{prefix}-{id:000000}";
    }

    private static readonly Expression<Func<StockDocument, StockDocumentRow>> RowProjection = row =>
        new StockDocumentRow(row.Id, DocumentNumber(row.Kind, row.Id), row.Kind, row.Status,
            row.WarehouseId, row.Warehouse.Name, row.Destination == null ? null : row.Destination.Name,
            new DateTimeOffset(row.CreatedAtUtc, TimeSpan.Zero),
            row.PostedAtUtc == null ? null : new DateTimeOffset(row.PostedAtUtc.Value, TimeSpan.Zero), row.ReversesId, row.Version);
}

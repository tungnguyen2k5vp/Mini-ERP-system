using System.Data;
using Microsoft.EntityFrameworkCore;
using MiniErp.Application;
using MiniErp.Application.Inventory;
using MiniErp.Application.Reporting;
using MiniErp.Domain;
using MiniErp.Domain.Catalog;
using MiniErp.Domain.Inventory;
using MiniErp.Domain.Orders;
using MiniErp.Infrastructure.Persistence;

namespace MiniErp.Infrastructure.Inventory;

public sealed class LotService(ErpDbContext db, TimeProvider clock)
{
    // ponytail: one count can cover 1,000 positive lots. Add paged count sessions before raising this limit.
    private const int MaximumCountLots = 1_000;

    public async Task<LotPage> ListAsync(Guid? lotId, Guid? warehouseId, Guid? productId, string? search, string? expiryState,
        DateOnly? untilDate, bool positiveOnly, int page, int pageSize, CancellationToken ct)
    {
        var today = BusinessCalendar.DateAt(clock.GetUtcNow().UtcDateTime);
        var until = untilDate ?? today.AddDays(30);
        if (until.DayNumber - today.DayNumber is < 0 or > 365 || search?.Length > 100 ||
            expiryState is not (null or "expired" or "expiring" or "valid" or "undated"))
            throw ErpException.Invalid("invalid_lot_filter", "Chọn trạng thái hạn dùng và ngày trong vòng 365 ngày kể từ hôm nay.");
        var term = CatalogRules.OptionalText(search);
        var lotTerm = term?.ToUpperInvariant();
        await using var read = await db.BeginDocumentReadAsync(ct);
        var query = from position in db.Set<LotBalance>().AsNoTracking()
                    join product in db.Products on position.ProductId equals product.Id
                    join warehouse in db.Lookups on position.WarehouseId equals warehouse.Id
                    let expiry = position.Lot.ExpiryDate
                    let state = expiry == null ? "undated" : expiry < today ? "expired" : expiry <= until ? "expiring" : "valid"
                    where warehouse.Kind == LookupKind.Warehouse && (lotId == null || position.LotId == lotId) &&
                        (warehouseId == null || position.WarehouseId == warehouseId) && (productId == null || position.ProductId == productId) &&
                        (!positiveOnly || position.OnHand > 0) && (expiryState == null || state == expiryState) &&
                        (lotTerm == null || position.Lot.Code.Contains(lotTerm) || product.Sku.Contains(term!) || product.Name.Contains(term!))
                    select new { position, product.Sku, ProductName = product.Name, WarehouseName = warehouse.Name, state };
        var total = await query.CountAsync(ct);
        var rows = await query.OrderBy(x => x.position.Lot.ExpiryDate == null).ThenBy(x => x.position.Lot.ExpiryDate)
            .ThenBy(x => x.position.LotId).ThenBy(x => x.position.WarehouseId).Skip((page - 1) * pageSize).Take(pageSize)
            .Select(x => new { x.position.LotId, x.position.ProductId, x.Sku, x.ProductName, x.position.Lot.Code,
                x.position.Lot.ManufactureDate, x.position.Lot.ExpiryDate, x.position.WarehouseId, x.WarehouseName, x.position.OnHand,
                x.state, x.position.Version }).ToArrayAsync(ct);
        if (read is not null) await read.CommitAsync(ct);
        return new(rows.Select(x => new LotBalanceRow(x.LotId, x.ProductId, x.Sku, x.ProductName, x.Code,
            x.ManufactureDate, x.ExpiryDate, x.WarehouseId, x.WarehouseName, x.OnHand, x.state, Convert.ToBase64String(x.Version))).ToArray(),
            page, pageSize, total, today);
    }

    public async Task<Page<LotMovementRow>> MovementsAsync(Guid lotId, Guid? warehouseId, int page, int pageSize, CancellationToken ct)
    {
        await using var read = await db.BeginDocumentReadAsync(ct);
        if (!await db.Set<InventoryLot>().AnyAsync(x => x.Id == lotId, ct))
            throw ErpException.Missing("lot_missing", "Không tìm thấy lô.");
        var query = from movement in db.Set<LotMovement>().AsNoTracking()
                    join doc in db.StockDocuments on movement.DocumentId equals doc.Id
                    join warehouse in db.Lookups on movement.WarehouseId equals warehouse.Id
                    where movement.LotId == lotId && (warehouseId == null || movement.WarehouseId == warehouseId)
                    select new { movement, doc.Kind, warehouse.Name };
        var total = await query.CountAsync(ct);
        var rows = await query.OrderByDescending(x => x.movement.Id).Skip((page - 1) * pageSize).Take(pageSize).ToArrayAsync(ct);
        if (read is not null) await read.CommitAsync(ct);
        return new(rows.Select(x => new LotMovementRow(x.movement.Id, x.movement.DocumentId, x.Kind, StockService.DocumentNumber(x.Kind, x.movement.DocumentId),
            x.movement.WarehouseId, x.Name, x.movement.QuantityDelta, x.movement.BalanceAfter,
            DateTime.SpecifyKind(x.movement.PostedAtUtc, DateTimeKind.Utc))).ToArray(), page, pageSize, total);
    }

    public async Task<LotTrackingStatus> StatusAsync(Guid productId, CancellationToken ct)
    {
        if (!await db.Products.AnyAsync(x => x.Id == productId, ct))
            throw ErpException.Missing("product_missing", "Không tìm thấy sản phẩm.");
        var enabled = await db.Set<LotTracking>().AsNoTracking().SingleOrDefaultAsync(x => x.ProductId == productId, ct);
        return new(productId, enabled is not null, enabled is null ? null : DateTime.SpecifyKind(enabled.EnabledAtUtc, DateTimeKind.Utc));
    }

    public async Task<LotTrackingStatus> EnableAsync(Guid productId, RequestActor actor, CancellationToken ct)
    {
        if (db.ChangeTracker.HasChanges()) throw new InvalidOperationException("Save pending changes before enabling lot tracking.");
        db.ChangeTracker.Clear();
        await using var tx = new DocumentTransaction(db, await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct));
        await db.LockDocumentRequestAsync("MiniErp.LotTracking", ct);
        var active = await db.Products.FromSqlInterpolated($"SELECT * FROM catalog.Products WITH (XLOCK,HOLDLOCK) WHERE Id={productId}")
            .Select(x => (bool?)x.IsActive).SingleOrDefaultAsync(ct)
            ?? throw ErpException.Missing("product_missing", "Không tìm thấy sản phẩm.");
        var enabledAt = await db.Set<LotTracking>().AsNoTracking().Where(x => x.ProductId == productId)
            .Select(x => (DateTime?)x.EnabledAtUtc).SingleOrDefaultAsync(ct);
        if (enabledAt is null)
        {
            if (!active ||
                await db.StockBalances.AnyAsync(x => x.ProductId == productId && (x.OnHand != 0 || x.Reserved != 0), ct) ||
                await db.Orders.AnyAsync(x => (x.Status == OrderStatus.Draft || x.Status == OrderStatus.PendingApproval ||
                    x.Status == OrderStatus.Approved || x.Status == OrderStatus.Partial || x.Status == OrderStatus.ReturnedForRevision) &&
                    x.Lines.Any(l => l.ProductId == productId), ct) ||
                await db.StockDocuments.AnyAsync(x => x.Status == StockStatus.Draft && x.Lines.Any(l => l.ProductId == productId), ct))
                throw ErpException.Conflict("lot_tracking_in_use", "Cần sản phẩm đang dùng, tồn và giữ hàng bằng 0, không có đơn mở hoặc phiếu kho nháp.");
            var stamp = clock.GetUtcNow().UtcDateTime;
            db.Add(new LotTracking { ProductId = productId, EnabledAtUtc = stamp });
            db.AuditEntries.Add(AuditEntry.Change(actor, stamp, "EnableLotTracking", "Product", productId.ToString("D"), null,
                new { IsLotTracked = true }));
            await db.SaveChangesAsync(ct);
            enabledAt = stamp;
        }
        await tx.CommitAsync(ct);
        return new(productId, true, DateTime.SpecifyKind(enabledAt.Value, DateTimeKind.Utc));
    }

    public static StockLotInput[]? Normalize(StockLotInput[]? lots)
    {
        if (lots is not { Length: > 0 }) return null;
        if (lots.Length > MaximumCountLots)
            throw ErpException.Invalid("too_many_lot_allocations", "Mỗi dòng kiểm kê hỗ trợ tối đa 1000 lô.");
        var normalized = lots.Select(x =>
        {
            if (x is null || x.ManufactureDate > x.ExpiryDate)
                throw ErpException.Invalid("invalid_lot_dates", "Ngày sản xuất của lô phải trước hoặc bằng hạn dùng.");
            return x with { LotCode = InventoryLot.NormalizeCode(x.LotCode), Quantity = CatalogRules.NonNegative(x.Quantity) };
        }).OrderBy(x => x.LotCode, StringComparer.Ordinal).ToArray();
        if (normalized.Select(x => x.LotCode).Distinct(StringComparer.Ordinal).Count() != normalized.Length)
            throw ErpException.Invalid("duplicate_lot", "Mỗi mã lô chỉ được nhập một lần trên một dòng sản phẩm.");
        return normalized;
    }

    public Task DeleteDraftAsync(int documentId, CancellationToken ct) =>
        db.Set<StockLotAllocation>().Where(x => x.DocumentId == documentId).ExecuteDeleteAsync(ct);

    public async Task SaveDraftAsync(StockDocument doc, IReadOnlyDictionary<Guid, StockLotInput[]?> inputs, CancellationToken ct, bool isReturn = false)
    {
        RequireTransaction();
        var products = doc.Lines.Select(x => x.ProductId).ToArray();
        var tracked = (await db.Set<LotTracking>().Where(x => products.Contains(x.ProductId)).Select(x => x.ProductId).ToArrayAsync(ct)).ToHashSet();
        var today = BusinessCalendar.DateAt(clock.GetUtcNow().UtcDateTime);
        foreach (var line in doc.Lines)
        {
            var lots = Normalize(inputs.GetValueOrDefault(line.ProductId));
            if (!tracked.Contains(line.ProductId))
            {
                if (lots is not null) throw ErpException.Invalid("lot_tracking_disabled", "Sản phẩm chưa bật quản lý lô.");
                continue;
            }
            ValidateAllocation(doc.Kind, line.Quantity, lots, isReturn, today);
            if (lots is not null)
                db.AddRange(lots.Select(x => new StockLotAllocation { DocumentId = doc.Id, ProductId = line.ProductId, LotCode = x.LotCode,
                    Quantity = x.Quantity, ManufactureDate = x.ManufactureDate, ExpiryDate = x.ExpiryDate }));
        }
    }

    public async Task<Dictionary<Guid, StockLotRow[]>> DocumentLotsAsync(int documentId, bool posted, CancellationToken ct)
    {
        var allocated = await db.Set<StockLotAllocation>().AsNoTracking().Where(x => x.DocumentId == documentId)
            .OrderBy(x => x.LotCode).ToArrayAsync(ct);
        if (!posted)
            return allocated.GroupBy(x => x.ProductId).ToDictionary(g => g.Key, g => g.Select(x =>
                new StockLotRow(null, x.LotCode, x.Quantity, x.ManufactureDate, x.ExpiryDate)).ToArray());
        var rows = await (from movement in db.Set<LotMovement>().AsNoTracking()
                          join lot in db.Set<InventoryLot>() on movement.LotId equals lot.Id
                          where movement.DocumentId == documentId
                          orderby movement.Id
                          select new { movement.ProductId, Row = new StockLotRow(lot.Id, lot.Code, Math.Abs(movement.QuantityDelta),
                              lot.ManufactureDate, lot.ExpiryDate, movement.WarehouseId, movement.QuantityDelta) }).ToArrayAsync(ct);
        var result = rows.GroupBy(x => x.ProductId).ToDictionary(g => g.Key, g => g.Select(x => x.Row).ToArray());
        if (allocated.Length == 0) return result;
        var document = await db.StockDocuments.AsNoTracking().Where(x => x.Id == documentId).Select(x => new { x.Kind, x.WarehouseId }).SingleAsync(ct);
        if (document.Kind != StockKind.Count) return result;

        var identity = await (from allocation in db.Set<StockLotAllocation>()
                              join lot in db.Set<InventoryLot>().AsNoTracking() on new { allocation.ProductId, Code = allocation.LotCode }
                                  equals new { lot.ProductId, lot.Code }
                              where allocation.DocumentId == documentId
                              select lot).ToArrayAsync(ct);
        var byCode = identity.ToDictionary(x => (x.ProductId, x.Code));
        foreach (var group in allocated.GroupBy(x => x.ProductId))
        {
            var changes = result.GetValueOrDefault(group.Key)?.ToDictionary(x => x.LotCode) ?? [];
            result[group.Key] = group.Select(x =>
            {
                var lot = byCode[(x.ProductId, x.LotCode)];
                return new StockLotRow(lot.Id, lot.Code, x.Quantity, lot.ManufactureDate, lot.ExpiryDate, document.WarehouseId,
                    changes.GetValueOrDefault(x.LotCode)?.QuantityDelta ?? 0m);
            }).ToArray();
        }
        return result;
    }

    public async Task EnsureReservationAsync(StockBalance balance, decimal additional, CancellationToken ct)
    {
        RequireTransaction();
        if (!await db.Set<LotTracking>().AnyAsync(x => x.ProductId == balance.ProductId, ct)) return;
        var today = BusinessCalendar.DateAt(clock.GetUtcNow().UtcDateTime);
        var positions = await PositionsAsync(balance.WarehouseId, balance.ProductId, ct);
        MatchAggregate(balance, positions);
        RequireUsable(positions.Where(x => x.Lot.IsUsableOn(today)).Sum(x => x.OnHand), balance.Reserved + additional);
    }

    public async Task<bool> PostLineAsync(StockDocument doc, StockLine line, StockBalance source, StockBalance? destination,
        decimal delta, DateTime stamp, CancellationToken ct, int? returnOrderId = null)
    {
        RequireTransaction();
        if (!await db.Set<LotTracking>().AnyAsync(x => x.ProductId == line.ProductId, ct)) return false;
        var today = BusinessCalendar.DateAt(stamp);
        var input = await db.Set<StockLotAllocation>().AsNoTracking().Where(x => x.DocumentId == doc.Id && x.ProductId == line.ProductId)
            .OrderBy(x => x.LotCode).Select(x => new StockLotInput(x.LotCode, x.Quantity, x.ManufactureDate, x.ExpiryDate)).ToArrayAsync(ct);
        ValidateAllocation(doc.Kind, line.Quantity, input.Length == 0 ? null : input, returnOrderId is not null, today);
        var positions = await PositionsAsync(source.WarehouseId, source.ProductId, ct, codes: input.Select(x => x.LotCode).ToArray());
        MatchAggregate(source, positions);
        var sourceByCode = positions.ToDictionary(x => x.Lot.Code, StringComparer.Ordinal);
        var sourceUsable = positions.Where(x => x.Lot.IsUsableOn(today)).Sum(x => x.OnHand);
        var affected = new List<(LotBalance Position, decimal Delta)>();
        if (returnOrderId is null && (doc.Kind is StockKind.Issue or StockKind.Transfer))
        {
            var left = -delta;
            RequireUsable(sourceUsable, left + source.Reserved);
            foreach (var position in positions.Where(x => x.OnHand > 0 && x.Lot.IsUsableOn(today))
                .OrderBy(x => x.Lot.ExpiryDate is null).ThenBy(x => x.Lot.ExpiryDate).ThenBy(x => x.LotId))
            {
                var quantity = Math.Min(left, position.OnHand);
                affected.Add((position, -quantity));
                left -= quantity;
                if (left == 0) break;
            }
        }
        else
        {
            if (doc.Kind == StockKind.Count)
            {
                var counted = input.Select(x => x.LotCode).ToHashSet(StringComparer.Ordinal);
                if (positions.Any(p => p.OnHand > 0 && !counted.Contains(p.Lot.Code)))
                    throw ErpException.Conflict("lot_count_incomplete", "Ghi số đếm của tất cả lô còn tồn tại kho, kể cả lô đếm được 0.");
            }
            var allowance = returnOrderId is { } order
                ? await ReturnCapacityAsync(order, source.WarehouseId, source.ProductId, delta < 0, ct) : null;
            foreach (var allocation in input)
            {
                var position = sourceByCode.GetValueOrDefault(allocation.LotCode);
                if (position is null)
                {
                    if (returnOrderId is null && delta < 0 && doc.Kind != StockKind.Count)
                        throw ErpException.Conflict("insufficient_lot_stock", "Số lượng của lô không đủ tại kho.");
                    var canCreate = returnOrderId is null && (delta >= 0 || doc.Kind == StockKind.Count);
                    var lot = await ResolveLotAsync(source.ProductId, allocation, canCreate, ct);
                    if (allowance is not null && allocation.Quantity > allowance.GetValueOrDefault(lot.Id))
                        throw NoReturnEvidence();
                    if (delta < 0 && doc.Kind != StockKind.Count)
                        throw ErpException.Conflict("insufficient_lot_stock", "Số lượng của lô không đủ tại kho.");
                    position = AddPosition(source, lot);
                }
                else
                {
                    RequireDates(position.Lot, allocation);
                    if (allowance is not null && allocation.Quantity > allowance.GetValueOrDefault(position.LotId))
                        throw NoReturnEvidence();
                }
                var change = doc.Kind == StockKind.Count ? allocation.Quantity - position.OnHand
                    : delta < 0 ? -allocation.Quantity : allocation.Quantity;
                affected.Add((position, change));
            }
        }

        if (affected.Sum(x => x.Delta) != delta)
            throw ErpException.Conflict("lot_balance_mismatch", "Số lượng biến động từng lô không khớp số lượng tại kho.");
        var usableChange = affected.Where(x => x.Position.Lot.IsUsableOn(today)).Sum(x => x.Delta);
        if (usableChange < 0) RequireUsable(sourceUsable + usableChange, source.Reserved);
        foreach (var item in affected) Apply(doc.Id, item.Position, item.Delta, stamp);
        RequireCountCapacity(source);
        if (destination is not null)
        {
            var incoming = await PositionsAsync(destination.WarehouseId, destination.ProductId, ct, ids: affected.Select(x => x.Position.LotId).ToArray());
            MatchAggregate(destination, incoming);
            var byId = incoming.ToDictionary(x => x.LotId);
            foreach (var item in affected)
                Apply(doc.Id, byId.GetValueOrDefault(item.Position.LotId) ?? AddPosition(destination, item.Position.Lot), -item.Delta, stamp);
            RequireCountCapacity(destination);
        }
        return affected.Any(x => x.Delta != 0 || db.Entry(x.Position).State == EntityState.Added);
    }

    public async Task ReverseAsync(StockDocument original, StockDocument reversal, IReadOnlyDictionary<(Guid, Guid), StockBalance> balances,
        DateTime stamp, CancellationToken ct, IReadOnlyDictionary<Guid, decimal>? projectedReservations = null)
    {
        RequireTransaction();
        var products = original.Lines.Select(x => x.ProductId).ToArray();
        var enabled = await db.Set<LotTracking>().Where(x => products.Contains(x.ProductId)).Select(x => x.ProductId).ToArrayAsync(ct);
        if (enabled.Length == 0) return;
        var movements = await db.Set<LotMovement>().AsNoTracking().Where(x => x.DocumentId == original.Id).ToArrayAsync(ct);
        var aggregate = await db.StockMovements.AsNoTracking().Where(x => x.DocumentId == original.Id && enabled.Contains(x.ProductId))
            .ToDictionaryAsync(x => (x.WarehouseId, x.ProductId), x => x.QuantityDelta, ct);
        var lotDeltas = movements.GroupBy(x => (x.WarehouseId, x.ProductId)).ToDictionary(x => x.Key, x => x.Sum(m => m.QuantityDelta));
        if (aggregate.Keys.Concat(lotDeltas.Keys).Distinct().Any(key => aggregate.GetValueOrDefault(key) != lotDeltas.GetValueOrDefault(key)))
            throw ErpException.Conflict("lot_legacy_reversal", "Biến động gốc thiếu chi tiết lô tương ứng. Dùng phiếu điều chỉnh có thông tin lô.");
        var today = BusinessCalendar.DateAt(stamp);
        foreach (var group in movements.GroupBy(x => (x.WarehouseId, x.ProductId)))
        {
            var source = balances[group.Key];
            var positions = await PositionsAsync(source.WarehouseId, source.ProductId, ct, ids: group.Select(x => x.LotId).ToArray());
            MatchAggregate(source, positions);
            var originalLast = group.Max(x => x.Id);
            if (await db.Set<LotMovement>().AnyAsync(x => x.WarehouseId == source.WarehouseId && x.ProductId == source.ProductId && x.Id > originalLast, ct))
                throw ErpException.Conflict("later_lot_movement", "Có biến động lô mới hơn. Hãy điều chỉnh tồn hiện tại.");
            var byId = positions.ToDictionary(x => x.LotId);
            decimal before = positions.Where(x => x.Lot.IsUsableOn(today)).Sum(x => x.OnHand);
            decimal change = -group.Where(x => byId[x.LotId].Lot.IsUsableOn(today)).Sum(x => x.QuantityDelta);
            var extra = projectedReservations?.GetValueOrDefault(source.ProductId) ?? 0;
            if (change < 0 || extra > 0) RequireUsable(before + change, source.Reserved + extra);
            foreach (var movement in group) Apply(reversal.Id, byId[movement.LotId], -movement.QuantityDelta, stamp);
            RequireCountCapacity(source);
            db.Entry(source).Property(x => x.OnHand).IsModified = true;
        }
    }

    private async Task<Dictionary<Guid, decimal>> ReturnCapacityAsync(int orderId, Guid warehouseId, Guid productId, bool purchase, CancellationToken ct)
    {
        var counts = await (from fulfillment in db.OrderFulfillments
                            join movement in db.Set<LotMovement>() on fulfillment.StockDocumentId equals movement.DocumentId
                            where fulfillment.OrderId == orderId && movement.WarehouseId == warehouseId && movement.ProductId == productId
                            group movement by movement.LotId into lot
                            select new { LotId = lot.Key, Net = lot.Sum(x => x.QuantityDelta) }).ToDictionaryAsync(x => x.LotId,
                                x => purchase ? x.Net : -x.Net, ct);
        if (counts.Count == 0) throw NoReturnEvidence();
        return counts;
    }

    private async Task<InventoryLot> ResolveLotAsync(Guid productId, StockLotInput allocation, bool canCreate, CancellationToken ct)
    {
        // Product/warehouse locks cover positions. This key-range lock also protects one global lot identity across warehouses.
        var lot = await db.Set<InventoryLot>().FromSqlInterpolated($"""
            SELECT * FROM inventory.Lots WITH (UPDLOCK,HOLDLOCK) WHERE ProductId={productId} AND Code={allocation.LotCode}
            """).SingleOrDefaultAsync(ct);
        if (lot is not null)
        {
            RequireDates(lot, allocation);
            return lot;
        }
        if (!canCreate) throw NoReturnEvidence();
        lot = new InventoryLot { ProductId = productId, Code = allocation.LotCode, ManufactureDate = allocation.ManufactureDate, ExpiryDate = allocation.ExpiryDate };
        db.Add(lot);
        return lot;
    }

    private Task<LotBalance[]> PositionsAsync(Guid warehouseId, Guid productId, CancellationToken ct,
        string[]? codes = null, Guid[]? ids = null)
    {
        var query = db.Set<LotBalance>().Where(x => x.WarehouseId == warehouseId && x.ProductId == productId);
        query = codes is { Length: > 0 } ? query.Where(x => x.OnHand > 0 || codes.Contains(x.Lot.Code))
            : ids is { Length: > 0 } ? query.Where(x => x.OnHand > 0 || ids.Contains(x.LotId))
            : query.Where(x => x.OnHand > 0);
        return query.Include(x => x.Lot).ToArrayAsync(ct);
    }

    private LotBalance AddPosition(StockBalance aggregate, InventoryLot lot)
    {
        var position = new LotBalance { WarehouseId = aggregate.WarehouseId, ProductId = aggregate.ProductId, LotId = lot.Id, Lot = lot };
        db.Add(position);
        return position;
    }

    private void Apply(int documentId, LotBalance position, decimal change, DateTime stamp)
    {
        if (change == 0) return;
        position.Apply(change);
        db.Add(new LotMovement { DocumentId = documentId, WarehouseId = position.WarehouseId, ProductId = position.ProductId,
            LotId = position.LotId, QuantityDelta = change, BalanceAfter = position.OnHand, PostedAtUtc = stamp });
    }

    private static void ValidateAllocation(StockKind operation, decimal quantity, StockLotInput[]? allocations, bool isReturn, DateOnly day)
    {
        if (operation != StockKind.Count && allocations is { Length: > 100 })
            throw ErpException.Invalid("too_many_lot_allocations", "Mỗi dòng hỗ trợ tối đa 100 lô trên phiếu nhập, điều chỉnh hoặc trả hàng.");
        if (!isReturn && (operation is StockKind.Issue or StockKind.Transfer))
        {
            if (allocations is not null) throw ErpException.Invalid("lot_uses_fefo", "Phiếu xuất và chuyển kho tự chọn lô theo hạn dùng.");
            return;
        }
        if (allocations is null && operation == StockKind.Count && quantity == 0) return;
        if (allocations is null || allocations.Sum(x => x.Quantity) != Math.Abs(quantity) ||
            (operation != StockKind.Count && allocations.Any(x => x.Quantity <= 0)))
            throw ErpException.Invalid("lot_quantity_mismatch", "Nhập các lô với tổng số lượng bằng số lượng dòng theo đơn vị cơ sở.");
        if (allocations.Any(x => x.ManufactureDate > day))
            throw ErpException.Invalid("invalid_lot_dates", "Ngày sản xuất không được sau ngày hiện tại.");
    }

    private static void RequireDates(InventoryLot lot, StockLotInput request)
    {
        if ((request.ManufactureDate is not null && request.ManufactureDate != lot.ManufactureDate) ||
            (request.ExpiryDate is not null && request.ExpiryDate != lot.ExpiryDate))
            throw ErpException.Conflict("lot_dates_immutable", "Ngày sản xuất hoặc hạn dùng không khớp thông tin đã lưu của lô.");
    }

    private static void RequireUsable(decimal usable, decimal requested)
    {
        if (usable < requested)
            throw ErpException.Conflict("insufficient_unexpired_lot_stock", "Các lô còn hạn không đủ cho số lượng xuất và giữ hàng.");
    }

    private static void MatchAggregate(StockBalance balance, IEnumerable<LotBalance> positions)
    {
        if (positions.Sum(x => x.OnHand) != balance.OnHand)
            throw ErpException.Conflict("lot_balance_mismatch", "Tổng số lượng các lô không khớp tồn kho. Hãy đối soát trước khi ghi sổ.");
    }

    private void RequireCountCapacity(StockBalance balance)
    {
        // PositionsAsync tracks all positive positions plus touched zero positions, including newly added rows.
        if (db.Set<LotBalance>().Local.Count(x => x.WarehouseId == balance.WarehouseId && x.ProductId == balance.ProductId && x.OnHand > 0) > MaximumCountLots)
            throw ErpException.Conflict("lot_capacity_exceeded", "Một sản phẩm tại mỗi kho hỗ trợ tối đa 1000 lô có tồn.");
    }

    private void RequireTransaction()
    {
        if (db.Database.CurrentTransaction is null) throw new InvalidOperationException("Lot changes require the parent stock transaction.");
    }

    private static ErpException NoReturnEvidence() => ErpException.Conflict("lot_return_unavailable",
        "Không đủ số lượng lô thực tế đã giao hoặc nhập từ đơn hàng nguồn.");
}

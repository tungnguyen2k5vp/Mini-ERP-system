using System.Data;
using System.Text.Json;
using Dapper;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using MiniErp.Application;
using MiniErp.Application.Inventory;
using MiniErp.Application.Orders;
using MiniErp.Application.Reporting;
using MiniErp.Domain;
using MiniErp.Domain.Catalog;
using MiniErp.Domain.Inventory;
using MiniErp.Domain.Orders;
using MiniErp.Infrastructure.Orders;
using MiniErp.Infrastructure.Persistence;

namespace MiniErp.Infrastructure.Inventory;

public sealed class PlanningService(ErpDbContext db, OrderService orders, TimeProvider clock)
{
    public async Task<PlanningOptions> OptionsAsync(CancellationToken ct)
    {
        var lookups = await db.Lookups.AsNoTracking().Where(x => x.Kind == LookupKind.Warehouse || x.Kind == LookupKind.Category)
            .OrderBy(x => x.Name).ThenBy(x => x.Id).Select(x => new { x.Kind, Option = new PlanningOption(x.Id, x.Name, x.IsActive) }).ToArrayAsync(ct);
        var suppliers = await db.Partners.AsNoTracking().Where(x => x.Kind == PartnerKind.Supplier).OrderBy(x => x.Name).ThenBy(x => x.Id)
            .Select(x => new PlanningOption(x.Id, x.Name, x.IsActive)).ToArrayAsync(ct);
        return new(lookups.Where(x => x.Kind == LookupKind.Warehouse).Select(x => x.Option).ToArray(),
            lookups.Where(x => x.Kind == LookupKind.Category).Select(x => x.Option).ToArray(), suppliers);
    }

    public async Task<PlanningPage> ListAsync(Guid? warehouseId, Guid? productId, Guid? categoryId, Guid? supplierId,
        string? search, DateOnly? untilDate, bool onlyShortage, string? severity, int page, int size, CancellationToken ct,
        bool onlyExcess = false)
    {
        if (severity is not (null or "none" or "low" or "critical"))
            throw ErpException.Invalid("invalid_planning_severity", "Mức thiếu tồn không hợp lệ.");
        await using var read = await db.BeginDocumentReadAsync(ct);
        var horizon = Horizon(untilDate);
        var filter = new Filters(horizon.UntilDate.ToDateTime(TimeOnly.MinValue), warehouseId, productId, categoryId,
            supplierId, CatalogRules.OptionalText(search), OnlyShortage: onlyShortage, Severity: severity, Offset: (page - 1) * size, Size: size,
            OnlyExcess: onlyExcess);
        var (rows, total) = await RowsAsync(filter, ct);
        if (read is not null) await read.CommitAsync(ct);
        return new(rows.Select(x => Row(x, horizon.BusinessDate)).ToArray(), page, size, total, horizon.AsOfUtc,
            horizon.BusinessDate, horizon.UntilDate);
    }

    public async Task<PlanningDetail> DetailAsync(Guid warehouseId, Guid productId, DateOnly? untilDate, int page, int size, CancellationToken ct)
    {
        await using var read = await db.BeginDocumentReadAsync(ct);
        var horizon = Horizon(untilDate);
        var filter = new Filters(horizon.UntilDate.ToDateTime(TimeOnly.MinValue), warehouseId, productId, Offset: (page - 1) * size, Size: size);
        var (rows, _) = await RowsAsync(filter with { Offset = 0, Size = 1 }, ct);
        var row = rows.SingleOrDefault() ?? throw ErpException.Missing("planning_pair_missing", "Không tìm thấy sản phẩm và kho đang sử dụng.");
        var (sources, total) = await SourcesAsync(filter, ct);
        if (read is not null) await read.CommitAsync(ct);
        return new(Row(row, horizon.BusinessDate), sources, total, page, size, horizon.AsOfUtc, horizon.BusinessDate, horizon.UntilDate);
    }

    public async Task<PlanningPolicy> SavePolicyAsync(Guid warehouseId, Guid productId, PlanningPolicyInput input, RequestActor actor, CancellationToken ct)
    {
        if (input.Version is not null && !ValidVersion(input.Version))
            throw ErpException.Invalid("invalid_version", "Phiên bản không hợp lệ.");
        var now = clock.GetUtcNow().UtcDateTime;
        var next = new InventoryPolicy
        {
            WarehouseId = warehouseId, ProductId = productId, Minimum = input.Minimum, Maximum = input.Maximum,
            Safety = input.Safety, ReorderPoint = input.ReorderPoint, Target = input.Target, LeadDays = input.LeadDays,
            MinimumOrderQuantity = input.MinimumOrderQuantity, PurchaseMultiple = input.PurchaseMultiple,
            PreferredSupplierId = input.PreferredSupplierId, IsActive = input.IsActive, CreatedAtUtc = now, UpdatedAtUtc = now
        };
        next.Validate();
        await using var tx = await BeginWriteAsync(ct);
        var previous = await db.Set<InventoryPolicy>().FromSqlInterpolated($"""
            SELECT * FROM inventory.Policies WITH (UPDLOCK,HOLDLOCK) WHERE WarehouseId={warehouseId} AND ProductId={productId}
            """).SingleOrDefaultAsync(ct);
        if (input.Version != (previous is null ? null : Convert.ToBase64String(previous.Version)))
            throw ErpException.Conflict("stale_version", "Chính sách đã thay đổi. Hãy tải lại.");
        if (!await db.Products.AnyAsync(x => x.Id == productId && x.IsActive, ct) ||
            !await db.Lookups.AnyAsync(x => x.Id == warehouseId && x.Kind == LookupKind.Warehouse && x.IsActive, ct))
            throw ErpException.Invalid("invalid_reference", "Chọn sản phẩm và kho đang sử dụng.");
        string? supplierName = null;
        if (input.PreferredSupplierId is { } supplierId)
            supplierName = await db.Partners.Where(x => x.Id == supplierId && x.Kind == PartnerKind.Supplier && x.IsActive)
                .Select(x => x.Name).SingleOrDefaultAsync(ct)
                ?? throw ErpException.Invalid("invalid_supplier", "Chọn nhà cung cấp đang sử dụng.");

        db.AuditEntries.Add(AuditEntry.Change(actor, now, previous is null ? "CreateInventoryPolicy" : "UpdateInventoryPolicy",
            "InventoryPolicy", $"{warehouseId:D}/{productId:D}", previous is null ? null : Terms(previous), Terms(next), inputVersion: input.Version));
        if (previous is null)
        {
            db.Add(next);
        }
        else
        {
            var entry = db.Entry(previous);
            entry.CurrentValues.SetValues(Terms(next));
            previous.UpdatedAtUtc = now;
            entry.Property(x => x.UpdatedAtUtc).IsModified = true;
        }
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return Policy(previous ?? next, supplierName);
    }

    public async Task<PlanningDraftResult> CreateDraftsAsync(PlanningDraftInput input, RequestActor actor, CancellationToken ct)
    {
        if (input.RequestId == Guid.Empty || input.Items is not { Length: >= 1 and <= 50 } ||
            input.Items.Any(x => x is null || x.WarehouseId == Guid.Empty || x.ProductId == Guid.Empty || !ValidVersion(x.ExpectedPolicyVersion)) ||
            input.Items.Select(x => (x.WarehouseId, x.ProductId)).Distinct().Count() != input.Items.Length)
            throw ErpException.Invalid("invalid_planning_draft", "Chọn từ 1 đến 50 đề xuất khác nhau với phiên bản hợp lệ.");
        foreach (var item in input.Items) StockBalance.RequirePositive(item.ExpectedRecommendationQuantity);
        var selected = input.Items.OrderBy(x => x.WarehouseId).ThenBy(x => x.ProductId).ToArray();
        var hash = DocumentFingerprint.Compute(new { input.UntilDate, Items = selected });
        await using var tx = await BeginWriteAsync(ct);
        await db.LockDocumentRequestAsync("MiniErp.Planning.PurchaseDraft", ct);
        var prior = await db.Set<PlanningBatch>().AsNoTracking().SingleOrDefaultAsync(x => x.RequestId == input.RequestId, ct);
        if (prior is not null)
        {
            if (prior.PayloadHash != hash || prior.ActorId != actor.UserId)
                throw ErpException.Conflict("request_id_conflict", "Mã yêu cầu đã dùng cho dữ liệu khác.");
            var ids = await db.Set<PlanningBatchOrder>().Where(x => x.RequestId == input.RequestId).OrderBy(x => x.OrderId)
                .Select(x => x.OrderId).ToArrayAsync(ct);
            await tx.CommitAsync(ct);
            return new(input.RequestId, ids.Select(x => new PlanningDraftOrder(x, OrderService.Number(OrderKind.Purchase, x))).ToArray());
        }

        var horizon = Horizon(input.UntilDate);
        var keys = JsonSerializer.Serialize(selected.Select(x => new { x.WarehouseId, x.ProductId }));
        var (live, _) = await RowsAsync(new Filters(horizon.UntilDate.ToDateTime(TimeOnly.MinValue), Keys: keys, Size: selected.Length), ct);
        var rows = live.Select(x => Row(x, horizon.BusinessDate)).ToDictionary(x => (x.WarehouseId, x.ProductId));
        foreach (var item in selected)
            if (!rows.TryGetValue((item.WarehouseId, item.ProductId), out var row) || row.Policy?.Version != item.ExpectedPolicyVersion ||
                row.RecommendationIssue is not null || row.RecommendationQuantity != item.ExpectedRecommendationQuantity)
                throw ErpException.Conflict("stale_recommendation", "Đề xuất đã thay đổi. Hãy tải lại trước khi lập đơn.");

        var productIds = selected.Select(x => x.ProductId).Distinct().ToArray();
        var prices = await db.Products.Where(x => productIds.Contains(x.Id)).ToDictionaryAsync(x => x.Id, x => x.PurchasePrice, ct);
        db.Add(new PlanningBatch { RequestId = input.RequestId, ActorId = actor.UserId, PayloadHash = hash,
            UntilDate = horizon.UntilDate, CreatedAtUtc = horizon.AsOfUtc });
        var drafts = new List<PlanningDraftOrder>();
        foreach (var group in selected.Select(x => rows[(x.WarehouseId, x.ProductId)])
            .GroupBy(x => (x.WarehouseId, SupplierId: x.Policy!.PreferredSupplierId!.Value, x.ExpectedReceiptDate)))
        {
            var request = new OrderInput(Guid.NewGuid(), OrderKind.Purchase, group.Key.SupplierId, group.Key.WarehouseId,
                $"Hoạch định tồn kho · {input.RequestId:D}",
                group.Select(x => new OrderLineInput(x.ProductId, x.RecommendationQuantity, prices[x.ProductId])).ToArray(),
                group.Key.ExpectedReceiptDate);
            var draft = await orders.CreateAsync(request, actor, ct, linked: true);
            drafts.Add(new(draft.Order.Id, draft.Order.Number));
            db.Add(new PlanningBatchOrder { OrderId = draft.Order.Id, RequestId = input.RequestId });
            db.AddRange(group.Select(x => new PlanningBatchItem
            {
                OrderId = draft.Order.Id, WarehouseId = x.WarehouseId, ProductId = x.ProductId, SupplierId = group.Key.SupplierId,
                Quantity = x.RecommendationQuantity, PolicyVersion = Convert.FromBase64String(x.Policy!.Version)
            }));
        }
        db.AuditEntries.Add(AuditEntry.Change(actor, horizon.AsOfUtc, "CreatePlanningDrafts", "PlanningBatch", input.RequestId.ToString("D"),
            null, new { input.UntilDate, OrderIds = drafts.Select(x => x.Id).ToArray(), ItemCount = selected.Length }));
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return new(input.RequestId, drafts.ToArray());
    }

    private static object Terms(InventoryPolicy x) => new
    {
        x.Minimum, x.Maximum, x.Safety, x.ReorderPoint, x.Target, x.LeadDays, x.MinimumOrderQuantity,
        x.PurchaseMultiple, x.PreferredSupplierId, x.IsActive
    };

    private static bool ValidVersion(string? version)
    {
        Span<byte> bytes = stackalloc byte[8];
        return version is { Length: 12 } && Convert.TryFromBase64String(version, bytes, out var length) && length == 8
            && Convert.ToBase64String(bytes) == version;
    }

    private (DateTime AsOfUtc, DateOnly BusinessDate, DateOnly UntilDate) Horizon(DateOnly? untilDate)
    {
        var now = clock.GetUtcNow().UtcDateTime;
        var today = BusinessCalendar.DateAt(now);
        var until = untilDate ?? today.AddDays(30);
        if (until.DayNumber - today.DayNumber is < 0 or > 365)
            throw ErpException.Invalid("invalid_planning_horizon", "Chọn ngày trong vòng 365 ngày kể từ hôm nay.");
        return (now, today, until);
    }

    private async Task<DocumentTransaction> BeginWriteAsync(CancellationToken ct)
    {
        if (db.ChangeTracker.HasChanges()) throw new InvalidOperationException("Save pending changes before starting planning.");
        db.ChangeTracker.Clear();
        var tx = new DocumentTransaction(db, await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct));
        try { await db.LockLotTrackingAsync(ct); return tx; }
        catch { await tx.DisposeAsync(); throw; }
    }

    private static PlanningPolicy Policy(InventoryPolicy x, string? supplierName) => new(x.Minimum, x.Maximum, x.Safety, x.ReorderPoint,
        x.Target, x.LeadDays, x.MinimumOrderQuantity, x.PurchaseMultiple, x.PreferredSupplierId, supplierName, x.IsActive,
        Convert.ToBase64String(x.Version));

    private static PlanningRow Row(PlanningData x, DateOnly businessDate)
    {
        var policy = x.Policy;
        var (quantity, issue) = policy?.Recommend(x.Projected, x.Proposed, x.SupplierActive) ?? (0m, "missing_policy");
        return new(x.WarehouseId, x.WarehouseName, x.ProductId, x.Sku, x.ProductName, x.CategoryId, x.UnitName, x.OnHand, x.Reserved,
            x.Available, x.OutstandingDemand, x.UnreservedDemand, x.Incoming, x.Proposed, x.Projected, x.MinimumStock, x.Severity,
            quantity, issue, quantity > 0 ? businessDate.AddDays(policy!.LeadDays) : null, policy is null ? null : Policy(policy, x.SupplierName));
    }

    private sealed record Filters(DateTime UntilDate, Guid? WarehouseId = null, Guid? ProductId = null, Guid? CategoryId = null,
        Guid? SupplierId = null, string? Search = null, string? Keys = null, bool OnlyShortage = false, string? Severity = null,
        int Offset = 0, int Size = 25, bool OnlyExcess = false);

    private sealed class PlanningData
    {
        public Guid WarehouseId { get; init; }
        public string WarehouseName { get; init; } = "";
        public Guid ProductId { get; init; }
        public string Sku { get; init; } = "";
        public string ProductName { get; init; } = "";
        public Guid CategoryId { get; init; }
        public string UnitName { get; init; } = "";
        public decimal OnHand { get; init; }
        public decimal Reserved { get; init; }
        public decimal Available { get; init; }
        public decimal OutstandingDemand { get; init; }
        public decimal UnreservedDemand { get; init; }
        public decimal Incoming { get; init; }
        public decimal Proposed { get; init; }
        public decimal Projected { get; init; }
        public decimal MinimumStock { get; init; }
        public string Severity { get; init; } = "";
        public string? SupplierName { get; init; }
        public bool SupplierActive { get; init; }
        public int Total { get; init; }
        public InventoryPolicy? Policy { get; set; }
    }

    private sealed class SourceData
    {
        public int OrderId { get; init; }
        public OrderStatus Status { get; init; }
        public string Kind { get; init; } = "";
        public decimal Quantity { get; init; }
        public decimal ReservedQuantity { get; init; }
        public DateTime? ExpectedDate { get; init; }
        public int Total { get; init; }
    }

    private CommandDefinition Command(string sql, Filters parameters, CancellationToken ct)
    {
        var tx = db.Database.CurrentTransaction!.GetDbTransaction();
        if (tx.IsolationLevel != IsolationLevel.Serializable)
            throw new InvalidOperationException("Inventory planning requires a serializable transaction.");
        return new CommandDefinition(sql, parameters, transaction: tx, cancellationToken: ct);
    }

    private async Task<(PlanningData[] Rows, int Total)> RowsAsync(Filters filter, CancellationToken ct)
    {
        var connection = db.Database.GetDbConnection();
        var command = Command(OpenLinesSql + PositionsSql + """
            SELECT WarehouseId,WarehouseName,ProductId,Sku,ProductName,CategoryId,UnitName,OnHand,Reserved,Available,
              OutstandingDemand,UnreservedDemand,Incoming,Proposed,Projected,MinimumStock,Severity,SupplierName,SupplierActive,
              COUNT(*) OVER() Total,PolicyWarehouseId WarehouseId,ProductId,Minimum,Maximum,Safety,ReorderPoint,Target,LeadDays,
              MinimumOrderQuantity,PurchaseMultiple,PreferredSupplierId,IsActive,Version
            FROM Positions p

            """ + PositionFilter + """
            ORDER BY p.Sku,p.ProductId,p.WarehouseName,p.WarehouseId OFFSET @Offset ROWS FETCH NEXT @Size ROWS ONLY;
            """, filter, ct);
        var rows = (await connection.QueryAsync<PlanningData, InventoryPolicy, PlanningData>(command, (row, policy) =>
        {
            row.Policy = policy;
            return row;
        }, splitOn: "WarehouseId")).ToArray();
        var total = rows.Length > 0 ? rows[0].Total : filter.Offset == 0 ? 0 :
            await connection.QuerySingleAsync<int>(Command(OpenLinesSql + PositionsSql + "SELECT COUNT(*) FROM Positions " + PositionFilter, filter, ct));
        return (rows, total);
    }

    private async Task<(PlanningSource[] Sources, int Total)> SourcesAsync(Filters filter, CancellationToken ct)
    {
        var connection = db.Database.GetDbConnection();
        var rows = (await connection.QueryAsync<SourceData>(Command(OpenLinesSql + """
            SELECT OrderId,Status,Kind,CASE WHEN Kind='reservation' THEN ReservedQuantity ELSE Quantity END Quantity,
              ReservedQuantity,ExpectedDate,COUNT(*) OVER() Total
            FROM OpenLines WHERE Kind IS NOT NULL
            ORDER BY CASE WHEN ExpectedDate IS NULL THEN 0 ELSE 1 END,ExpectedDate,OrderId
            OFFSET @Offset ROWS FETCH NEXT @Size ROWS ONLY;
            """, filter, ct))).ToArray();
        var total = rows.Length > 0 ? rows[0].Total : filter.Offset == 0 ? 0 :
            await connection.QuerySingleAsync<int>(Command(OpenLinesSql + "SELECT COUNT(*) FROM OpenLines WHERE Kind IS NOT NULL;", filter, ct));
        return (rows.Select(x => new PlanningSource(x.OrderId, OrderService.Number(x.Kind is "demand" or "reservation" ? OrderKind.Sales : OrderKind.Purchase,
            x.OrderId), x.Kind, x.Status, x.Quantity, x.ReservedQuantity, x.ExpectedDate is { } date ? DateOnly.FromDateTime(date) : null)).ToArray(), total);
    }

    private const string OpenLinesSql = """
        WITH Candidates AS (
          SELECT w.Id WarehouseId,w.Name WarehouseName,p.Id ProductId,p.Sku,p.Name ProductName,p.CategoryId,u.Name UnitName,p.MinimumStock,
            pol.WarehouseId PolicyWarehouseId,pol.Minimum,pol.Maximum,pol.Safety,pol.ReorderPoint,pol.Target,pol.LeadDays,
            pol.MinimumOrderQuantity,pol.PurchaseMultiple,pol.PreferredSupplierId,pol.IsActive,pol.Version,
            s.Name SupplierName,COALESCE(s.IsActive,CONVERT(bit,0)) SupplierActive
          FROM catalog.Products p JOIN catalog.Lookups u ON u.Id=p.UnitId AND u.Kind=2
          CROSS JOIN catalog.Lookups w
          LEFT JOIN inventory.Policies pol ON pol.WarehouseId=w.Id AND pol.ProductId=p.Id
          LEFT JOIN catalog.BusinessPartners s ON s.Id=pol.PreferredSupplierId AND s.Kind=2
          WHERE w.Kind=3 AND w.IsActive=1 AND p.IsActive=1
            AND (@WarehouseId IS NULL OR w.Id=@WarehouseId) AND (@ProductId IS NULL OR p.Id=@ProductId)
            AND (@CategoryId IS NULL OR p.CategoryId=@CategoryId) AND (@SupplierId IS NULL OR pol.PreferredSupplierId=@SupplierId)
            AND (@Search IS NULL OR CHARINDEX(@Search,p.Sku)>0 OR CHARINDEX(@Search,p.Name)>0)
            AND (@Keys IS NULL OR EXISTS (SELECT 1 FROM OPENJSON(@Keys) WITH (WarehouseId uniqueidentifier,ProductId uniqueidentifier) k
              WHERE k.WarehouseId=w.Id AND k.ProductId=p.Id))
        ), OpenLines AS (
          SELECT o.WarehouseId,l.ProductId,o.Id OrderId,o.Status,o.ExpectedDate,l.Quantity-l.FulfilledQuantity Quantity,l.ReservedQuantity,
            CASE WHEN o.Kind=2 AND (o.ExpectedDate IS NULL OR o.ExpectedDate<=CONVERT(date,@UntilDate)) THEN 'demand'
                 WHEN o.Kind=2 AND l.ReservedQuantity>0 THEN 'reservation'
                 WHEN o.Kind=1 AND o.Status IN (3,4) AND (o.ExpectedDate IS NULL OR o.ExpectedDate<=CONVERT(date,@UntilDate)) THEN 'incoming'
                 WHEN o.Kind=1 AND draft.OrderId IS NOT NULL THEN 'proposed' END Kind
          FROM orders.Orders o JOIN orders.OrderLines l ON l.OrderId=o.Id
          JOIN Candidates c ON c.WarehouseId=o.WarehouseId AND c.ProductId=l.ProductId
          LEFT JOIN inventory.PlanningBatchOrders draft ON draft.OrderId=o.Id
          WHERE o.WarehouseKind=3 AND l.Quantity>l.FulfilledQuantity AND
            ((o.Kind=2 AND o.Status IN (3,4)) OR (o.Kind=1 AND o.Status IN (1,2,3,4,8)))
        )

        """;

    // SQL Server widens SUM(decimal) to precision 38 and then loses fractional digits in arithmetic.
    private const string PositionsSql = """
        , Totals AS (
          SELECT WarehouseId,ProductId,
            CONVERT(decimal(29,4),SUM(CASE WHEN Kind='demand' THEN Quantity ELSE 0 END)) OutstandingDemand,
            CONVERT(decimal(29,4),SUM(CASE WHEN Kind='demand' AND Quantity>ReservedQuantity THEN Quantity-ReservedQuantity ELSE 0 END)) UnreservedDemand,
            CONVERT(decimal(29,4),SUM(CASE WHEN Kind='incoming' THEN Quantity ELSE 0 END)) Incoming,
            CONVERT(decimal(29,4),SUM(CASE WHEN Kind='proposed' THEN Quantity ELSE 0 END)) Proposed
          FROM OpenLines WHERE Kind IS NOT NULL GROUP BY WarehouseId,ProductId
        ), Availability AS (
          SELECT c.*,COALESCE(b.OnHand,0) OnHand,COALESCE(b.Reserved,0) Reserved,COALESCE(b.OnHand-b.Reserved,0) Available,
            COALESCE(t.OutstandingDemand,0) OutstandingDemand,COALESCE(t.UnreservedDemand,0) UnreservedDemand,
            COALESCE(t.Incoming,0) Incoming,COALESCE(t.Proposed,0) Proposed
          FROM Candidates c LEFT JOIN inventory.Balances b ON b.WarehouseId=c.WarehouseId AND b.ProductId=c.ProductId
          LEFT JOIN Totals t ON t.WarehouseId=c.WarehouseId AND t.ProductId=c.ProductId
        ), Forecast AS (
          SELECT *,Available+Incoming-UnreservedDemand Projected FROM Availability
        ), Positions AS (
          SELECT *,CASE WHEN Projected<0 OR (IsActive=1 AND Projected<Safety) THEN 'critical'
            WHEN (IsActive=1 AND Projected<=ReorderPoint) OR (COALESCE(IsActive,0)=0 AND Projected<MinimumStock) THEN 'low'
            ELSE 'none' END Severity FROM Forecast
        )

        """;

    private const string PositionFilter = """
        WHERE (@OnlyShortage=0 OR Severity<>'none') AND (@Severity IS NULL OR Severity=@Severity)
          AND (@OnlyExcess=0 OR (IsActive=1 AND OnHand>Maximum))

        """;
}

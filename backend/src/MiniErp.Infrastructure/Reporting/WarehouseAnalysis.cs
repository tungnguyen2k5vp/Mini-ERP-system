using System.Data;
using Dapper;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using MiniErp.Application.Auth;
using MiniErp.Application.Reporting;
using MiniErp.Domain;
using MiniErp.Infrastructure.Persistence;

namespace MiniErp.Infrastructure.Reporting;

public sealed class WarehouseAnalysis(ErpDbContext db, OperationsReport operations, TimeProvider clock)
{
    private static readonly BiColumn[] Balances =
    [
        new("openingQuantity", "Tồn đầu kỳ", "quantity"), new("closingQuantity", "Tồn cuối kỳ", "quantity"),
        new("liveReserved", "Giữ hàng hiện tại", "quantity"), new("liveAvailable", "Khả dụng hiện tại", "quantity"),
        new("low", "Dưới ngưỡng tồn", "count"), new("slow", "Ít luân chuyển", "count"),
        new("countDocuments", "Phiếu kiểm kê", "count"), new("countVariance", "Chênh lệch kiểm kê thuần", "quantity"),
        new("expiredLots", "Lô hết hạn còn tồn", "count"), new("expiringLots", "Lô sắp hết hạn còn tồn", "count"),
        new("expiredQuantity", "Số lượng hết hạn", "quantity"), new("expiringQuantity", "Số lượng sắp hết hạn", "quantity")
    ];

    private static readonly BiColumn[] Money =
    [
        new("openingValue", "Giá trị tồn đầu kỳ", "vnd"), new("closingValue", "Giá trị tồn cuối kỳ", "vnd")
    ];

    private static readonly BiColumn[] Turnover =
    [
        new("costOfGoods", "Giá vốn bán hàng thuần", "vnd"), new("turnover", "Vòng quay tồn kho", "ratio")
    ];

    private static readonly string[] Notes =
    [
        "Tồn đầu kỳ trước ngày bắt đầu. Tồn cuối kỳ và số lô còn hàng lấy tới mốc báo cáo theo giờ Việt Nam.",
        "Số lượng theo đơn vị cơ sở hiển thị từng SKU và kho. Giữ hàng và khả dụng lấy từ thời điểm truy vấn hiện tại.",
        "Cảnh báo thấp dùng ngưỡng hiện tại của sản phẩm; ít luân chuyển là còn tồn và không có biến động số lượng trong 90 ngày trước mốc báo cáo.",
        "Lô còn hạn tới hết ngày hạn dùng. Lô sắp hết hạn có hạn dùng trong 30 ngày kể từ ngày chốt.",
        "Kiểm kê theo chênh lệch sổ kho trong kỳ, gồm số lượng đảo. Đổi cơ cấu lô với tổng bằng 0 vẫn tính một phiếu kiểm kê gốc.",
        "Giá trị tồn dùng giá bình quân đã ghi. Vòng quay bằng giá vốn thuần chia bình quân giá trị tồn đầu/cuối; ô trống khi thiếu phân bổ giá vốn lịch sử hoặc mẫu số bằng 0. Tổng chung dùng giá vốn hóa đơn nếu toàn bộ dòng của hóa đơn nằm trong bộ lọc."
    ];

    public async Task<BiReport> RunAsync(BiFilter filter, IReadOnlySet<string> grants, CancellationToken ct)
    {
        var scope = Scope(filter, grants, source: false);
        await using var sql = new SqlConnection(db.Database.GetConnectionString());
        await sql.OpenAsync(ct);
        await using var read = await sql.BeginTransactionAsync(IsolationLevel.Serializable, ct);
        var command = new CommandDefinition(PositionsSql + LedgerSql + """
            SELECT COUNT(*) FROM #Warehouse;
            WITH InvoiceScope AS (
              SELECT i.Id,i.IsCredit,i.CostAmount,COUNT(*) MatchedLines,COUNT(l.PostedSalesCost) KnownLines,SUM(l.PostedSalesCost) MatchedCost
              FROM finance.Invoices i JOIN inventory.Documents d ON d.Id=i.StockDocumentId
              JOIN inventory.DocumentLines l ON l.DocumentId=d.Id JOIN #Positions p ON p.WarehouseId=d.WarehouseId AND p.ProductId=l.ProductId
              WHERE @Cost=1 AND i.Direction=1 AND i.IssuedAtUtc>=@From AND i.IssuedAtUtc<@Until
              GROUP BY i.Id,i.IsCredit,i.CostAmount
            ), ExactInvoiceScope AS (
              SELECT f.IsCredit,CASE WHEN f.MatchedLines=f.KnownLines THEN f.MatchedCost
                WHEN f.MatchedLines=(SELECT COUNT(*) FROM finance.Invoices i JOIN inventory.DocumentLines l ON l.DocumentId=i.StockDocumentId WHERE i.Id=f.Id)
                THEN f.CostAmount END ExactCost
              FROM InvoiceScope f
            ), CostOverview AS (
              SELECT SUM(CASE WHEN IsCredit=1 THEN -ExactCost ELSE ExactCost END) CostOfGoods,
                COUNT(CASE WHEN ExactCost IS NULL THEN 1 END) LegacyCosts FROM ExactInvoiceScope
            )
            SELECT COUNT(*) Positions,COUNT(DISTINCT ProductId) Products,SUM(Low) Low,SUM(Slow) Slow,
              SUM(CountDocuments) CountDocuments,SUM(ExpiredLots) ExpiredLots,SUM(ExpiringLots) ExpiringLots,
              SUM(OpeningValue) OpeningValue,SUM(ClosingValue) ClosingValue,
              (SELECT CostOfGoods FROM CostOverview) CostOfGoods,(SELECT LegacyCosts FROM CostOverview) LegacyCosts
            FROM #Warehouse;
            SELECT * FROM #Warehouse ORDER BY WarehouseName,Sku,WarehouseId,ProductId OFFSET @Offset ROWS FETCH NEXT @Size ROWS ONLY;
            """, scope.Parameters, read, cancellationToken: ct);
        int total;
        WarehouseRow summary;
        WarehouseRow[] rows;
        using (var result = await sql.QueryMultipleAsync(command))
        {
            total = await result.ReadSingleAsync<int>();
            summary = await result.ReadSingleAsync<WarehouseRow>();
            rows = (await result.ReadAsync<WarehouseRow>()).ToArray();
        }
        await read.CommitAsync(ct);
        BiColumn[] columns = [.. Balances, .. (scope.Money ? Money : []), .. (scope.Cost ? Turnover : [])];
        return new(columns, rows.Select(row => new BiRow($"{row.WarehouseId:D}/{row.ProductId:D}", row.Label, null,
            Values(row, columns))).ToArray(), Metrics(summary, scope), filter.Page, filter.Size, total, scope.Start, scope.End, scope.AsOfUtc, Notes);
    }

    public async Task<BiSources> SourcesAsync(BiFilter filter, IReadOnlySet<string> grants, CancellationToken ct)
    {
        var scope = Scope(filter, grants, source: true);
        await using var sql = new SqlConnection(db.Database.GetConnectionString());
        await sql.OpenAsync(ct);
        await using var read = await sql.BeginTransactionAsync(IsolationLevel.Serializable, ct);
        var command = new CommandDefinition(PositionsSql + SourcesSql, scope.Parameters, read, cancellationToken: ct);
        int total;
        BiSource[] rows;
        using (var result = await sql.QueryMultipleAsync(command))
        {
            total = await result.ReadSingleAsync<int>();
            rows = (await result.ReadAsync<BiSource>()).Select(x => x with { AtUtc = DateTime.SpecifyKind(x.AtUtc, DateTimeKind.Utc) }).ToArray();
        }
        await read.CommitAsync(ct);
        return new(rows, filter.Page, filter.Size, total, scope.Start, scope.End, scope.AsOfUtc, Notes);
    }

    private ReportScope Scope(BiFilter filter, IReadOnlySet<string> grants, bool source)
    {
        if (!grants.Contains(Permissions.ViewReports) || !grants.Contains(Permissions.ViewInventory))
            throw ErpException.Forbidden("report_forbidden", "Cần quyền báo cáo và xem tồn kho.");
        if (filter.Page is < 1 or > 100_000 || filter.Size is < 1 or > 5001 || filter.Search?.Length > 100 ||
            filter.WarehouseId == Guid.Empty || filter.ProductId == Guid.Empty || filter.CategoryId == Guid.Empty ||
            filter.Group is not (null or "position") || filter.PartnerId is not null || filter.Grain is not null)
            throw ErpException.Invalid("warehouse_report_filter", "Bộ lọc báo cáo kho không hợp lệ.");
        var warehouse = filter.WarehouseId;
        var product = filter.ProductId;
        if (filter.Key is not null)
        {
            var parts = filter.Key.Split('/', 3);
            if (!source || parts.Length != 2 || !Guid.TryParseExact(parts[0], "D", out var keyWarehouse) || keyWarehouse == Guid.Empty ||
                !Guid.TryParseExact(parts[1], "D", out var keyProduct) || keyProduct == Guid.Empty ||
                (warehouse is not null && warehouse != keyWarehouse) || (product is not null && product != keyProduct))
                throw ErpException.Invalid("warehouse_report_key", "Mã vị trí kho không hợp lệ.");
            (warehouse, product) = (keyWarehouse, keyProduct);
        }
        var (start, end) = operations.Dates(filter.From, filter.To);
        var now = clock.GetUtcNow().UtcDateTime;
        var until = BusinessCalendar.StartUtc(end.AddDays(1));
        if (until > now) until = now;
        var today = BusinessCalendar.DateAt(now);
        var cutoffDay = end < today ? end : today;
        var money = grants.Contains(Permissions.ViewSensitiveReports);
        var cost = money && grants.Contains(Permissions.ViewSales);
        var args = new DynamicParameters(new { WarehouseId = warehouse, ProductId = product, filter.CategoryId,
            Search = string.IsNullOrWhiteSpace(filter.Search) ? null : filter.Search.Trim(), Offset = (filter.Page - 1) * filter.Size,
            filter.Size, CutoffDay = cutoffDay.ToDateTime(TimeOnly.MinValue), Money = money, Cost = cost, Finance = grants.Contains(Permissions.ViewFinance) });
        args.Add("From", BusinessCalendar.StartUtc(start) < until ? BusinessCalendar.StartUtc(start) : until, DbType.DateTime2);
        args.Add("Until", until, DbType.DateTime2);
        args.Add("SlowBefore", BusinessCalendar.StartUtc(cutoffDay.AddDays(-89)), DbType.DateTime2);
        return new(start, end, until, money, cost, args);
    }

    private static Dictionary<string, decimal?> Values(WarehouseRow row, BiColumn[] columns) =>
        columns.ToDictionary(c => c.Key, c => c.Key switch
        {
            "openingQuantity" => row.OpeningQuantity, "closingQuantity" => row.ClosingQuantity,
            "liveReserved" => row.LiveReserved, "liveAvailable" => row.LiveAvailable,
            "low" => row.Low, "slow" => row.Slow, "countDocuments" => row.CountDocuments, "countVariance" => row.CountVariance,
            "expiredLots" => row.ExpiredLots, "expiringLots" => row.ExpiringLots,
            "expiredQuantity" => row.ExpiredQuantity, "expiringQuantity" => row.ExpiringQuantity,
            "openingValue" => row.OpeningValue, "closingValue" => row.ClosingValue,
            "costOfGoods" => row.LegacyCosts is > 0 ? null : row.CostOfGoods,
            _ => StockTurnover(row)
        });

    private static BiMetric[] Metrics(WarehouseRow row, ReportScope scope)
    {
        var metrics = new List<BiMetric>
        {
            new("positions", "Vị trí SKU và kho", row.Positions ?? 0, "count", "Vị trí có biến động sổ kho hoặc lô đến mốc báo cáo."),
            new("products", "SKU có dữ liệu kho", row.Products ?? 0, "count", "Số SKU khác nhau trong phạm vi lọc."),
            new("low", "Vị trí tồn thấp", row.Low ?? 0, "count", "Tồn cuối kỳ bằng hoặc thấp hơn ngưỡng sản phẩm hiện tại."),
            new("slow", "Vị trí ít luân chuyển", row.Slow ?? 0, "count", "Còn tồn và không biến động số lượng trong ít nhất 90 ngày trước mốc báo cáo."),
            new("countDocuments", "Dòng kiểm kê đã ghi", row.CountDocuments ?? 0, "count", "Dòng SKU/kho thuộc phiếu kiểm kê gốc ghi trong kỳ, kể cả chênh lệch bằng 0."),
            new("expiredLots", "Vị trí lô hết hạn", row.ExpiredLots ?? 0, "count", "Lô còn tồn tại từng kho và đã qua ngày hạn dùng tại mốc chốt."),
            new("expiringLots", "Vị trí lô sắp hết hạn", row.ExpiringLots ?? 0, "count", "Lô còn tồn tại từng kho, hạn dùng từ ngày chốt đến 30 ngày sau.")
        };
        if (scope.Money)
        {
            metrics.Add(new("openingValue", "Giá trị tồn đầu kỳ", row.OpeningValue ?? 0, "vnd", "Tổng số lượng đầu kỳ nhân giá bình quân đầu kỳ theo từng SKU và kho."));
            metrics.Add(new("closingValue", "Giá trị tồn cuối kỳ", row.ClosingValue ?? 0, "vnd", "Tổng số lượng cuối kỳ nhân giá bình quân cuối kỳ theo từng SKU và kho."));
        }
        if (scope.Cost)
        {
            metrics.Add(new("costOfGoods", "Giá vốn bán hàng thuần", row.LegacyCosts is > 0 ? null : row.CostOfGoods ?? 0, "vnd", "Giá vốn đã ghi nhận theo chứng từ bán, trừ trả hàng và các lần đảo tương ứng."));
            metrics.Add(new("turnover", "Vòng quay tồn kho", StockTurnover(row), "ratio", "Giá vốn bán hàng thuần chia trung bình giá trị tồn đầu và cuối kỳ."));
        }
        return metrics.ToArray();
    }

    private static decimal? StockTurnover(WarehouseRow row)
    {
        var denominator = ((row.OpeningValue ?? 0) + (row.ClosingValue ?? 0)) / 2;
        return denominator > 0 && row.LegacyCosts is not > 0 ? decimal.Round((row.CostOfGoods ?? 0) / denominator, 4) : null;
    }

    private sealed record ReportScope(DateOnly Start, DateOnly End, DateTime AsOfUtc, bool Money, bool Cost, DynamicParameters Parameters);

    private sealed class WarehouseRow
    {
        public Guid WarehouseId { get; init; }
        public Guid ProductId { get; init; }
        public string Label { get; init; } = "";
        public decimal? Positions { get; init; }
        public decimal? Products { get; init; }
        public decimal? OpeningQuantity { get; init; }
        public decimal? ClosingQuantity { get; init; }
        public decimal? LiveReserved { get; init; }
        public decimal? LiveAvailable { get; init; }
        public decimal? Low { get; init; }
        public decimal? Slow { get; init; }
        public decimal? CountDocuments { get; init; }
        public decimal? CountVariance { get; init; }
        public decimal? ExpiredLots { get; init; }
        public decimal? ExpiringLots { get; init; }
        public decimal? ExpiredQuantity { get; init; }
        public decimal? ExpiringQuantity { get; init; }
        public decimal? OpeningValue { get; init; }
        public decimal? ClosingValue { get; init; }
        public decimal? CostOfGoods { get; init; }
        public decimal? LegacyCosts { get; init; }
    }

    private const string PositionsSql = """
        SELECT p.Id ProductId,p.Sku,p.Name ProductName,u.Name UnitName,p.MinimumStock
        INTO #Products FROM catalog.Products p JOIN catalog.Lookups u ON u.Kind=p.UnitKind AND u.Id=p.UnitId
        WHERE (@ProductId IS NULL OR p.Id=@ProductId) AND (@CategoryId IS NULL OR p.CategoryId=@CategoryId);
        CREATE UNIQUE CLUSTERED INDEX IX_Products_BI ON #Products(ProductId);
        WITH PositionKeys AS (
          SELECT m.WarehouseId,m.ProductId FROM inventory.Movements m JOIN #Products p ON p.ProductId=m.ProductId
          WHERE m.PostedAtUtc<@Until AND (@WarehouseId IS NULL OR m.WarehouseId=@WarehouseId)
          UNION SELECT m.WarehouseId,m.ProductId FROM inventory.LotMovements m JOIN #Products p ON p.ProductId=m.ProductId
          WHERE m.PostedAtUtc<@Until AND (@WarehouseId IS NULL OR m.WarehouseId=@WarehouseId)
          UNION SELECT d.WarehouseId,l.ProductId FROM inventory.Documents d JOIN inventory.DocumentLines l ON l.DocumentId=d.Id
          JOIN #Products p ON p.ProductId=l.ProductId WHERE d.Kind=5 AND d.PostedAtUtc>=@From AND d.PostedAtUtc<@Until
            AND (@WarehouseId IS NULL OR d.WarehouseId=@WarehouseId)
        )
        SELECT k.WarehouseId,w.Name WarehouseName,k.ProductId,p.Sku,p.ProductName,p.UnitName,p.MinimumStock
        INTO #Positions FROM PositionKeys k JOIN #Products p ON p.ProductId=k.ProductId JOIN catalog.Lookups w ON w.Id=k.WarehouseId AND w.Kind=3
        WHERE @Search IS NULL OR CHARINDEX(@Search,p.Sku)>0 OR CHARINDEX(@Search,p.ProductName)>0 OR CHARINDEX(@Search,w.Name)>0;
        CREATE UNIQUE CLUSTERED INDEX IX_Positions_BI ON #Positions(WarehouseId,ProductId);

        """;

    private const string LedgerSql = """
        WITH Activity AS (
          SELECT m.WarehouseId,m.ProductId,MAX(m.PostedAtUtc) LastMovement,
            SUM(CASE WHEN m.PostedAtUtc>=@From AND (doc.Kind=5 OR original.Kind=5) THEN m.QuantityDelta ELSE 0 END) CountVariance
          FROM #Positions p JOIN inventory.Movements m ON m.WarehouseId=p.WarehouseId AND m.ProductId=p.ProductId
          JOIN inventory.Documents doc ON doc.Id=m.DocumentId LEFT JOIN inventory.Documents original ON original.Id=doc.ReversesId
          WHERE m.PostedAtUtc<@Until GROUP BY m.WarehouseId,m.ProductId
        ), LotActivity AS (
          SELECT m.WarehouseId,m.ProductId,MAX(m.PostedAtUtc) LastMovement
          FROM #Positions p JOIN inventory.LotMovements m ON m.WarehouseId=p.WarehouseId AND m.ProductId=p.ProductId
          WHERE m.PostedAtUtc<@Until GROUP BY m.WarehouseId,m.ProductId
        ), Counted AS (
          SELECT d.WarehouseId,l.ProductId,COUNT(*) CountDocuments
          FROM inventory.Documents d JOIN inventory.DocumentLines l ON l.DocumentId=d.Id
          JOIN #Positions p ON p.WarehouseId=d.WarehouseId AND p.ProductId=l.ProductId
          WHERE d.Kind=5 AND d.PostedAtUtc>=@From AND d.PostedAtUtc<@Until GROUP BY d.WarehouseId,l.ProductId
        ), LotAtCutoff AS (
          SELECT m.WarehouseId,m.ProductId,m.LotId,SUM(m.QuantityDelta) Quantity
          FROM #Positions p JOIN inventory.LotMovements m ON m.WarehouseId=p.WarehouseId AND m.ProductId=p.ProductId
          WHERE m.PostedAtUtc<@Until GROUP BY m.WarehouseId,m.ProductId,m.LotId HAVING SUM(m.QuantityDelta)>0
        ), Expiry AS (
          SELECT l.WarehouseId,l.ProductId,
            SUM(CASE WHEN lot.ExpiryDate<@CutoffDay THEN 1 ELSE 0 END) ExpiredLots,
            SUM(CASE WHEN lot.ExpiryDate>=@CutoffDay AND lot.ExpiryDate<=DATEADD(day,30,@CutoffDay) THEN 1 ELSE 0 END) ExpiringLots,
            SUM(CASE WHEN lot.ExpiryDate<@CutoffDay THEN l.Quantity ELSE 0 END) ExpiredQuantity,
            SUM(CASE WHEN lot.ExpiryDate>=@CutoffDay AND lot.ExpiryDate<=DATEADD(day,30,@CutoffDay) THEN l.Quantity ELSE 0 END) ExpiringQuantity
          FROM LotAtCutoff l JOIN inventory.Lots lot ON lot.Id=l.LotId GROUP BY l.WarehouseId,l.ProductId
        ), CostLines AS (
          SELECT d.WarehouseId,l.ProductId,
            SUM(CASE WHEN i.IsCredit=1 THEN -COALESCE(l.PostedSalesCost,legacy.CostAmount) ELSE COALESCE(l.PostedSalesCost,legacy.CostAmount) END) CostOfGoods,
            SUM(CASE WHEN l.PostedSalesCost IS NULL AND legacy.CostAmount IS NULL THEN 1 ELSE 0 END) LegacyCosts
          FROM finance.Invoices i JOIN inventory.Documents d ON d.Id=i.StockDocumentId
          JOIN inventory.DocumentLines l ON l.DocumentId=d.Id JOIN #Positions p ON p.WarehouseId=d.WarehouseId AND p.ProductId=l.ProductId
          OUTER APPLY(SELECT i.CostAmount WHERE NOT EXISTS(SELECT 1 FROM inventory.DocumentLines other WHERE other.DocumentId=d.Id AND other.ProductId<>l.ProductId)) legacy
          WHERE @Cost=1 AND i.Direction=1 AND i.IssuedAtUtc>=@From AND i.IssuedAtUtc<@Until GROUP BY d.WarehouseId,l.ProductId
        )
        SELECT p.WarehouseId,p.ProductId,p.WarehouseName,p.Sku,CONCAT(p.WarehouseName,N' · ',p.Sku,N' — ',p.ProductName,N' (',p.UnitName,N')') Label,
          COALESCE(opening.BalanceAfter,0) OpeningQuantity,COALESCE(closing.BalanceAfter,0) ClosingQuantity,
          COALESCE(b.Reserved,0) LiveReserved,COALESCE(b.OnHand-b.Reserved,0) LiveAvailable,
          CASE WHEN COALESCE(closing.BalanceAfter,0)<=p.MinimumStock THEN 1 ELSE 0 END Low,
          CASE WHEN closing.BalanceAfter>0 AND (a.LastMovement IS NULL OR a.LastMovement<@SlowBefore)
            AND (la.LastMovement IS NULL OR la.LastMovement<@SlowBefore) THEN 1 ELSE 0 END Slow,
          COALESCE(c.CountDocuments,0) CountDocuments,COALESCE(a.CountVariance,0) CountVariance,
          COALESCE(e.ExpiredLots,0) ExpiredLots,COALESCE(e.ExpiringLots,0) ExpiringLots,COALESCE(e.ExpiredQuantity,0) ExpiredQuantity,COALESCE(e.ExpiringQuantity,0) ExpiringQuantity,
          CASE WHEN @Money=1 THEN ROUND(CAST(COALESCE(opening.BalanceAfter,0) AS decimal(18,4))*
            CASE WHEN opening.BalanceAfter>0 THEN COALESCE(afterOpen.PreviousAverageCost,b.AverageCost,0) ELSE 0 END,2) END OpeningValue,
          CASE WHEN @Money=1 THEN ROUND(CAST(COALESCE(closing.BalanceAfter,0) AS decimal(18,4))*
            CASE WHEN closing.BalanceAfter>0 THEN COALESCE(afterClose.PreviousAverageCost,b.AverageCost,0) ELSE 0 END,2) END ClosingValue,
          CASE WHEN @Cost=1 THEN COALESCE(cost.CostOfGoods,0) END CostOfGoods,COALESCE(cost.LegacyCosts,0) LegacyCosts
        INTO #Warehouse FROM #Positions p
        LEFT JOIN inventory.Balances b ON b.WarehouseId=p.WarehouseId AND b.ProductId=p.ProductId
        LEFT JOIN Activity a ON a.WarehouseId=p.WarehouseId AND a.ProductId=p.ProductId
        LEFT JOIN LotActivity la ON la.WarehouseId=p.WarehouseId AND la.ProductId=p.ProductId
        LEFT JOIN Counted c ON c.WarehouseId=p.WarehouseId AND c.ProductId=p.ProductId
        LEFT JOIN Expiry e ON e.WarehouseId=p.WarehouseId AND e.ProductId=p.ProductId
        LEFT JOIN CostLines cost ON cost.WarehouseId=p.WarehouseId AND cost.ProductId=p.ProductId
        OUTER APPLY(SELECT TOP(1) m.BalanceAfter FROM inventory.Movements m WHERE m.WarehouseId=p.WarehouseId AND m.ProductId=p.ProductId
          AND m.PostedAtUtc<@From ORDER BY m.PostedAtUtc DESC,m.Id DESC) opening
        OUTER APPLY(SELECT TOP(1) m.BalanceAfter FROM inventory.Movements m WHERE m.WarehouseId=p.WarehouseId AND m.ProductId=p.ProductId
          AND m.PostedAtUtc<@Until ORDER BY m.PostedAtUtc DESC,m.Id DESC) closing
        OUTER APPLY(SELECT TOP(1) m.PreviousAverageCost FROM inventory.Movements m WHERE @Money=1 AND m.WarehouseId=p.WarehouseId AND m.ProductId=p.ProductId
          AND m.PostedAtUtc>=@From ORDER BY m.PostedAtUtc,m.Id) afterOpen
        OUTER APPLY(SELECT TOP(1) m.PreviousAverageCost FROM inventory.Movements m WHERE @Money=1 AND m.WarehouseId=p.WarehouseId AND m.ProductId=p.ProductId
          AND m.PostedAtUtc>=@Until ORDER BY m.PostedAtUtc,m.Id) afterClose;

        """;

    private const string SourcesSql = """
        WITH DocumentIds AS (
          SELECT m.DocumentId FROM #Positions p JOIN inventory.Movements m ON m.WarehouseId=p.WarehouseId AND m.ProductId=p.ProductId
          WHERE m.PostedAtUtc<@Until
          UNION SELECT m.DocumentId FROM #Positions p JOIN inventory.LotMovements m ON m.WarehouseId=p.WarehouseId AND m.ProductId=p.ProductId
          WHERE m.PostedAtUtc<@Until
          UNION SELECT d.Id FROM #Positions p JOIN inventory.Documents d ON d.WarehouseId=p.WarehouseId
          JOIN inventory.DocumentLines l ON l.DocumentId=d.Id AND l.ProductId=p.ProductId
          WHERE d.Kind=5 AND d.PostedAtUtc>=@From AND d.PostedAtUtc<@Until
        ), Sources AS (
          SELECT CONCAT('stock:',d.Id) Id,CONCAT(CASE d.Kind WHEN 1 THEN 'PN' WHEN 2 THEN 'PX' WHEN 3 THEN 'CK'
            WHEN 4 THEN 'DC' WHEN 5 THEN 'KK' ELSE 'DA' END,'-',FORMAT(d.Id,'000000')) Number,
            CASE d.Kind WHEN 1 THEN 'stockReceipt' WHEN 2 THEN 'stockIssue' WHEN 3 THEN 'stockTransfer' WHEN 4 THEN 'stockAdjustment'
              WHEN 5 THEN 'stockCount' ELSE 'stockReversal' END Kind,
            d.PostedAtUtc AtUtc,CONCAT('/ton-kho/chung-tu/',d.Id) Href,CAST(NULL AS decimal(19,2)) Amount
          FROM DocumentIds k JOIN inventory.Documents d ON d.Id=k.DocumentId
          UNION ALL
          SELECT CONCAT('invoice:',i.Id),CONCAT(i.OrderNumber,N' · ',i.Id),CASE WHEN i.IsCredit=1 THEN 'salesCredit' ELSE 'salesInvoice' END,
            i.IssuedAtUtc,CASE WHEN @Finance=1 THEN CONCAT('/tai-chinh?direction=1&partnerId=',i.PartnerId,'&invoiceId=',i.Id)
              ELSE CONCAT('/ton-kho/chung-tu/',i.StockDocumentId) END,CAST(NULL AS decimal(19,2))
          FROM finance.Invoices i JOIN DocumentIds k ON k.DocumentId=i.StockDocumentId
          WHERE @Cost=1 AND i.Direction=1 AND i.IssuedAtUtc>=@From AND i.IssuedAtUtc<@Until
        )
        SELECT * INTO #WarehouseSources FROM Sources;
        SELECT COUNT(*) FROM #WarehouseSources;
        SELECT * FROM #WarehouseSources ORDER BY AtUtc DESC,Id DESC OFFSET @Offset ROWS FETCH NEXT @Size ROWS ONLY;
        """;
}

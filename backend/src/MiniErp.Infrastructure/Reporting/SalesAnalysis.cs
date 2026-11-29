using System.Data;
using System.Globalization;
using Dapper;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using MiniErp.Application.Auth;
using MiniErp.Application.Reporting;
using MiniErp.Domain;
using MiniErp.Infrastructure.Persistence;

namespace MiniErp.Infrastructure.Reporting;

public sealed class SalesAnalysis(ErpDbContext db, TimeProvider clock)
{
    private static readonly string[] ReportNotes =
    [
        "Kỳ báo cáo theo giờ Việt Nam (UTC+07:00), tính cả ngày bắt đầu và kết thúc. Nhóm hàng sử dụng phân loại hiện tại.",
        "Đơn và báo giá được chọn theo thời điểm lập. Giá trị đơn là giá trị hiện tại của các dòng thuộc bộ lọc; tình trạng giao và trả được tính đến cuối kỳ.",
        "Người phụ trách lấy từ báo giá nguồn của đơn. Đơn bán trực tiếp được ghi là chưa gắn người phụ trách báo giá."
    ];

    public async Task<BiReport> RunAsync(BiFilter filter, IReadOnlySet<string> grants, CancellationToken ct)
    {
        var scope = Prepare(filter, grants, false);
        await using var sql = new SqlConnection(db.Database.GetConnectionString());
        await sql.OpenAsync(ct);
        await using var read = await sql.BeginTransactionAsync(IsolationLevel.Serializable, ct);
        var command = InvoiceFacts(scope) + OrderFacts(scope) + QuoteFacts(scope) + CashFacts(scope) + Grouped +
            (scope.ByLine && scope.Sensitive ? ExactInvoiceTotals : RecognizedTotalsSql) + Cohort + """

            SELECT COUNT(DISTINCT QuoteId) QuoteCount,COUNT(DISTINCT CASE WHEN Converted=1 THEN QuoteId END) ConvertedCount FROM #Quotes;
            SELECT COALESCE(SUM(Amount),0) FROM #Cash;
            """;
        using var result = await sql.QueryMultipleAsync(new CommandDefinition(command, scope.Parameters, read, cancellationToken: ct));
        var total = await result.ReadSingleAsync<int>();
        var rows = (await result.ReadAsync<GroupRow>()).ToArray();
        var orders = await result.ReadSingleAsync<OrderTotals>();
        var revenue = await result.ReadSingleAsync<RecognizedTotals>();
        var delivery = await result.ReadSingleAsync<DeliveryTotals>();
        var quotes = await result.ReadSingleAsync<QuoteTotals>();
        var cash = await result.ReadSingleAsync<decimal>();
        await read.CommitAsync(ct);

        var columns = new List<BiColumn>
        {
            new("orders", "Đơn lập trong kỳ", "count"),
            new("orderValue", "Giá trị đơn hiện tại", "vnd"),
            new("quotes", "Báo giá lập trong kỳ", "count"),
            new("sources", "Chứng từ ghi nhận", "count")
        };
        var metrics = new List<BiMetric>
        {
            new("orders", "Đơn bán lập trong kỳ", orders.OrderCount, "count", "Số đơn bán khác nhau được lập trong kỳ, gồm mọi trạng thái."),
            new("orderValue", "Giá trị đơn hiện tại", orders.BookValue, "vnd", "Tổng giá trị sau chiết khấu của các dòng thuộc bộ lọc trên đơn lập trong kỳ, gồm mọi trạng thái."),
            new("averageOrderValue", "Giá trị trung bình mỗi đơn", Average(orders.BookValue, orders.OrderCount), "vnd",
                "Giá trị đơn thuộc bộ lọc chia cho số đơn khác nhau được lập trong kỳ."),
            new("quoteConversion", "Tỷ lệ chuyển báo giá", Percent(quotes.ConvertedCount, quotes.QuoteCount), "percent",
                $"Số báo giá lập trong kỳ đã tạo đơn bán đến cuối kỳ chia cho toàn bộ báo giá phù hợp được lập trong kỳ ({quotes.ConvertedCount}/{quotes.QuoteCount})."),
            new("deliveryCompletion", "Tỷ lệ đơn giao đủ", Percent(delivery.CompletedCount, orders.OrderCount), "percent",
                $"Đơn lập trong kỳ đã giao đủ từng SKU đến cuối kỳ, sau các lần đảo giao ({delivery.CompletedCount}/{orders.OrderCount})."),
            new("returnRate", "Tỷ lệ đơn đã giao có trả hàng", Percent(delivery.ReturnedCount, delivery.ShippedCount), "percent",
                $"Đơn lập trong kỳ còn ít nhất một SKU có hàng trả đến cuối kỳ, chia cho số đơn đã giao ({delivery.ReturnedCount}/{delivery.ShippedCount}).")
        };
        if (scope.Sensitive)
        {
            columns.AddRange([new("revenue", "Doanh thu thuần", "vnd"), new("cost", "Giá vốn", "vnd"),
                new("grossProfit", "Lợi nhuận gộp", "vnd"), new("grossMargin", "Biên lợi nhuận gộp", "percent")]);
            var profit = revenue.Revenue - revenue.Cost;
            metrics.AddRange(
            [
                new("revenue", "Doanh thu thuần", revenue.Revenue, "vnd", "Hóa đơn phải thu trừ phiếu giảm và các bút toán đảo theo ngày ghi nhận."),
                new("cost", "Giá vốn", revenue.Cost, "vnd", "Dùng giá vốn đã ghi trên hóa đơn khi lấy đủ các dòng. Nếu chỉ lấy một phần, cần có giá vốn đã phân bổ cho các dòng đó."),
                new("grossProfit", "Lợi nhuận gộp", profit, "vnd", "Doanh thu thuần trừ giá vốn đã ghi nhận."),
                new("grossMargin", "Biên lợi nhuận gộp", Margin(revenue.Revenue, profit), "percent", "Lợi nhuận gộp chia cho doanh thu thuần khi doanh thu dương.")
            ]);
        }
        if (scope.Cash)
        {
            columns.Add(new("cash", "Thực thu thuần", "vnd"));
            metrics.Add(new("cash", "Thực thu thuần", cash, "vnd", "Phiếu thu trừ phiếu hoàn, có bút toán đảo theo ngày ghi sổ; lọc kho theo số tiền phân bổ trên hóa đơn."));
        }
        var notes = ReportNotes.Append(scope.Sensitive
            ? "Doanh thu theo thời điểm hóa đơn, gồm các khoản giảm và đảo. Giá vốn từng nhóm có thể để trống khi thiếu phân bổ; phần tổng vẫn dùng giá vốn hóa đơn nếu bộ lọc lấy đủ các dòng."
            : "Doanh thu, giá vốn và lợi nhuận yêu cầu quyền xem báo cáo tài chính nhạy cảm.").ToList();
        if (scope.Finance && !scope.Cash)
            notes.Add("Thực thu chỉ hiển thị theo thời gian hoặc khách hàng khi không lọc sản phẩm, nhóm hàng hay từ khóa.");
        return new(columns.ToArray(), rows.Select(row => ToRow(row, scope, grants)).ToArray(), metrics.ToArray(),
            filter.Page, filter.Size, total, scope.From, scope.To, scope.AsOf, notes.ToArray());
    }

    public async Task<BiSources> SourcesAsync(BiFilter filter, IReadOnlySet<string> grants, CancellationToken ct)
    {
        var scope = Prepare(filter, grants, true);
        await using var sql = new SqlConnection(db.Database.GetConnectionString());
        await sql.OpenAsync(ct);
        await using var read = await sql.BeginTransactionAsync(IsolationLevel.Serializable, ct);
        var query = InvoiceFacts(scope) + OrderFacts(scope) + QuoteFacts(scope) + CashFacts(scope) + SourcesTable +
            (scope.Finance ? FinanceSources : SafeSources) + QuoteSources + (scope.Cash ? CashSources : "") + """

            SELECT COUNT(*) FROM #Sources;
            SELECT Id,Number,Kind,AtUtc,Href,Amount FROM #Sources
            ORDER BY AtUtc DESC, Kind, Id OFFSET @Offset ROWS FETCH NEXT @Size ROWS ONLY;
            """;
        using var result = await sql.QueryMultipleAsync(new CommandDefinition(query, scope.Parameters, read, cancellationToken: ct));
        var count = await result.ReadSingleAsync<int>();
        var rows = (await result.ReadAsync<BiSource>()).Select(row => row with { AtUtc = DateTime.SpecifyKind(row.AtUtc, DateTimeKind.Utc) }).ToArray();
        await read.CommitAsync(ct);
        var note = scope.Finance
            ? "Nguồn gồm đơn và báo giá lập trong kỳ, hóa đơn phát sinh và phiếu thu/hoàn khi có chỉ số thực thu. Số tiền đã áp dụng bộ lọc của báo cáo."
            : "Nguồn gồm báo giá lập trong kỳ và các đơn bán thuộc nhóm. Hóa đơn được gộp theo đơn bán.";
        return new(rows, filter.Page, filter.Size, count, scope.From, scope.To, scope.AsOf, [note]);
    }

    private Scope Prepare(BiFilter filter, IReadOnlySet<string> grants, bool source)
    {
        if (!grants.Contains(Permissions.ViewReports) || !grants.Contains(Permissions.ViewSales))
            throw ErpException.Forbidden("sales_bi_forbidden", "Cần quyền xem báo cáo và đơn bán.");
        var group = filter.Group ?? "time";
        var grain = filter.Grain ?? "day";
        if (group is not ("time" or "customer" or "product" or "category" or "responsible") ||
            grain is not ("day" or "month" or "quarter" or "year"))
            throw ErpException.Invalid("bi_group", "Chọn cách nhóm và khoảng thời gian hợp lệ.");
        if (filter.Page is < 1 or > 100_000 || filter.Size < 1 || filter.Size > (source ? 100 : 5001) ||
            filter.Search?.Length > 120 || filter.WarehouseId == Guid.Empty || filter.PartnerId == Guid.Empty ||
            filter.ProductId == Guid.Empty || filter.CategoryId == Guid.Empty)
            throw ErpException.Invalid("bi_filter", "Bộ lọc hoặc phân trang báo cáo không hợp lệ.");
        var key = source ? ValidateKey(filter.Key, group, grain) : null;
        if (!source && filter.Key is not null)
            throw ErpException.Invalid("bi_group_key", "Mã nhóm chỉ dùng khi xem chứng từ nguồn.");
        var (start, end) = new OperationsReport(db, clock).Dates(filter.From, filter.To);
        var asOf = clock.GetUtcNow().UtcDateTime;
        var until = BusinessCalendar.StartUtc(end.AddDays(1));
        if (asOf < until) until = asOf.AddTicks(1);
        var search = string.IsNullOrWhiteSpace(filter.Search) ? null : filter.Search.Trim();
        var sensitive = grants.Contains(Permissions.ViewSensitiveReports);
        var finance = grants.Contains(Permissions.ViewFinance);
        var byLine = group is "product" or "category" || filter.ProductId.HasValue || filter.CategoryId.HasValue;
        var cash = finance && !byLine && search is null && group is "time" or "customer";
        var parameters = new DynamicParameters();
        parameters.Add("From", BusinessCalendar.StartUtc(start), DbType.DateTime2);
        parameters.Add("Until", until, DbType.DateTime2);
        parameters.Add("WarehouseId", filter.WarehouseId, DbType.Guid);
        parameters.Add("PartnerId", filter.PartnerId, DbType.Guid);
        parameters.Add("ProductId", filter.ProductId, DbType.Guid);
        parameters.Add("CategoryId", filter.CategoryId, DbType.Guid);
        parameters.Add("Offset", (filter.Page - 1) * filter.Size, DbType.Int32);
        parameters.Add("Size", filter.Size, DbType.Int32);
        parameters.Add("Search", search, DbType.String, size: 120);
        parameters.Add("GroupKey", key, DbType.String, size: 36);
        parameters.Add("Sensitive", sensitive, DbType.Boolean);
        parameters.Add("OffsetHours", BusinessCalendar.OffsetHours, DbType.Int32);
        parameters.Add("ByTime", group == "time", DbType.Boolean);
        return new(start, end, asOf, group, grain, sensitive, finance, byLine, cash, parameters);
    }

    private static string ValidateKey(string? key, string group, string grain)
    {
        if (group == "responsible" && key == "unassigned") return key;
        if (group != "time" && Guid.TryParseExact(key, "D", out var id) && id != Guid.Empty) return id.ToString("D");
        if (group == "time" && DateOnly.TryParseExact(key, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date) &&
            date.Year >= 1753 && (grain == "day" || date.Day == 1 && (grain == "month" ||
                grain == "quarter" && (date.Month - 1) % 3 == 0 || grain == "year" && date.Month == 1)))
            return date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        throw ErpException.Invalid("bi_group_key", "Mã nhóm nguồn không hợp lệ.");
    }

    private static BiRow ToRow(GroupRow row, Scope scope, IReadOnlySet<string> grants)
    {
        var values = new Dictionary<string, decimal?>
        {
            ["orders"] = row.OrderCount, ["orderValue"] = row.BookValue, ["quotes"] = row.QuoteCount, ["sources"] = row.SourceCount
        };
        if (scope.Sensitive)
        {
            var profit = row.Revenue - row.Cost;
            values.Add("revenue", row.Revenue);
            values.Add("cost", row.Cost);
            values.Add("grossProfit", profit);
            values.Add("grossMargin", Margin(row.Revenue, profit));
        }
        if (scope.Cash) values.Add("cash", row.Cash);
        var label = scope.Group == "time" ? PeriodLabel(row.BiKey, scope.Grain) : row.Label;
        var route = grants.Contains(Permissions.ViewCatalog) ? scope.Group switch
        {
            "customer" => "/khach-hang/", "product" => "/san-pham/", "category" => "/nhom-hang/", _ => null
        } : null;
        return new(row.BiKey, label, route is null ? null : route + row.BiKey, values);
    }

    private static string PeriodLabel(string key, string grain)
    {
        var day = DateOnly.ParseExact(key, "yyyy-MM-dd", CultureInfo.InvariantCulture);
        return grain switch
        {
            "month" => day.ToString("MM/yyyy", CultureInfo.InvariantCulture),
            "quarter" => FormattableString.Invariant($"Quý {(day.Month - 1) / 3 + 1}/{day.Year}"),
            "year" => day.ToString("yyyy", CultureInfo.InvariantCulture),
            _ => day.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture)
        };
    }

    private static decimal? Average(decimal sum, int count) => count == 0 ? null : decimal.Round(sum / count, 2, MidpointRounding.AwayFromZero);
    private static decimal? Percent(int numerator, int denominator) =>
        denominator == 0 ? null : decimal.Round(numerator * 100m / denominator, 2, MidpointRounding.AwayFromZero);
    private static decimal? Margin(decimal revenue, decimal? profit) =>
        revenue <= 0 || profit is null ? null : decimal.Round(profit.Value / revenue * 100, 2, MidpointRounding.AwayFromZero);

    private sealed record Scope(DateOnly From, DateOnly To, DateTime AsOf, string Group, string Grain, bool Sensitive,
        bool Finance, bool ByLine, bool Cash, DynamicParameters Parameters);
    private sealed record GroupRow(string BiKey, string Label, int OrderCount, decimal BookValue, int SourceCount, decimal Revenue,
        decimal? Cost, int QuoteCount, decimal Cash);
    private sealed record OrderTotals(int OrderCount, decimal BookValue);
    private sealed record RecognizedTotals(decimal Revenue, decimal? Cost);
    private sealed record DeliveryTotals(int ShippedCount, int CompletedCount, int ReturnedCount);
    private sealed record QuoteTotals(int QuoteCount, int ConvertedCount);

    private const string Unassigned = "N'Chưa gắn người phụ trách báo giá'";
    private const string WarehousePartnerFilter = "(@WarehouseId IS NULL OR a.WarehouseId=@WarehouseId) AND (@PartnerId IS NULL OR a.PartnerId=@PartnerId)";
    private const string CatalogFilter = "(@ProductId IS NULL OR p.Id=@ProductId) AND (@CategoryId IS NULL OR c.Id=@CategoryId)";
    private const string CatalogJoins = " JOIN catalog.Products p ON p.Id={0}.ProductId JOIN catalog.Lookups c ON c.Id=p.CategoryId AND c.Kind=1 ";
    private const string OwnerJoin = " LEFT JOIN orders.Quotations q ON q.Id=a.SourceQuotationId ";

    private static (string Key, string Label, string Search) Dimension(Scope scope)
    {
        const string day = "CAST(DATEADD(hour,@OffsetHours,a.AtUtc) AS date)";
        var bound = scope.Grain switch
        {
            "month" => $"DATEFROMPARTS(YEAR({day}),MONTH({day}),1)",
            "quarter" => $"DATEFROMPARTS(YEAR({day}),(DATEPART(quarter,{day})-1)*3+1,1)",
            "year" => $"DATEFROMPARTS(YEAR({day}),1,1)",
            _ => day
        };
        return scope.Group switch
        {
            "customer" => ("LOWER(CONVERT(nvarchar(36),bp.Id))", "CONCAT(bp.Code,N' · ',bp.Name)", "CHARINDEX(@Search,CONCAT(bp.Code,N' ',bp.Name))>0"),
            "product" => ("LOWER(CONVERT(nvarchar(36),p.Id))", "CONCAT(p.Sku,N' · ',p.Name)", "CHARINDEX(@Search,CONCAT(p.Sku,N' ',p.Name))>0"),
            "category" => ("LOWER(CONVERT(nvarchar(36),c.Id))", "CONCAT(c.Code,N' · ',c.Name)", "CHARINDEX(@Search,CONCAT(c.Code,N' ',c.Name))>0"),
            "responsible" => ("COALESCE(LOWER(CONVERT(nvarchar(36),q.ResponsibleUserId)),N'unassigned')",
                $"COALESCE(q.ResponsibleName,{Unassigned})", $"CHARINDEX(@Search,COALESCE(q.ResponsibleName,{Unassigned}))>0"),
            _ => ($"CONVERT(nvarchar(36),{bound},23)", $"CONVERT(nvarchar(36),{bound},23)", "CHARINDEX(@Search,CONCAT(bp.Code,N' ',bp.Name))>0")
        };
    }

    private static string InvoiceFacts(Scope scope)
    {
        var (key, label, search) = Dimension(scope);
        var history = scope.ByLine ? "," + SalesLineHistory + ", " : ", ";
        var lines = scope.ByLine ? """
            JOIN History h ON h.StockDocumentId=a.StockDocumentId
            JOIN Priced s ON s.Id=COALESCE(h.ReversesId,h.Id) AND s.ProductId=h.ProductId
            """ + string.Format(CultureInfo.InvariantCulture, CatalogJoins, "h") : "";
        var amount = scope.ByLine ? "s.Amount" : "a.Amount";
        var cost = scope.ByLine ? "h.PostedSalesCost" : "a.CostAmount";
        var catalogFilter = scope.ByLine ? " AND " + CatalogFilter : "";
        return $"""

            ;WITH PeriodInvoices AS (
                SELECT i.Id InvoiceId,i.StockDocumentId,i.OrderId,i.OrderNumber,i.IssuedAtUtc AtUtc,i.PartnerId,i.IsCredit,i.Amount,i.CostAmount,
                    o.WarehouseId,o.SourceQuotationId
                FROM finance.Invoices i JOIN orders.Orders o ON o.Id=i.OrderId
                WHERE i.Direction=1 AND o.Kind=2 AND i.IssuedAtUtc>=@From AND i.IssuedAtUtc<@Until AND
                    (@WarehouseId IS NULL OR o.WarehouseId=@WarehouseId) AND (@PartnerId IS NULL OR i.PartnerId=@PartnerId)
            ){history}
            Facts AS (
                SELECT a.InvoiceId,a.OrderId,a.OrderNumber,a.AtUtc,a.PartnerId,a.IsCredit,{key} BiKey,{label} Label,
                    CAST(CASE WHEN @Sensitive=0 THEN NULL WHEN a.IsCredit=1 THEN -({amount}) ELSE {amount} END AS decimal(28,2)) Revenue,
                    CAST(CASE WHEN @Sensitive=0 THEN NULL WHEN a.IsCredit=1 THEN -({cost}) ELSE {cost} END AS decimal(28,2)) Cost
                FROM PeriodInvoices a JOIN catalog.BusinessPartners bp ON bp.Id=a.PartnerId
                {OwnerJoin} {lines}
                WHERE (@Search IS NULL OR {search}){catalogFilter}
            )
            SELECT * INTO #Recognized FROM Facts WHERE @GroupKey IS NULL OR BiKey=@GroupKey;
            """;
    }

    private static string OrderFacts(Scope scope)
    {
        var (key, label, search) = Dimension(scope);
        return $"""

            ;WITH OrdersInPeriod AS (
                SELECT o.Id OrderId, o.CreatedAtUtc AtUtc, o.PartnerId,o.WarehouseId,o.SourceQuotationId
                FROM orders.Orders o WHERE o.Kind=2 AND o.CreatedAtUtc>=@From AND o.CreatedAtUtc<@Until
            ), Facts AS (
                SELECT a.OrderId,a.AtUtc,{key} BiKey,{label} Label,
                    COALESCE(l.NetAmount,ROUND(CAST(l.Quantity AS decimal(18,4))*l.UnitPrice,2)) BookValue
                FROM OrdersInPeriod a JOIN orders.OrderLines l ON l.OrderId=a.OrderId
                JOIN catalog.BusinessPartners bp ON bp.Id=a.PartnerId {OwnerJoin}
                {string.Format(CultureInfo.InvariantCulture, CatalogJoins, "l")}
                WHERE {WarehousePartnerFilter} AND {CatalogFilter} AND (@Search IS NULL OR {search})
            )
            SELECT OrderId,AtUtc,BiKey,MAX(Label) Label,SUM(BookValue) BookValue INTO #OrderFacts
            FROM Facts WHERE @GroupKey IS NULL OR BiKey=@GroupKey GROUP BY OrderId,AtUtc,BiKey;
            """;
    }

    private const string Grouped = """

        ;WITH OrdersByGroup AS (
            SELECT BiKey, MAX(Label) Label, COUNT(*) OrderCount, SUM(BookValue) BookValue FROM #OrderFacts GROUP BY BiKey
        ), RevenueByGroup AS (
            SELECT BiKey,MAX(Label) Label,COUNT(DISTINCT InvoiceId) SourceCount,SUM(Revenue) Revenue,
                CASE WHEN COUNT(*)=COUNT(Cost) THEN SUM(Cost) END Cost
            FROM #Recognized GROUP BY BiKey
        ), QuotesByGroup AS (
            SELECT BiKey,MAX(Label) Label,COUNT(*) QuoteCount FROM #Quotes GROUP BY BiKey
        ), CashByGroup AS (
            SELECT BiKey,MAX(Label) Label,SUM(Amount) Cash FROM #Cash GROUP BY BiKey
        ), AllGroups AS (
            SELECT BiKey,MAX(Label) Label FROM (
                SELECT BiKey,Label FROM OrdersByGroup UNION ALL SELECT BiKey,Label FROM RevenueByGroup
                UNION ALL SELECT BiKey,Label FROM QuotesByGroup UNION ALL SELECT BiKey,Label FROM CashByGroup
            ) groupRows GROUP BY BiKey
        )
        SELECT g.BiKey,g.Label,COALESCE(o.OrderCount,0) OrderCount,
            COALESCE(o.BookValue,0) BookValue,COALESCE(r.SourceCount,0) SourceCount,COALESCE(r.Revenue,0) Revenue,
            CASE WHEN r.SourceCount IS NULL THEN 0 ELSE r.Cost END Cost,COALESCE(q.QuoteCount,0) QuoteCount,COALESCE(c.Cash,0) Cash
        INTO #Grouped FROM AllGroups g
        LEFT JOIN OrdersByGroup o ON o.BiKey=g.BiKey LEFT JOIN RevenueByGroup r ON r.BiKey=g.BiKey
        LEFT JOIN QuotesByGroup q ON q.BiKey=g.BiKey LEFT JOIN CashByGroup c ON c.BiKey=g.BiKey;
        SELECT COUNT(*) FROM #Grouped;
        SELECT BiKey,Label,OrderCount,BookValue,SourceCount,Revenue,Cost,QuoteCount,Cash FROM #Grouped
        ORDER BY CASE WHEN @ByTime=1 THEN BiKey END,
            CASE WHEN @ByTime=0 AND @Sensitive=1 THEN Revenue END DESC,
            CASE WHEN @ByTime=0 AND @Sensitive=0 THEN OrderCount END DESC,Label,BiKey
        OFFSET @Offset ROWS FETCH NEXT @Size ROWS ONLY;
        SELECT COUNT(DISTINCT OrderId) OrderCount, COALESCE(SUM(BookValue),0) BookValue FROM #OrderFacts;
        """;

    private const string RecognizedTotalsSql = """

        SELECT COALESCE(SUM(Revenue),0) Revenue,CASE WHEN COUNT(*)=COUNT(Cost) THEN COALESCE(SUM(Cost),0) END Cost FROM #Recognized;
        """;

    private const string ExactInvoiceTotals = """

        ;WITH MatchedInvoices AS (
            SELECT InvoiceId,SUM(Revenue) Revenue,COUNT(*) MatchedLines,COUNT(Cost) KnownLines,SUM(Cost) LineCost
            FROM #Recognized GROUP BY InvoiceId
        ), Totals AS (
            SELECT m.Revenue,CASE
                WHEN m.MatchedLines=(SELECT COUNT(*) FROM inventory.DocumentLines d WHERE d.DocumentId=i.StockDocumentId)
                THEN CASE WHEN i.IsCredit=1 THEN -i.CostAmount ELSE i.CostAmount END
                WHEN m.MatchedLines=m.KnownLines THEN m.LineCost
            END Cost
            FROM MatchedInvoices m JOIN finance.Invoices i ON i.Id=m.InvoiceId
        )
        SELECT COALESCE(SUM(Revenue),0) Revenue,CASE WHEN COUNT(*)=COUNT(Cost) THEN COALESCE(SUM(Cost),0) END Cost FROM Totals;
        """;

    private const string Cohort = """

        ;WITH Selected AS (SELECT DISTINCT OrderId FROM #OrderFacts),
        Fulfilled AS (
            SELECT f.OrderId,d.ProductId,
                SUM(CASE WHEN COALESCE(original.IsReturn,f.IsReturn)=0 THEN CASE WHEN f.ReversesId IS NULL THEN d.Quantity ELSE -d.Quantity END ELSE 0 END) Shipped,
                SUM(CASE WHEN COALESCE(original.IsReturn,f.IsReturn)=1 THEN CASE WHEN f.ReversesId IS NULL THEN d.Quantity ELSE -d.Quantity END ELSE 0 END) Returned
            FROM Selected a JOIN orders.Fulfillments f ON f.OrderId=a.OrderId
            JOIN inventory.DocumentLines d ON d.DocumentId=f.StockDocumentId
            LEFT JOIN orders.Fulfillments original ON original.Id=f.ReversesId
            WHERE f.CreatedAtUtc<@Until
            GROUP BY f.OrderId,d.ProductId
        ), PerOrder AS (
            SELECT a.OrderId,
                MAX(CASE WHEN f.Shipped>0 THEN 1 ELSE 0 END) Shipped,
                MIN(CASE WHEN f.Shipped>=l.Quantity THEN 1 ELSE 0 END) Completed,
                MAX(CASE WHEN f.Returned>0 THEN 1 ELSE 0 END) Returned
            FROM Selected a JOIN orders.OrderLines l ON l.OrderId=a.OrderId
            LEFT JOIN Fulfilled f ON f.OrderId=l.OrderId AND f.ProductId=l.ProductId GROUP BY a.OrderId
        )
        SELECT COALESCE(SUM(Shipped),0) ShippedCount,COALESCE(SUM(Completed),0) CompletedCount,
            COALESCE(SUM(CASE WHEN Shipped=1 THEN Returned ELSE 0 END),0) ReturnedCount FROM PerOrder;
        """;

    private static string QuoteFacts(Scope scope)
    {
        var (key, label, search) = Dimension(scope);
        var lines = scope.ByLine
            ? " JOIN orders.QuotationLines l ON l.QuotationId=q.Id " + string.Format(CultureInfo.InvariantCulture, CatalogJoins, "l")
            : "";
        var catalogFilter = scope.ByLine ? $" AND {CatalogFilter}" : "";
        return $"""

            ;WITH Facts AS (
                SELECT q.Id QuoteId,a.AtUtc,{key} BiKey,{label} Label,CASE WHEN o.Id IS NULL THEN 0 ELSE 1 END Converted
                FROM orders.Quotations q JOIN catalog.BusinessPartners bp ON bp.Id=q.CustomerId
                LEFT JOIN orders.Orders o ON o.SourceQuotationId=q.Id AND o.CreatedAtUtc<@Until
                CROSS APPLY (SELECT q.CreatedAtUtc AtUtc) a {lines}
                WHERE q.CreatedAtUtc>=@From AND q.CreatedAtUtc<@Until AND
                    (@WarehouseId IS NULL OR q.WarehouseId=@WarehouseId) AND (@PartnerId IS NULL OR q.CustomerId=@PartnerId)
                    AND (@Search IS NULL OR {search}){catalogFilter}
            )
            SELECT QuoteId,AtUtc,BiKey,MAX(Label) Label,Converted INTO #Quotes FROM Facts
            WHERE @GroupKey IS NULL OR BiKey=@GroupKey GROUP BY QuoteId,AtUtc,BiKey,Converted;
            """;
    }

    private static string CashFacts(Scope scope)
    {
        if (!scope.Cash) return """

            CREATE TABLE #Cash (BiKey nvarchar(36),Label nvarchar(200),Amount decimal(28,2));
            """;
        var (key, label, _) = Dimension(scope);
        return $"""

            ;WITH Facts AS (
                SELECT e.PaymentId,e.EventId,e.PartnerId,e.IsRefund,e.IsReversal,a.AtUtc,{key} BiKey,{label} Label,
                    CAST(CASE WHEN e.IsRefund=1 THEN -v.Amount ELSE v.Amount END AS decimal(28,2)) Amount
                FROM finance.PaymentEvents e JOIN catalog.BusinessPartners bp ON bp.Id=e.PartnerId
                CROSS APPLY (SELECT e.PostedAtUtc AtUtc) a
                OUTER APPLY (SELECT SUM(alloc.Amount) Amount FROM finance.Allocations alloc JOIN finance.Invoices i ON i.Id=alloc.InvoiceId
                    JOIN orders.Orders o ON o.Id=i.OrderId
                    WHERE @WarehouseId IS NOT NULL AND alloc.PaymentId=e.PaymentId AND o.WarehouseId=@WarehouseId) warehouse
                CROSS APPLY (SELECT CASE WHEN @WarehouseId IS NULL THEN e.Amount
                    WHEN e.IsReversal=1 THEN -warehouse.Amount ELSE warehouse.Amount END Amount) v
                WHERE e.Direction=1 AND e.PostedAtUtc>=@From AND e.PostedAtUtc<@Until AND (@PartnerId IS NULL OR e.PartnerId=@PartnerId)
                    AND v.Amount IS NOT NULL
            )
            SELECT * INTO #Cash FROM Facts WHERE @GroupKey IS NULL OR BiKey=@GroupKey;
            """;
    }

    private const string SourcesTable = """

        CREATE TABLE #Sources (Id nvarchar(64),Number nvarchar(200),Kind nvarchar(40),AtUtc datetime2(7),Href nvarchar(250),Amount decimal(28,2));
        """;

    private const string FinanceSources = """

        INSERT #Sources SELECT N'invoice:'+CONVERT(nvarchar(20),InvoiceId) Id,
            CONCAT(N'Hóa đơn #',InvoiceId,N' · ',OrderNumber) Number,
            CASE WHEN IsCredit=1 THEN N'Phiếu giảm phải thu' ELSE N'Hóa đơn phải thu' END Kind,AtUtc,
            CONCAT(N'/tai-chinh?direction=1&partnerId=',LOWER(CONVERT(nvarchar(36),PartnerId)),N'&invoiceId=',InvoiceId) Href,
            SUM(Revenue) Amount
        FROM #Recognized GROUP BY InvoiceId,OrderNumber,IsCredit,AtUtc,PartnerId;
        INSERT #Sources
        SELECT N'order:'+CONVERT(nvarchar(20),OrderId),CONCAT(N'SO-',FORMAT(OrderId,'000000','en-US')),N'Đơn bán lập trong kỳ',
            AtUtc,CONCAT(N'/ban-hang/',OrderId),NULL
        FROM #OrderFacts GROUP BY OrderId,AtUtc;
        """;

    private const string SafeSources = """

        ;WITH SourceOrders AS (
            SELECT OrderId,MAX(AtUtc) AtUtc,SUM(Revenue) Amount FROM #Recognized GROUP BY OrderId
            UNION ALL SELECT OrderId,AtUtc,NULL FROM #OrderFacts
        )
        INSERT #Sources SELECT N'order:'+CONVERT(nvarchar(20),OrderId) Id,CONCAT(N'SO-',FORMAT(OrderId,'000000','en-US')) Number,N'Đơn bán' Kind,
            MAX(AtUtc) AtUtc,CONCAT(N'/ban-hang/',OrderId) Href,SUM(Amount) Amount
        FROM SourceOrders GROUP BY OrderId;
        """;

    private const string QuoteSources = """

        INSERT #Sources
        SELECT CONCAT(N'quote:',QuoteId),CONCAT(N'QT-',FORMAT(QuoteId,'000000','en-US')),
            CASE WHEN Converted=1 THEN N'Báo giá đã tạo đơn' ELSE N'Báo giá lập trong kỳ' END,
            AtUtc,CONCAT(N'/bao-gia/',QuoteId),NULL
        FROM #Quotes;
        """;

    private const string CashSources = """

        INSERT #Sources
        SELECT CONCAT(CASE WHEN IsReversal=1 THEN N'payment-reversal:' ELSE N'payment:' END,EventId),
            CONCAT(CASE WHEN IsRefund=1 THEN N'Phiếu hoàn #' ELSE N'Phiếu thu #' END,PaymentId),
            CASE WHEN IsReversal=1 THEN N'Đảo phiếu thu hoặc hoàn' WHEN IsRefund=1 THEN N'Phiếu hoàn' ELSE N'Phiếu thu' END,
            AtUtc,CONCAT(N'/tai-chinh?tab=payments&direction=1&partnerId=',LOWER(CONVERT(nvarchar(36),PartnerId))),Amount
        FROM #Cash;
        """;

    // OrderService prices a fulfillment from its previous cumulative quantity. A reversal reuses the source cents.
    internal const string SalesLineHistory = """

        History AS (
            SELECT f.Id,f.ReversesId,f.StockDocumentId,d.ProductId,d.Quantity,d.PostedSalesCost,l.UnitPrice,l.NetAmount,l.Quantity OrderedQuantity,
                SUM(CASE WHEN f.ReversesId IS NULL THEN d.Quantity ELSE -d.Quantity END) OVER (
                    PARTITION BY f.OrderId,d.ProductId,COALESCE(original.IsReturn,f.IsReturn)
                    ORDER BY f.Id ROWS UNBOUNDED PRECEDING) Cumulative
            FROM orders.Fulfillments f
            JOIN inventory.DocumentLines d ON d.DocumentId=f.StockDocumentId
            JOIN orders.OrderLines l ON l.OrderId=f.OrderId AND l.ProductId=d.ProductId
            LEFT JOIN orders.Fulfillments original ON original.Id=f.ReversesId
            WHERE EXISTS (SELECT 1 FROM PeriodInvoices i WHERE i.OrderId=f.OrderId)
        ), Priced AS (
            SELECT Id,ProductId,
                CASE WHEN NetAmount IS NOT NULL THEN
                    orders.PriceAtQuantity(NetAmount,OrderedQuantity,Cumulative)
                    - orders.PriceAtQuantity(NetAmount,OrderedQuantity,Cumulative-Quantity)
                ELSE ROUND(CAST(Cumulative AS decimal(18,4))*UnitPrice,2)
                    - ROUND(CAST(CAST(Cumulative AS decimal(19,4))-Quantity AS decimal(18,4))*UnitPrice,2)
                END Amount
            FROM History WHERE ReversesId IS NULL
        )
        """;
}

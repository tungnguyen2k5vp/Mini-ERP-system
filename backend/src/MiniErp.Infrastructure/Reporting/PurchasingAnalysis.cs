using System.Data;
using Dapper;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using MiniErp.Application.Auth;
using MiniErp.Application.Reporting;
using MiniErp.Domain;
using MiniErp.Infrastructure.Persistence;

namespace MiniErp.Infrastructure.Reporting;

public sealed class PurchasingAnalysis(ErpDbContext db, OperationsReport operations, TimeProvider clock)
{
    private sealed record Measure(string Key, string Label, string Unit, string Definition);

    private static readonly Measure[] Measures =
    [
        new("orders", "Đơn mua tạo trong kỳ", "count", "Đếm đơn mua theo ngày tạo, gồm tất cả trạng thái."),
        new("receivedOrders", "Đơn đã nhận hàng", "count", "Đơn trong kỳ có ít nhất một lần nhận hàng còn hiệu lực cuối kỳ."),
        new("dueOrders", "Đơn đến hạn", "count", "Đơn trong kỳ đã duyệt, chưa hủy cuối kỳ và có ngày nhận dự kiến hiện tại đến hạn."),
        new("unknownExpectedOrders", "Đơn thiếu ngày dự kiến", "count", "Đơn trong kỳ đã duyệt, chưa hủy và thiếu ngày nhận dự kiến hiện tại."),
        new("fullOrders", "Đơn đến hạn đã nhận đủ", "count", "Đơn đến hạn đã nhận đủ từng dòng tính đến cuối kỳ."),
        new("onTimeOrders", "Đơn đến hạn nhận đủ đúng hạn", "count", "Đơn đến hạn đã nhận đủ từng dòng trước khi kết thúc ngày dự kiến, sau khi trừ chứng từ nhập bị đảo."),
        new("onTimeRate", "Nhận đủ đúng hạn", "percent", "Số đơn nhận đủ đúng hạn chia số đơn đến hạn."),
        new("firstReceiptDays", "Ngày đến lần nhận đầu", "days", "Trung bình số ngày lịch Việt Nam từ ngày tạo đến lần nhập đầu còn hiệu lực của các đơn đã nhận."),
        new("returnedOrders", "Đơn có trả hàng", "count", "Đơn đã nhận có ít nhất một phiếu trả hàng còn hiệu lực cuối kỳ."),
        new("returnRate", "Tỷ lệ đơn có trả hàng", "percent", "Đơn có trả hàng chia số đơn đã nhận, theo nhóm đơn tạo trong kỳ."),
        new("orderedValue", "Giá trị đơn tạo trong kỳ", "vnd", "Giá trị dòng đơn hiện tại thuộc đơn tạo trong kỳ, gồm tất cả trạng thái."),
        new("recognizedPurchases", "Mua hàng ghi nhận thuần", "vnd", "Hóa đơn phải trả trừ chứng từ ghi giảm theo ngày ghi nhận trong kỳ."),
        new("paidNet", "Chi tiền thuần", "vnd", "Chi tiền trừ hoàn tiền, gồm các lần đảo theo ngày ghi sổ trong kỳ."),
        new("payable", "Phải trả cuối kỳ", "vnd", "Hóa đơn phải trả thuần trừ chi tiền thuần lũy kế đến cuối kỳ.")
    ];

    public async Task<BiReport> RunAsync(BiFilter filter, IReadOnlySet<string> grants, CancellationToken ct)
    {
        var scope = Scope(filter, grants, source: false);
        await using var sql = new SqlConnection(db.Database.GetConnectionString());
        await sql.OpenAsync(ct);
        await using var read = await sql.BeginTransactionAsync(IsolationLevel.Serializable, ct);
        var command = new CommandDefinition(CohortSql + PerformanceSql + TotalsSql + """
            SELECT COUNT(*) FROM #Purchasing;
            SELECT SUM(Orders) Orders,SUM(ReceivedOrders) ReceivedOrders,SUM(DueOrders) DueOrders,
              SUM(UnknownExpectedOrders) UnknownExpectedOrders,SUM(FullOrders) FullOrders,SUM(OnTimeOrders) OnTimeOrders,
              SUM(ReceiptDays) ReceiptDays,SUM(ReturnedOrders) ReturnedOrders,SUM(OrderedValue) OrderedValue,
              SUM(RecognizedPurchases) RecognizedPurchases,SUM(PaidNet) PaidNet,SUM(Payable) Payable FROM #Purchasing;
            SELECT * FROM #Purchasing ORDER BY Label,PartnerId OFFSET @Offset ROWS FETCH NEXT @Size ROWS ONLY;
            """, scope.Parameters, read, cancellationToken: ct);
        int total;
        MeasuresRow summary;
        MeasuresRow[] rows;
        using (var result = await sql.QueryMultipleAsync(command))
        {
            total = await result.ReadSingleAsync<int>();
            summary = await result.ReadSingleAsync<MeasuresRow>();
            rows = (await result.ReadAsync<MeasuresRow>()).ToArray();
        }
        await read.CommitAsync(ct);
        var columns = Measures.Where(x => scope.Money || x.Key is not ("orderedValue" or "recognizedPurchases"))
            .Where(x => scope.Finance || x.Key is not ("paidNet" or "payable")).ToArray();
        var overview = Values(summary, columns, scope);
        return new(columns.Select(x => new BiColumn(x.Key, x.Label, x.Unit)).ToArray(),
            rows.Select(x => new BiRow(x.PartnerId.ToString("D"), x.Label, scope.Catalog ? $"/nha-cung-cap/{x.PartnerId:D}" : null,
                Values(x, columns, scope))).ToArray(), columns.Select(x => new BiMetric(x.Key, x.Label, overview[x.Key], x.Unit, x.Definition)).ToArray(),
            filter.Page, filter.Size, total, scope.Start, scope.End, scope.AsOfUtc, Notes(scope));
    }

    public async Task<BiSources> SourcesAsync(BiFilter filter, IReadOnlySet<string> grants, CancellationToken ct)
    {
        var scope = Scope(filter, grants, source: true);
        await using var sql = new SqlConnection(db.Database.GetConnectionString());
        await sql.OpenAsync(ct);
        await using var read = await sql.BeginTransactionAsync(IsolationLevel.Serializable, ct);
        var command = new CommandDefinition(CohortSql + SourcesSql, scope.Parameters, read, cancellationToken: ct);
        int count;
        BiSource[] rows;
        using (var result = await sql.QueryMultipleAsync(command))
        {
            count = await result.ReadSingleAsync<int>();
            rows = (await result.ReadAsync<BiSource>()).Select(x => x with { AtUtc = DateTime.SpecifyKind(x.AtUtc, DateTimeKind.Utc) }).ToArray();
        }
        await read.CommitAsync(ct);
        return new(rows, filter.Page, filter.Size, count, scope.Start, scope.End, scope.AsOfUtc, Notes(scope));
    }

    private ReportScope Scope(BiFilter filter, IReadOnlySet<string> grants, bool source)
    {
        if (!grants.Contains(Permissions.ViewReports) || !grants.Contains(Permissions.ViewPurchasing))
            throw ErpException.Forbidden("report_forbidden", "Cần quyền báo cáo và xem đơn mua.");
        if (filter.Page is < 1 or > 100_000 || filter.Size is < 1 or > 5001 || filter.Search?.Length > 100 ||
            filter.Group is not (null or "supplier") || filter.Grain is not null ||
            filter.WarehouseId == Guid.Empty || filter.PartnerId == Guid.Empty || filter.ProductId == Guid.Empty || filter.CategoryId == Guid.Empty)
            throw ErpException.Invalid("purchasing_report_filter", "Bộ lọc báo cáo mua hàng không hợp lệ.");
        var partner = filter.PartnerId;
        if (filter.Key is not null)
        {
            if (!source || !Guid.TryParseExact(filter.Key, "D", out var selected) || selected == Guid.Empty || (partner is not null && partner != selected))
                throw ErpException.Invalid("purchasing_report_key", "Mã nhà cung cấp không hợp lệ.");
            partner = selected;
        }
        var (start, end) = operations.Dates(filter.From, filter.To);
        var now = clock.GetUtcNow().UtcDateTime;
        var until = BusinessCalendar.StartUtc(end.AddDays(1));
        if (until > now) until = now;
        var businessDate = BusinessCalendar.DateAt(now);
        var cutoffDay = end < businessDate ? end : businessDate;
        var finance = grants.Contains(Permissions.ViewFinance);
        var money = grants.Contains(Permissions.ViewSensitiveReports);
        var cashScope = filter.WarehouseId is null && filter.ProductId is null && filter.CategoryId is null;
        var args = new DynamicParameters(new { PartnerId = partner, filter.WarehouseId, filter.ProductId, filter.CategoryId,
            Search = string.IsNullOrWhiteSpace(filter.Search) ? null : filter.Search.Trim(), Offset = (filter.Page - 1) * filter.Size,
            filter.Size, CutoffDay = cutoffDay.ToDateTime(TimeOnly.MinValue), BusinessCalendar.OffsetHours, Money = money, Finance = finance,
            Cash = finance && cashScope, Inventory = grants.Contains(Permissions.ViewInventory) });
        args.Add("From", BusinessCalendar.StartUtc(start), DbType.DateTime2);
        args.Add("Until", until, DbType.DateTime2);
        return new(start, end, until, money, finance, cashScope, grants.Contains(Permissions.ViewCatalog), args);
    }

    private static string[] Notes(ReportScope scope) =>
    [
        "Ngày theo giờ Việt Nam. Đơn tạo trong kỳ, hóa đơn và chi tiền được tính theo từng mốc thời gian riêng.",
        "Ngày dự kiến, thông tin đối tác và nội dung đơn dùng giá trị hiện tại đã lưu. Trạng thái duyệt/hủy và lượng nhận/trả dùng các sự kiện đến mốc báo cáo.",
        "Bộ lọc sản phẩm/nhóm chọn các đơn có dòng phù hợp. Giá trị, hạn nhận và tình trạng giao dùng toàn bộ đơn.",
        "Đảo phiếu nhập làm giảm số lượng nhận. Phiếu trả và đảo phiếu trả được tính riêng.",
        .. (scope.Finance && !scope.CashScope ? new[] { "Chi tiền và phải trả để trống khi lọc theo kho hoặc sản phẩm vì chứng từ tiền theo nhà cung cấp." } : []),
        .. (scope.Finance && scope.CashScope ? new[] { "Nguồn trước kỳ thuộc số dư phải trả cuối kỳ; mua hàng ghi nhận và chi tiền trong kỳ chỉ dùng nguồn theo ngày trong bộ lọc." } : [])
    ];

    private static Dictionary<string, decimal?> Values(MeasuresRow x, Measure[] columns, ReportScope scope) =>
        columns.ToDictionary(c => c.Key, c => c.Key switch
        {
            "orders" => x.Orders ?? 0, "receivedOrders" => x.ReceivedOrders ?? 0, "dueOrders" => x.DueOrders ?? 0,
            "unknownExpectedOrders" => x.UnknownExpectedOrders ?? 0, "fullOrders" => x.FullOrders ?? 0,
            "onTimeOrders" => x.OnTimeOrders ?? 0, "onTimeRate" => Divide((x.OnTimeOrders ?? 0) * 100, x.DueOrders),
            "firstReceiptDays" => Divide(x.ReceiptDays ?? 0, x.ReceivedOrders), "returnedOrders" => x.ReturnedOrders ?? 0,
            "returnRate" => Divide((x.ReturnedOrders ?? 0) * 100, x.ReceivedOrders), "orderedValue" => x.OrderedValue ?? 0,
            "recognizedPurchases" => x.RecognizedPurchases ?? 0, "paidNet" => scope.CashScope ? x.PaidNet ?? 0 : null,
            _ => scope.CashScope ? x.Payable ?? 0 : null
        });

    private static decimal? Divide(decimal numerator, decimal? denominator) => denominator is > 0 ? decimal.Round(numerator / denominator.Value, 2) : null;

    private sealed record ReportScope(DateOnly Start, DateOnly End, DateTime AsOfUtc, bool Money, bool Finance, bool CashScope, bool Catalog, DynamicParameters Parameters);

    private sealed class MeasuresRow
    {
        public Guid PartnerId { get; init; }
        public string Label { get; init; } = "";
        public decimal? Orders { get; init; }
        public decimal? ReceivedOrders { get; init; }
        public decimal? DueOrders { get; init; }
        public decimal? UnknownExpectedOrders { get; init; }
        public decimal? FullOrders { get; init; }
        public decimal? OnTimeOrders { get; init; }
        public decimal? ReceiptDays { get; init; }
        public decimal? ReturnedOrders { get; init; }
        public decimal? OrderedValue { get; init; }
        public decimal? RecognizedPurchases { get; init; }
        public decimal? PaidNet { get; init; }
        public decimal? Payable { get; init; }
    }

    private const string CohortSql = """
        SELECT b.Id PartnerId,b.Code,b.Name Label INTO #Suppliers
        FROM catalog.BusinessPartners b WHERE b.Kind=2 AND (@PartnerId IS NULL OR b.Id=@PartnerId)
          AND (@Search IS NULL OR CHARINDEX(@Search,b.Name)>0 OR CHARINDEX(@Search,b.Code)>0);
        CREATE UNIQUE CLUSTERED INDEX IX_Suppliers_BI ON #Suppliers(PartnerId);
        SELECT o.Id,o.PartnerId,o.CreatedAtUtc,o.ExpectedDate,CONVERT(bit,CASE WHEN o.CreatedAtUtc>=@From THEN 1 ELSE 0 END) InCohort
        INTO #PurchaseOrders FROM orders.Orders o JOIN #Suppliers s ON s.PartnerId=o.PartnerId
        WHERE o.Kind=1 AND o.CreatedAtUtc<@Until AND (@WarehouseId IS NULL OR o.WarehouseId=@WarehouseId)
          AND ((@ProductId IS NULL AND @CategoryId IS NULL) OR EXISTS (
            SELECT 1 FROM orders.OrderLines l JOIN catalog.Products p ON p.Id=l.ProductId
            WHERE l.OrderId=o.Id AND (@ProductId IS NULL OR l.ProductId=@ProductId) AND (@CategoryId IS NULL OR p.CategoryId=@CategoryId)));
        CREATE UNIQUE CLUSTERED INDEX IX_PurchaseOrders_BI ON #PurchaseOrders(Id);

        """;

    private const string PerformanceSql = """
        WITH Cohort AS (
          SELECT o.*,CASE WHEN
            EXISTS (SELECT 1 FROM audit.AuditLogs a WHERE a.Entity='Order' AND a.EntityId=CONVERT(nvarchar(12),o.Id)
              AND a.Result='Succeeded' AND a.Action='approveOrder' AND a.TimestampUtc<@Until)
              OR EXISTS (SELECT 1 FROM orders.Fulfillments f WHERE f.OrderId=o.Id AND f.CreatedAtUtc<@Until)
            THEN 1 ELSE 0 END Approved,
            CASE WHEN EXISTS (SELECT 1 FROM audit.AuditLogs a WHERE a.Entity='Order' AND a.EntityId=CONVERT(nvarchar(12),o.Id)
              AND a.Result='Succeeded' AND a.Action='cancelOrder' AND a.TimestampUtc<@Until)
            THEN 1 ELSE 0 END Cancelled
          FROM #PurchaseOrders o WHERE o.InCohort=1
        ), ReceiptEvents AS (
          SELECT f.Id,f.OrderId,f.ReversesId,COALESCE(prior.IsReturn,f.IsReturn) IsReturn,
            doc.PostedAtUtc,l.ProductId,l.Quantity,
            CASE WHEN f.ReversesId IS NULL THEN l.Quantity ELSE -l.Quantity END Delta
          FROM orders.Fulfillments f JOIN Cohort o ON o.Id=f.OrderId
          JOIN inventory.Documents doc ON doc.Id=f.StockDocumentId
          JOIN inventory.DocumentLines l ON l.DocumentId=doc.Id
          LEFT JOIN orders.Fulfillments prior ON prior.Id=f.ReversesId
          WHERE doc.PostedAtUtc<@Until
        ), ReceiptByLine AS (
          SELECT e.OrderId,e.ProductId,
            SUM(CASE WHEN e.IsReturn=0 THEN e.Delta ELSE 0 END) Received,
            SUM(CASE WHEN e.IsReturn=0 AND e.ReversesId IS NULL AND reversal.Id IS NULL
              AND CONVERT(date,DATEADD(hour,@OffsetHours,e.PostedAtUtc))<=o.ExpectedDate THEN e.Quantity ELSE 0 END) ReceivedOnTime,
            SUM(CASE WHEN e.IsReturn=1 THEN e.Delta ELSE 0 END) Returned
          FROM ReceiptEvents e JOIN Cohort o ON o.Id=e.OrderId
          LEFT JOIN ReceiptEvents reversal ON reversal.ReversesId=e.Id AND reversal.ProductId=e.ProductId
          GROUP BY e.OrderId,e.ProductId
        ), FirstReceipts AS (
          SELECT e.OrderId,MIN(e.PostedAtUtc) FirstReceipt FROM ReceiptEvents e
          WHERE e.IsReturn=0 AND e.ReversesId IS NULL AND NOT EXISTS (SELECT 1 FROM ReceiptEvents r WHERE r.ReversesId=e.Id)
          GROUP BY e.OrderId
        ), PerOrder AS (
          SELECT o.Id,o.PartnerId,o.ExpectedDate,o.Approved,o.Cancelled,first.FirstReceipt,
            CASE WHEN first.FirstReceipt IS NULL THEN NULL ELSE DATEDIFF(day,DATEADD(hour,@OffsetHours,o.CreatedAtUtc),
              DATEADD(hour,@OffsetHours,first.FirstReceipt)) END ReceiptDays,
            MAX(CASE WHEN receipt.Returned>0 THEN 1 ELSE 0 END) Returned,
            MIN(CASE WHEN receipt.Received>=line.Quantity THEN 1 ELSE 0 END) FullReceipt,
            MIN(CASE WHEN receipt.ReceivedOnTime>=line.Quantity THEN 1 ELSE 0 END) FullOnTime,
            SUM(CASE WHEN @Money=1 THEN COALESCE(line.NetAmount,ROUND(CAST(line.Quantity AS decimal(18,4))*line.UnitPrice,2)) END) OrderedValue
          FROM Cohort o JOIN orders.OrderLines line ON line.OrderId=o.Id
          LEFT JOIN ReceiptByLine receipt ON receipt.OrderId=o.Id AND receipt.ProductId=line.ProductId
          LEFT JOIN FirstReceipts first ON first.OrderId=o.Id
          GROUP BY o.Id,o.PartnerId,o.ExpectedDate,o.Approved,o.Cancelled,first.FirstReceipt,o.CreatedAtUtc
        )
        SELECT PartnerId,CAST(COUNT(*) AS decimal(19,0)) Orders,
          SUM(CASE WHEN FirstReceipt IS NOT NULL THEN 1 ELSE 0 END) ReceivedOrders,
          SUM(CASE WHEN Approved=1 AND Cancelled=0 AND ExpectedDate<=@CutoffDay THEN 1 ELSE 0 END) DueOrders,
          SUM(CASE WHEN Approved=1 AND Cancelled=0 AND ExpectedDate IS NULL THEN 1 ELSE 0 END) UnknownExpectedOrders,
          SUM(CASE WHEN Approved=1 AND Cancelled=0 AND ExpectedDate<=@CutoffDay THEN FullReceipt ELSE 0 END) FullOrders,
          SUM(CASE WHEN Approved=1 AND Cancelled=0 AND ExpectedDate<=@CutoffDay THEN FullOnTime ELSE 0 END) OnTimeOrders,
          SUM(ReceiptDays) ReceiptDays,SUM(CASE WHEN FirstReceipt IS NOT NULL THEN Returned ELSE 0 END) ReturnedOrders,
          OrderedValue=SUM(OrderedValue)
        INTO #Performance FROM PerOrder GROUP BY PartnerId;

        """;

    private const string TotalsSql = """
        WITH Accrual AS (
          SELECT o.PartnerId,SUM(CASE WHEN i.IsCredit=1 THEN -i.Amount ELSE i.Amount END) RecognizedPurchases
          FROM finance.Invoices i JOIN #PurchaseOrders o ON o.Id=i.OrderId
          WHERE @Money=1 AND i.Direction=2 AND i.IssuedAtUtc>=@From AND i.IssuedAtUtc<@Until GROUP BY o.PartnerId
        ), Cash AS (
          SELECT p.PartnerId,
            SUM(CASE WHEN p.PostedAtUtc>=@From THEN CASE WHEN p.IsRefund=1 THEN -p.Amount ELSE p.Amount END ELSE 0 END) PaidNet,
            SUM(CASE WHEN p.IsRefund=1 THEN -p.Amount ELSE p.Amount END) AllPaid
          FROM finance.PaymentEvents p JOIN #Suppliers s ON s.PartnerId=p.PartnerId WHERE @Cash=1 AND p.Direction=2 AND p.PostedAtUtc<@Until
          GROUP BY p.PartnerId
        ), Payables AS (
          SELECT i.PartnerId,SUM(CASE WHEN i.IsCredit=1 THEN -i.Amount ELSE i.Amount END) AllBilled
          FROM finance.Invoices i JOIN #Suppliers s ON s.PartnerId=i.PartnerId WHERE @Cash=1 AND i.Direction=2 AND i.IssuedAtUtc<@Until GROUP BY i.PartnerId
        )
        SELECT s.PartnerId,s.Code+N' · '+s.Label Label,p.Orders,p.ReceivedOrders,p.DueOrders,p.UnknownExpectedOrders,p.FullOrders,p.OnTimeOrders,
          p.ReceiptDays,p.ReturnedOrders,p.OrderedValue,a.RecognizedPurchases,c.PaidNet,COALESCE(CAST(b.AllBilled AS decimal(28,2)),0)-COALESCE(CAST(c.AllPaid AS decimal(28,2)),0) Payable
        INTO #Purchasing FROM #Suppliers s LEFT JOIN #Performance p ON p.PartnerId=s.PartnerId LEFT JOIN Accrual a ON a.PartnerId=s.PartnerId
        LEFT JOIN Cash c ON c.PartnerId=s.PartnerId LEFT JOIN Payables b ON b.PartnerId=s.PartnerId
        WHERE p.PartnerId IS NOT NULL OR a.PartnerId IS NOT NULL OR c.PartnerId IS NOT NULL OR b.PartnerId IS NOT NULL;

        """;

    private const string SourcesSql = """
        WITH Sources AS (
          SELECT CONCAT('order:',o.Id) Id,CONCAT('PO-',FORMAT(o.Id,'000000')) Number,'purchaseOrder' Kind,o.CreatedAtUtc AtUtc,
            CONCAT('/mua-hang/',o.Id) Href,CAST(NULL AS decimal(19,2)) Amount
          FROM #PurchaseOrders o WHERE o.InCohort=1
          UNION ALL
          SELECT CONCAT('fulfillment:',f.Id),CONCAT('PO-',FORMAT(o.Id,'000000'),N' · ',d.Id),
            CASE WHEN f.ReversesId IS NOT NULL AND original.IsReturn=1 THEN 'purchaseReturnReversal'
                 WHEN f.ReversesId IS NOT NULL THEN 'purchaseReceiptReversal'
                 WHEN f.IsReturn=1 THEN 'purchaseReturn' ELSE 'purchaseReceipt' END,
            d.PostedAtUtc,CASE WHEN @Inventory=1 THEN CONCAT('/ton-kho/chung-tu/',d.Id) ELSE CONCAT('/mua-hang/',o.Id) END,
            CASE WHEN @Money=1 THEN CASE WHEN f.IsReturn=1 THEN -f.Amount ELSE f.Amount END END
          FROM #PurchaseOrders o JOIN orders.Fulfillments f ON f.OrderId=o.Id JOIN inventory.Documents d ON d.Id=f.StockDocumentId
          LEFT JOIN orders.Fulfillments original ON original.Id=f.ReversesId
          WHERE d.PostedAtUtc<@Until AND (o.InCohort=1 OR d.PostedAtUtc>=@From)
          UNION ALL
          SELECT CONCAT('invoice:',i.Id),CONCAT(i.OrderNumber,N' · ',i.Id),
            CASE WHEN i.IssuedAtUtc<@From AND i.IsCredit=1 THEN 'payablePriorCredit'
                 WHEN i.IssuedAtUtc<@From THEN 'payablePriorInvoice'
                 WHEN i.IsCredit=1 THEN 'purchaseCredit' ELSE 'purchaseInvoice' END,i.IssuedAtUtc,
            CASE WHEN @Finance=1 THEN CONCAT('/tai-chinh?direction=2&partnerId=',i.PartnerId,'&invoiceId=',i.Id)
                 ELSE CONCAT('/mua-hang/',i.OrderId) END,CASE WHEN i.IsCredit=1 THEN -i.Amount ELSE i.Amount END
          FROM finance.Invoices i JOIN #Suppliers supplier ON supplier.PartnerId=i.PartnerId
          LEFT JOIN #PurchaseOrders o ON o.Id=i.OrderId
          WHERE i.Direction=2 AND i.IssuedAtUtc<@Until AND (@Cash=1 OR (@Money=1 AND o.Id IS NOT NULL AND i.IssuedAtUtc>=@From))
          UNION ALL
          SELECT CONCAT('payment:',CONVERT(int,p.IsReversal),':',p.EventId),CONCAT(N'Chi tiền ',p.PaymentId),
            CASE WHEN p.PostedAtUtc<@From AND p.IsReversal=1 THEN 'supplierPriorPaymentReversal'
                 WHEN p.PostedAtUtc<@From THEN 'supplierPriorPayment'
                 WHEN p.IsReversal=1 THEN 'supplierPaymentReversal' ELSE 'supplierPayment' END,p.PostedAtUtc,
            CONCAT('/tai-chinh?tab=payments&direction=2&partnerId=',p.PartnerId),
            CASE WHEN p.IsRefund=1 THEN -p.Amount ELSE p.Amount END
          FROM finance.PaymentEvents p JOIN #Suppliers s ON s.PartnerId=p.PartnerId
          WHERE @Cash=1 AND p.Direction=2 AND p.PostedAtUtc<@Until
        )
        SELECT * INTO #PurchaseSources FROM Sources;
        SELECT COUNT(*) FROM #PurchaseSources;
        SELECT * FROM #PurchaseSources ORDER BY AtUtc DESC,Id DESC OFFSET @Offset ROWS FETCH NEXT @Size ROWS ONLY;
        """;
}

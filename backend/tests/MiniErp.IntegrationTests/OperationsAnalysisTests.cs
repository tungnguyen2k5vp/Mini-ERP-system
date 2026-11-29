using System.IO.Compression;
using System.Net;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using MiniErp.Application;
using MiniErp.Application.Auth;
using MiniErp.Application.Finance;
using MiniErp.Application.Inventory;
using MiniErp.Application.Orders;
using MiniErp.Application.Reporting;
using MiniErp.Domain.Catalog;
using MiniErp.Domain.Finance;
using MiniErp.Domain.Inventory;
using MiniErp.Domain.Orders;
using MiniErp.Infrastructure.Finance;
using MiniErp.Infrastructure.Inventory;
using MiniErp.Infrastructure.Orders;
using MiniErp.Infrastructure.Persistence;

namespace MiniErp.IntegrationTests;

[Collection("SqlServer")]
public sealed class OperationsAnalysisTests(ErpFixture fixture)
{
    private const string Reports = "/api/v1/reports/bi";

    [SqlServerFact]
    public async Task Procurement_separates_order_cohort_accrual_cash_due_dates_and_reversals()
    {
        using var admin = await fixture.AuthenticatedClientAsync();
        await using var scope = fixture.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ErpDbContext>();
        var start = BusinessCalendar.DateAt(DateTime.UtcNow).AddDays(-20);
        var clock = new PostingClock(start.AddDays(-1));
        var s = await SeedAsync(db, clock);
        var stock = new StockService(db, clock);
        var finance = new FinanceService(db, clock);
        var orders = new OrderService(db, stock, finance, clock);
        var older = await OrderAsync(orders, s, OrderKind.Purchase, s.Product, 1);
        clock.Day = start;
        var late = await OrderAsync(orders, s, OrderKind.Purchase, s.Product, 4, start.AddDays(2));
        var reversed = await OrderAsync(orders, s, OrderKind.Purchase, s.OtherProduct, 2, start.AddDays(2));
        var onTime = await OrderAsync(orders, s, OrderKind.Purchase, s.Product, 1, start.AddDays(2));
        await OrderAsync(orders, s, OrderKind.Purchase, s.Product, 1);
        clock.Day = start.AddDays(1);
        older = await FulfillAsync(orders, older, s.Product, 1);
        late = await FulfillAsync(orders, late, s.Product, 2);
        reversed = await FulfillAsync(orders, reversed, s.OtherProduct, 2);
        onTime = await FulfillAsync(orders, onTime, s.Product, 1);
        clock.Day = start.AddDays(3);
        late = await FulfillAsync(orders, late, s.Product, 2);
        clock.Day = start.AddDays(4);
        late = await FulfillAsync(orders, late, s.Product, 1, isReturn: true);
        late = await orders.ReverseAsync(late.Order.Id, Assert.Single(late.Fulfillments, f => f.IsReturn).Id, s.Actor, default);
        await orders.ReverseAsync(reversed.Order.Id, Assert.Single(reversed.Fulfillments).Id, s.Actor, default);
        onTime = await FulfillAsync(orders, onTime, s.Product, 1, isReturn: true);
        var invoice = await finance.InvoicesAsync(FinanceDirection.Payable, s.Supplier, 1, 100, default);
        var due = Assert.Single(invoice.Items, x => x.OrderId == older.Order.Id);
        await finance.PayAsync(new(Guid.NewGuid(), s.Supplier, FinanceDirection.Payable, false, s.PaymentMethod, 10, null, [new(due.Id, 10)]), s.Actor, default);

        var query = $"from={start:yyyy-MM-dd}&to={clock.Day:yyyy-MM-dd}&partnerId={s.Supplier:D}";
        var row = Assert.Single((await admin.GetFromJsonAsync<BiReport>($"{Reports}/purchasing?{query}"))!.Items);
        Assert.Equal(4m, row.Values["orders"]);
        Assert.Equal(2m, row.Values["receivedOrders"]);
        Assert.Equal(3m, row.Values["dueOrders"]);
        Assert.Equal(1m, row.Values["unknownExpectedOrders"]);
        Assert.Equal(2m, row.Values["fullOrders"]);
        Assert.Equal(1m, row.Values["onTimeOrders"]);
        Assert.Equal(33.33m, row.Values["onTimeRate"]);
        Assert.Equal(1m, row.Values["firstReceiptDays"]);
        Assert.Equal(1m, row.Values["returnedOrders"]);
        Assert.Equal(50m, row.Values["returnRate"]);
        Assert.Equal(80m, row.Values["orderedValue"]);
        Assert.Equal(50m, row.Values["recognizedPurchases"]);
        Assert.Equal(10m, row.Values["paidNet"]);
        Assert.Equal(40m, row.Values["payable"]);
        var sources = (await admin.GetFromJsonAsync<BiSources>($"{Reports}/purchasing/sources?{query}&key={row.Key}&pageSize=50"))!;
        Assert.DoesNotContain(sources.Items, x => x.Id == $"order:{older.Order.Id}");
        Assert.Contains(sources.Items, x => x.Kind == "purchaseReceiptReversal");
        Assert.Contains(sources.Items, x => x.Kind == "purchaseReturnReversal");
        Assert.Contains(sources.Items, x => x.Kind == "supplierPayment" && x.Amount == 10m);
        Assert.All(sources.Items, x => Assert.Equal(DateTimeKind.Utc, x.AtUtc.Kind));
        var filtered = Assert.Single((await admin.GetFromJsonAsync<BiReport>($"{Reports}/purchasing?{query}&productId={s.Product:D}"))!.Items);
        Assert.Equal(3m, filtered.Values["orders"]);
        Assert.Equal(50m, filtered.Values["recognizedPurchases"]);
        Assert.Null(filtered.Values["paidNet"]);
        Assert.Null(filtered.Values["payable"]);
    }

    [SqlServerFact]
    public async Task Closing_payable_drills_to_older_invoices_and_signed_cash_corrections_only_with_finance_access()
    {
        using var admin = await fixture.AuthenticatedClientAsync();
        await using var scope = fixture.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ErpDbContext>();
        var start = BusinessCalendar.DateAt(DateTime.UtcNow).AddDays(-7);
        var clock = new PostingClock(start.AddDays(-2));
        var s = await SeedAsync(db, clock);
        var finance = new FinanceService(db, clock);
        var orders = new OrderService(db, new StockService(db, clock), finance, clock);
        var payable = await OrderAsync(orders, s, OrderKind.Purchase, s.Product, 10);
        await FulfillAsync(orders, payable, s.Product, 10);
        var unpaid = await OrderAsync(orders, s, OrderKind.Purchase, s.Product, 4);
        await FulfillAsync(orders, unpaid, s.Product, 4);
        var invoices = await finance.InvoicesAsync(FinanceDirection.Payable, s.Supplier, 1, 100, default);
        var firstInvoice = Assert.Single(invoices.Items, x => x.OrderId == payable.Order.Id);
        var unpaidInvoice = Assert.Single(invoices.Items, x => x.OrderId == unpaid.Order.Id);
        var older = await finance.PayAsync(new(Guid.NewGuid(), s.Supplier, FinanceDirection.Payable, false, s.PaymentMethod, 25, null,
            [new(firstInvoice.Id, 25)]), s.Actor, default);
        clock.Day = start;
        var corrected = await finance.ReversePaymentAsync(older.Id, new(Guid.NewGuid(), "Correct payment"), s.Actor, default);
        var replacement = await finance.PayAsync(new(Guid.NewGuid(), s.Supplier, FinanceDirection.Payable, false, s.PaymentMethod, 15, null,
            [new(firstInvoice.Id, 15)]), s.Actor, default);

        var query = $"from={start:yyyy-MM-dd}&to={start:yyyy-MM-dd}&partnerId={s.Supplier:D}";
        var row = Assert.Single((await admin.GetFromJsonAsync<BiReport>($"{Reports}/purchasing?{query}"))!.Items);
        Assert.Equal(0m, row.Values["recognizedPurchases"]);
        Assert.Equal(-10m, row.Values["paidNet"]);
        Assert.Equal(125m, row.Values["payable"]);
        var path = $"{Reports}/purchasing/sources?{query}";
        var sources = (await admin.GetFromJsonAsync<BiSources>(path))!.Items;
        Assert.Equal(5, sources.Length);
        Assert.Equal(5, sources.Select(x => x.Id).Distinct().Count());
        Assert.Equal(40m, Assert.Single(sources, x => x.Id == $"invoice:{unpaidInvoice.Id}" && x.Kind == "payablePriorInvoice").Amount);
        Assert.Equal(100m, Assert.Single(sources, x => x.Id == $"invoice:{firstInvoice.Id}" && x.Kind == "payablePriorInvoice").Amount);
        Assert.Equal(25m, Assert.Single(sources, x => x.Id == $"payment:0:{older.Id}" && x.Kind == "supplierPriorPayment").Amount);
        Assert.Equal(-25m, Assert.Single(sources, x => x.Id == $"payment:1:{corrected.Reversal!.Id}" && x.Kind == "supplierPaymentReversal").Amount);
        Assert.Equal(15m, Assert.Single(sources, x => x.Id == $"payment:0:{replacement.Id}" && x.Kind == "supplierPayment").Amount);
        Assert.Equal(row.Values["payable"], sources.Where(x => x.Kind == "payablePriorInvoice").Sum(x => x.Amount) -
            sources.Where(x => x.Id.StartsWith("payment:", StringComparison.Ordinal)).Sum(x => x.Amount));

        using var purchaser = await UserAsync(admin, "Purchasing Staff");
        var withoutFinance = (await purchaser.GetFromJsonAsync<BiReport>($"{Reports}/purchasing?{query}"))!;
        Assert.DoesNotContain(withoutFinance.Columns, x => x.Key is "payable" or "paidNet");
        Assert.Empty((await purchaser.GetFromJsonAsync<BiSources>(path))!.Items);
    }

    [SqlServerFact]
    public async Task Warehouse_turnover_uses_historical_average_and_posted_cost_and_lot_expiry_uses_signed_history()
    {
        using var admin = await fixture.AuthenticatedClientAsync();
        await using var scope = fixture.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ErpDbContext>();
        var day = BusinessCalendar.DateAt(DateTime.UtcNow).AddDays(-10);
        var clock = new PostingClock(day.AddDays(-1));
        var s = await SeedAsync(db, clock);
        var stock = new StockService(db, clock);
        var orders = new OrderService(db, stock, new FinanceService(db, clock), clock);
        await new LotService(db, clock).EnableAsync(s.Product, s.Actor, default);
        await PostAsync(stock, s, StockKind.Receipt, 10, 10, [new("OLD", 10, ExpiryDate: day)]);
        clock.Day = day;
        var sale = await OrderAsync(orders, s, OrderKind.Sales, s.Product, 2);
        sale = await FulfillAsync(orders, sale, s.Product, 2);
        await FulfillAsync(orders, sale, s.Product, 1, isReturn: true, lots: [new("OLD", 1)]);
        var count = await PostAsync(stock, s, StockKind.Count, 8, null, [new("OLD", 8)]);
        var query = $"from={day:yyyy-MM-dd}&to={day.AddDays(1):yyyy-MM-dd}&warehouseId={s.Warehouse:D}&productId={s.Product:D}";
        var before = Assert.Single((await admin.GetFromJsonAsync<BiReport>($"{Reports}/warehouse?{query}"))!.Items);
        Assert.Equal(10m, before.Values["openingQuantity"]);
        Assert.Equal(8m, before.Values["closingQuantity"]);
        Assert.Equal(100m, before.Values["openingValue"]);
        Assert.Equal(80m, before.Values["closingValue"]);
        Assert.Equal(10m, before.Values["costOfGoods"]);
        Assert.Equal(.1111m, before.Values["turnover"]);
        Assert.Equal(1m, before.Values["countDocuments"]);
        Assert.Equal(-1m, before.Values["countVariance"]);
        Assert.Equal(1m, before.Values["expiredLots"]);
        Assert.Equal(8m, before.Values["expiredQuantity"]);

        clock.Day = day.AddDays(2);
        var later = await PostAsync(stock, s, StockKind.Receipt, 10, 40, [new("NEW", 10, ExpiryDate: day.AddDays(4))]);
        await PostAsync(stock, s, StockKind.Adjustment, -8, null, [new("OLD", 8)]);
        var after = Assert.Single((await admin.GetFromJsonAsync<BiReport>($"{Reports}/warehouse?{query}"))!.Items);
        Assert.Equal(10m, after.Values["liveAvailable"]);
        foreach (var entry in before.Values.Where(x => x.Key != "liveAvailable")) Assert.Equal(entry.Value, after.Values[entry.Key]);
        var sources = (await admin.GetFromJsonAsync<BiSources>($"{Reports}/warehouse/sources?{query}&key={Uri.EscapeDataString(after.Key)}"))!;
        Assert.Contains(sources.Items, x => x.Id == $"stock:{count.Document.Id}" && x.Href == $"/ton-kho/chung-tu/{count.Document.Id}");
        Assert.Contains(sources.Items, x => x.Kind == "salesCredit");
        Assert.DoesNotContain(sources.Items, x => x.Id == $"stock:{later.Document.Id}");
    }

    [SqlServerFact]
    public async Task Procurement_and_warehouse_source_and_workbook_money_respect_permissions()
    {
        using var admin = await fixture.AuthenticatedClientAsync();
        await using var scope = fixture.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ErpDbContext>();
        var day = BusinessCalendar.DateAt(DateTime.UtcNow).AddDays(-2);
        var clock = new PostingClock(day);
        var s = await SeedAsync(db, clock);
        var stock = new StockService(db, clock);
        var orders = new OrderService(db, stock, new FinanceService(db, clock), clock);
        var order = await OrderAsync(orders, s, OrderKind.Purchase, s.Product, 2);
        await FulfillAsync(orders, order, s.Product, 2);
        var period = $"from={day:yyyy-MM-dd}&to={day:yyyy-MM-dd}";
        using var purchaser = await UserAsync(admin, "Purchasing Staff");
        using var viewer = await UserAsync(admin, "Viewer");
        var purchasing = $"purchasing?{period}&partnerId={s.Supplier:D}";
        var redacted = (await purchaser.GetFromJsonAsync<BiReport>($"{Reports}/{purchasing}"))!;
        Assert.DoesNotContain(redacted.Columns, x => x.Unit == "vnd");
        Assert.DoesNotContain(redacted.Metrics, x => x.Unit == "vnd");
        Assert.DoesNotContain("orderedValue", Assert.Single(redacted.Items).Values.Keys);
        var sources = (await purchaser.GetFromJsonAsync<BiSources>($"{Reports}/purchasing/sources?{period}&partnerId={s.Supplier:D}"))!;
        Assert.NotEmpty(sources.Items);
        Assert.All(sources.Items, x => Assert.Null(x.Amount));
        Assert.DoesNotContain(sources.Items, x => x.Kind is "purchaseInvoice" or "purchaseCredit");
        using var forbidden = await viewer.GetAsync($"{Reports}/{purchasing}");
        Assert.Equal(HttpStatusCode.Forbidden, forbidden.StatusCode);

        var warehouse = $"warehouse?{period}&warehouseId={s.Warehouse:D}";
        var visible = (await viewer.GetFromJsonAsync<BiReport>($"{Reports}/{warehouse}"))!;
        Assert.DoesNotContain(visible.Columns, x => x.Unit is "vnd" or "ratio");
        Assert.Equal(2m, Assert.Single(visible.Items).Values["closingQuantity"]);
        var warehouseWorkbook = await SheetAsync(viewer, $"warehouse/workbook?{period}&warehouseId={s.Warehouse:D}");
        Assert.Contains("Tồn cuối kỳ", warehouseWorkbook);
        Assert.DoesNotContain("Giá trị tồn cuối kỳ", warehouseWorkbook);
        var purchasingWorkbook = await SheetAsync(purchaser, $"purchasing/workbook?{period}&partnerId={s.Supplier:D}");
        Assert.Contains("Đơn mua tạo trong kỳ", purchasingWorkbook);
        Assert.DoesNotContain("Giá trị đơn tạo trong kỳ", purchasingWorkbook);
    }

    [SqlServerFact]
    public async Task Warehouse_overview_includes_exact_legacy_invoice_cost_only_when_its_complete_scope_is_visible()
    {
        using var admin = await fixture.AuthenticatedClientAsync();
        await using var scope = fixture.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ErpDbContext>();
        var day = BusinessCalendar.DateAt(DateTime.UtcNow).AddDays(-3);
        var clock = new PostingClock(day.AddDays(-1));
        var s = await SeedAsync(db, clock);
        var stock = new StockService(db, clock);
        var orders = new OrderService(db, stock, new FinanceService(db, clock), clock);
        var receipt = await stock.CreateAsync(new(Guid.NewGuid(), StockKind.Receipt, s.Warehouse, null, null,
            [new(s.Product, 2, 10), new(s.OtherProduct, 2, 40)]), s.Actor, default);
        await stock.PostAsync(receipt.Document.Id, s.Actor, default);
        clock.Day = day;
        var order = await orders.CreateAsync(new(Guid.NewGuid(), OrderKind.Sales, s.Customer, s.Warehouse, null,
            [new(s.Product, 1, 100), new(s.OtherProduct, 1, 200)]), s.Actor, default);
        order = await orders.TransitionAsync(order.Order.Id, "submit", new(order.Order.Version), s.Actor, default);
        order = await orders.TransitionAsync(order.Order.Id, "approve", new(order.Order.Version), s.Actor, default, canSelfApprove: true);
        order = await orders.FulfillAsync(order.Order.Id, new(Guid.NewGuid(), false, [new(s.Product, 1), new(s.OtherProduct, 1)]), s.Actor, default);
        var source = Assert.Single(order.Fulfillments).StockDocumentId;
        // Model a genuine pre-attribution invoice. Its posted total is available but its SKU split is not.
        Assert.Equal(2, await db.Set<StockLine>().Where(x => x.DocumentId == source)
            .ExecuteUpdateAsync(set => set.SetProperty(x => x.PostedSalesCost, (decimal?)null)));
        var query = $"from={day:yyyy-MM-dd}&to={day:yyyy-MM-dd}&warehouseId={s.Warehouse:D}";
        var whole = (await admin.GetFromJsonAsync<BiReport>($"{Reports}/warehouse?{query}"))!;
        Assert.Equal(2, whole.Items.Length);
        Assert.All(whole.Items, x => Assert.Null(x.Values["costOfGoods"]));
        Assert.Equal(50m, Assert.Single(whole.Metrics, x => x.Key == "costOfGoods").Value);
        Assert.Equal(.6667m, Assert.Single(whole.Metrics, x => x.Key == "turnover").Value);
        var partial = (await admin.GetFromJsonAsync<BiReport>($"{Reports}/warehouse?{query}&productId={s.Product:D}"))!;
        Assert.Null(Assert.Single(partial.Metrics, x => x.Key == "costOfGoods").Value);
        Assert.Null(Assert.Single(partial.Metrics, x => x.Key == "turnover").Value);
    }

    private sealed class PostingClock(DateOnly day) : TimeProvider
    {
        public DateOnly Day { get; set; } = day;
        public override DateTimeOffset GetUtcNow() => new(BusinessCalendar.StartUtc(Day).AddHours(8));
    }

    private sealed record Seed(Guid Product, Guid OtherProduct, Guid Warehouse, Guid Supplier, Guid Customer, Guid PaymentMethod, RequestActor Actor);

    private static async Task<Seed> SeedAsync(ErpDbContext db, TimeProvider clock)
    {
        var code = Guid.NewGuid().ToString("N")[..12];
        CatalogLookup Lookup(LookupKind kind, string suffix) => new() { Kind = kind, Code = code + suffix, Name = code + suffix };
        var category = Lookup(LookupKind.Category, "C");
        var unit = Lookup(LookupKind.Unit, "U");
        var warehouse = Lookup(LookupKind.Warehouse, "W");
        var payment = Lookup(LookupKind.PaymentMethod, "M");
        var supplier = new BusinessPartner { Kind = PartnerKind.Supplier, Code = code, Name = code };
        var customer = new BusinessPartner { Kind = PartnerKind.Customer, Code = code, Name = code, CreditLimit = 1000 };
        Product Item(string suffix) => new() { Sku = code + suffix, Name = code + suffix, CategoryId = category.Id, UnitId = unit.Id,
            PurchasePrice = 10, SalePrice = 10, CreatedAtUtc = clock.GetUtcNow().UtcDateTime, UpdatedAtUtc = clock.GetUtcNow().UtcDateTime };
        var product = Item("A");
        var other = Item("B");
        db.AddRange(category, unit, warehouse, payment, supplier, customer, product, other);
        await db.SaveChangesAsync();
        return new(product.Id, other.Id, warehouse.Id, supplier.Id, customer.Id, payment.Id, new(null, code));
    }

    private static async Task<OrderDetail> OrderAsync(OrderService service, Seed s, OrderKind kind, Guid product, decimal quantity, DateOnly? expected = null)
    {
        var order = await service.CreateAsync(new(Guid.NewGuid(), kind, kind == OrderKind.Purchase ? s.Supplier : s.Customer,
            s.Warehouse, null, [new(product, quantity, 10)], expected), s.Actor, default);
        order = await service.TransitionAsync(order.Order.Id, "submit", new(order.Order.Version), s.Actor, default);
        return await service.TransitionAsync(order.Order.Id, "approve", new(order.Order.Version), s.Actor, default, canSelfApprove: true);
    }

    private static Task<OrderDetail> FulfillAsync(OrderService service, OrderDetail order, Guid product, decimal quantity,
        bool isReturn = false, StockLotInput[]? lots = null) =>
        service.FulfillAsync(order.Order.Id, new(Guid.NewGuid(), isReturn, [new(product, quantity, Lots: lots)]),
            new RequestActor(null, "bi-operations-test"), default);

    private static async Task<StockDocumentResponse> PostAsync(StockService stock, Seed s, StockKind kind, decimal quantity, decimal? cost, StockLotInput[] lots)
    {
        var draft = await stock.CreateAsync(new(Guid.NewGuid(), kind, s.Warehouse, null,
            kind is StockKind.Count or StockKind.Adjustment ? "BI test" : null, [new(s.Product, quantity, cost, Lots: lots)]), s.Actor, default);
        return await stock.PostAsync(draft.Document.Id, s.Actor, default, version: draft.Document.Version);
    }

    private async Task<HttpClient> UserAsync(HttpClient admin, string role)
    {
        var email = $"bi-operations-{Guid.NewGuid():N}@minierp.example";
        var password = Guid.NewGuid().ToString("N") + "Aa7!";
        using var created = await admin.PostAsJsonAsync("/api/v1/users", new CreateUserRequest(email, "BI test", password, role));
        created.EnsureSuccessStatusCode();
        return await fixture.AuthenticatedClientAsync(email, password);
    }

    private static async Task<string> SheetAsync(HttpClient client, string suffix)
    {
        using var workbook = new ZipArchive(new MemoryStream(await client.GetByteArrayAsync($"{Reports}/{suffix}")));
        using var sheet = new StreamReader(workbook.GetEntry("xl/worksheets/sheet1.xml")!.Open());
        return await sheet.ReadToEndAsync();
    }
}

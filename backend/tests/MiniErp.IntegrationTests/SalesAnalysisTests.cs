using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using MiniErp.Application;
using MiniErp.Application.Auth;
using MiniErp.Application.Finance;
using MiniErp.Application.Orders;
using MiniErp.Application.Reporting;
using MiniErp.Domain;
using MiniErp.Domain.Catalog;
using MiniErp.Domain.Finance;
using MiniErp.Domain.Inventory;
using MiniErp.Domain.Orders;
using MiniErp.Infrastructure.Catalog;
using MiniErp.Infrastructure.Finance;
using MiniErp.Infrastructure.Inventory;
using MiniErp.Infrastructure.Orders;
using MiniErp.Infrastructure.Persistence;
using MiniErp.Infrastructure.Reporting;

namespace MiniErp.IntegrationTests;

[Collection("SqlServer")]
public sealed class SalesAnalysisTests(ErpFixture fixture)
{
    private sealed class PostingClock(DateTime utc) : TimeProvider
    {
        public DateTime Utc { get; set; } = utc;
        public override DateTimeOffset GetUtcNow() => new(Utc);
    }

    [SqlServerFact]
    public async Task Sales_BI_preserves_exact_cents_across_periods_and_links_only_permitted_sources()
    {
        await using var scope = fixture.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ErpDbContext>();
        var day = new DateOnly(2098, 1, 1);
        var start = BusinessCalendar.StartUtc(day);
        var clock = new PostingClock(start.AddTicks(-1));
        var stock = new StockService(db, clock);
        var finance = new FinanceService(db, clock);
        var orders = new OrderService(db, stock, finance, clock);
        var quotes = new QuotationService(db, orders, new PricingService(db, clock, new ProductUnitService(db, clock)), clock, new OrderApprovalPolicy(null));
        var report = new SalesAnalysis(db, clock);
        var ct = CancellationToken.None;
        var code = Guid.NewGuid().ToString("N")[..10];
        var user = await db.Users.AsNoTracking().SingleAsync(x => x.NormalizedEmail == fixture.AdminEmail.ToUpperInvariant(), ct);
        var actor = new RequestActor(user.Id, code);
        CatalogLookup Lookup(LookupKind kind, string suffix) => new() { Kind = kind, Code = code + suffix, Name = code + suffix };
        var warehouse = Lookup(LookupKind.Warehouse, "W");
        var category = Lookup(LookupKind.Category, "C");
        var currentCategory = Lookup(LookupKind.Category, "C2");
        var unit = Lookup(LookupKind.Unit, "U");
        var paymentMethod = Lookup(LookupKind.PaymentMethod, "P");
        var customer = new BusinessPartner { Kind = PartnerKind.Customer, Code = code, Name = code };
        var product = new Product { Sku = code, Name = code, Category = category, Unit = unit, SalePrice = 1,
            CreatedAtUtc = clock.Utc, UpdatedAtUtc = clock.Utc };
        db.AddRange(warehouse, currentCategory, product, customer, paymentMethod);
        await db.SaveChangesAsync(ct);
        var receipt = await stock.CreateAsync(new(Guid.NewGuid(), StockKind.Receipt, warehouse.Id, null, null,
            [new(product.Id, 3, 1)]), actor, ct);
        await stock.PostAsync(receipt.Document.Id, actor, ct);

        var quote = await quotes.SaveAsync(null, new QuotationInput(Guid.NewGuid(), customer.Id, warehouse.Id, day.AddDays(-1),
            day.AddDays(7), null, 3, null, null, 0, 2.98m, [new(product.Id, 3, 1)]), actor, true, ct);
        foreach (var action in new[] { "submit", "approve", "mark-sent", "accept" })
            quote = await quotes.TransitionAsync(quote.Quotation.Id, action, new(quote.Quotation.Version, "Đã duyệt"),
                actor, true, true, true, ct);
        var sale = await quotes.ConvertAsync(quote.Quotation.Id, new(quote.Quotation.Version), actor, ct);
        sale = await orders.TransitionAsync(sale.Order.Id, "submit", new(sale.Order.Version), actor, ct);
        sale = await orders.TransitionAsync(sale.Order.Id, "approve", new(sale.Order.Version), actor, ct, canSelfApprove: true);
        var orderId = sale.Order.Id;
        async Task<OrderDetail> Move(bool returning) =>
            await orders.FulfillAsync(orderId, new(Guid.NewGuid(), returning, [new(product.Id, 1)]), actor, ct);
        await Move(false);

        clock.Utc = start;
        await Move(false);
        var endTick = start.AddDays(1).AddTicks(-1);
        clock.Utc = endTick;
        sale = await Move(false);
        var paidInvoice = await db.Set<FinanceInvoice>().SingleAsync(i => i.OrderId == orderId &&
            i.IssuedAtUtc == endTick && !i.IsCredit, ct);
        var payment = await finance.PayAsync(new PaymentInput(Guid.NewGuid(), customer.Id, FinanceDirection.Receivable, false,
            paymentMethod.Id, .01m, null, [new(paidInvoice.Id, .01m)]), actor, ct);
        sale = await Move(true);
        await orders.ReverseAsync(orderId, sale.Fulfillments.Single(f => f.IsReturn).Id, actor, ct);
        clock.Utc = start.AddDays(1);
        await Move(true);

        await db.Products.Where(x => x.Id == product.Id).ExecuteUpdateAsync(x => x.SetProperty(p => p.CategoryId, currentCategory.Id), ct);
        var full = new HashSet<string> { Permissions.ViewReports, Permissions.ViewSales, Permissions.ViewSensitiveReports,
            Permissions.ViewFinance, Permissions.ViewCatalog };
        var scopeDay = new BiFilter(day, day, warehouse.Id, customer.Id);
        var time = await report.RunAsync(scopeDay, full, ct);
        Assert.Equal("2098-01-01", Assert.Single(time.Items).Key);
        Assert.Equal(.01m, Metric(time, "revenue"));
        Assert.Equal(2m, Metric(time, "cost"));
        Assert.Equal(-1.99m, Metric(time, "grossProfit"));
        Assert.Equal(.01m, Metric(time, "cash"));
        Assert.Equal(0, Metric(time, "orders"));
        Assert.Null(Metric(time, "deliveryCompletion"));
        Assert.Null(Metric(time, "quoteConversion"));
        var categoryReport = await report.RunAsync(scopeDay with { Group = "category" }, full, ct);
        var categoryRow = Assert.Single(categoryReport.Items);
        Assert.Equal(currentCategory.Id.ToString(), categoryRow.Key);
        Assert.Equal(.01m, categoryRow.Values["revenue"]);
        Assert.DoesNotContain(categoryReport.Metrics, m => m.Key == "cash");
        var sku = await report.RunAsync(scopeDay with { Group = "product", Search = code }, full, ct);
        Assert.Equal(.01m, Assert.Single(sku.Items).Values["revenue"]);

        var sourceFilter = scopeDay with { Group = "product", Key = product.Id.ToString() };
        var invoices = await report.SourcesAsync(sourceFilter, full, ct);
        Assert.Equal(4, invoices.Total);
        Assert.Equal(.01m, invoices.Items.Sum(x => x.Amount));
        Assert.Contains(invoices.Items, x => x.AtUtc == endTick);
        Assert.All(invoices.Items, x => Assert.StartsWith("/tai-chinh?", x.Href));
        var noFinance = full.Where(x => x != Permissions.ViewFinance).ToHashSet();
        var sources = await report.SourcesAsync(sourceFilter, noFinance, ct);
        var source = Assert.Single(sources.Items);
        Assert.Equal("order:" + orderId, source.Id);
        Assert.Equal("/ban-hang/" + orderId, source.Href);

        var cohort = await report.RunAsync(scopeDay with { From = day.AddDays(-1), Group = "responsible" }, full, ct);
        Assert.Equal(user.Id.ToString(), Assert.Single(cohort.Items).Key);
        Assert.Equal(.02m, Metric(cohort, "orderValue"));
        Assert.Equal(.02m, Metric(cohort, "averageOrderValue"));
        Assert.Equal(100m, Metric(cohort, "quoteConversion"));
        Assert.Equal(100m, Metric(cohort, "deliveryCompletion"));
        Assert.Equal(0m, Metric(cohort, "returnRate"));

        await db.Database.ExecuteSqlInterpolatedAsync($"""
            UPDATE inventory.DocumentLines SET PostedSalesCost=NULL WHERE DocumentId={paidInvoice.StockDocumentId} AND ProductId={product.Id}
            """, ct);
        var legacy = await report.RunAsync(scopeDay with { ProductId = product.Id }, full, ct);
        Assert.Equal(.01m, Metric(legacy, "revenue"));
        Assert.Null(Assert.Single(legacy.Items).Values["cost"]);
        Assert.Equal(2m, Metric(legacy, "cost"));
        Assert.Equal(-1.99m, Metric(legacy, "grossProfit"));
        Assert.Equal(2m, Metric(await report.RunAsync(scopeDay, full, ct), "cost"));

        var cashDay = day.AddDays(2);
        clock.Utc = BusinessCalendar.StartUtc(cashDay).AddHours(2);
        var correction = await finance.ReversePaymentAsync(payment.Id, new(Guid.NewGuid(), "Đảo phiếu thu thử nghiệm"), actor, ct);
        var cashOnly = scopeDay with { From = cashDay, To = cashDay };
        var cashReport = await report.RunAsync(cashOnly, full, ct);
        var cashRow = Assert.Single(cashReport.Items);
        Assert.Equal(0m, cashRow.Values["sources"]);
        Assert.Equal(-.01m, cashRow.Values["cash"]);
        Assert.Equal(-.01m, Metric(cashReport, "cash"));
        var reversal = Assert.Single((await report.SourcesAsync(cashOnly with { Key = cashRow.Key }, full, ct)).Items);
        Assert.Equal("payment-reversal:" + correction.Reversal!.Id, reversal.Id);
        Assert.Equal(-.01m, reversal.Amount);
        Assert.Equal(0, (await report.SourcesAsync(cashOnly with { Key = cashRow.Key }, noFinance, ct)).Total);
        var cashByCustomer = await report.RunAsync(cashOnly with { Group = "customer" }, full, ct);
        Assert.Equal(customer.Id.ToString(), Assert.Single(cashByCustomer.Items).Key);

        var quoteDay = day.AddDays(3);
        clock.Utc = BusinessCalendar.StartUtc(quoteDay).AddHours(2);
        var draft = await quotes.SaveAsync(null, new QuotationInput(Guid.NewGuid(), customer.Id, warehouse.Id, quoteDay,
            quoteDay.AddDays(7), null, 3, null, null, 0, 0, [new(product.Id, 1, 1)]), actor, true, ct);
        var quoteOnly = scopeDay with { From = quoteDay, To = quoteDay };
        foreach (var group in new[] { "time", "customer", "responsible" })
        {
            var quoteReport = await report.RunAsync(quoteOnly with { Group = group }, noFinance, ct);
            var quoteRow = Assert.Single(quoteReport.Items);
            Assert.Equal(0m, quoteRow.Values["orders"]);
            Assert.Equal(1m, quoteRow.Values["quotes"]);
            Assert.Equal(0m, Metric(quoteReport, "quoteConversion"));
            var quoteSource = Assert.Single((await report.SourcesAsync(quoteOnly with { Group = group, Key = quoteRow.Key }, noFinance, ct)).Items);
            Assert.Equal("/bao-gia/" + draft.Quotation.Id, quoteSource.Href);
        }
    }

    [SqlServerFact]
    public async Task Sales_BI_totals_use_legacy_invoice_cost_only_when_the_filter_includes_every_line()
    {
        await using var scope = fixture.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ErpDbContext>();
        var ct = CancellationToken.None;
        var day = new DateOnly(2098, 2, 5);
        var clock = new PostingClock(BusinessCalendar.StartUtc(day).AddHours(3));
        var stock = new StockService(db, clock);
        var orders = new OrderService(db, stock, new FinanceService(db, clock), clock);
        var report = new SalesAnalysis(db, clock);
        var code = Guid.NewGuid().ToString("N")[..10];
        var actor = new RequestActor(null, code);
        CatalogLookup Lookup(LookupKind kind, string suffix) => new() { Kind = kind, Code = code + suffix, Name = code + suffix };
        var warehouse = Lookup(LookupKind.Warehouse, "W");
        var category = Lookup(LookupKind.Category, "C");
        var unit = Lookup(LookupKind.Unit, "U");
        Product Item(string suffix) => new() { Sku = code + suffix, Name = code + suffix, Category = category, Unit = unit,
            CreatedAtUtc = clock.Utc, UpdatedAtUtc = clock.Utc };
        var first = Item("A");
        var second = Item("B");
        var customer = new BusinessPartner { Kind = PartnerKind.Customer, Code = code, Name = code };
        db.AddRange(warehouse, first, second, customer);
        await db.SaveChangesAsync(ct);
        var receipt = await stock.CreateAsync(new(Guid.NewGuid(), StockKind.Receipt, warehouse.Id, null, null,
            [new(first.Id, 1, 30), new(second.Id, 1, 40)]), actor, ct);
        await stock.PostAsync(receipt.Document.Id, actor, ct);
        var order = await orders.CreateAsync(new(Guid.NewGuid(), OrderKind.Sales, customer.Id, warehouse.Id, null,
            [new(first.Id, 1, 100), new(second.Id, 1, 120)]), actor, ct);
        order = await orders.TransitionAsync(order.Order.Id, "submit", new(order.Order.Version), actor, ct);
        order = await orders.TransitionAsync(order.Order.Id, "approve", new(order.Order.Version), actor, ct, canSelfApprove: true);
        order = await orders.FulfillAsync(order.Order.Id, new(Guid.NewGuid(), false, [new(first.Id, 1), new(second.Id, 1)]), actor, ct);
        var documentId = Assert.Single(order.Fulfillments).StockDocumentId;
        Assert.Equal(2, await db.Database.ExecuteSqlInterpolatedAsync($"""
            UPDATE inventory.DocumentLines SET PostedSalesCost=NULL WHERE DocumentId={documentId}
            """, ct));

        var grants = new HashSet<string> { Permissions.ViewReports, Permissions.ViewSales, Permissions.ViewSensitiveReports };
        var filter = new BiFilter(day, day, warehouse.Id, customer.Id);
        foreach (var group in new[] { "customer", "product", "category" })
        {
            var whole = await report.RunAsync(filter with { Group = group }, grants, ct);
            Assert.Equal(70m, Metric(whole, "cost"));
            Assert.Equal(150m, Metric(whole, "grossProfit"));
            Assert.Equal(68.18m, Metric(whole, "grossMargin"));
            if (group != "customer") Assert.All(whole.Items, row => Assert.Null(row.Values["cost"]));
        }
        var partial = await report.RunAsync(filter with { Group = "product", ProductId = first.Id }, grants, ct);
        Assert.Equal(100m, Metric(partial, "revenue"));
        Assert.Null(Metric(partial, "cost"));
        Assert.Null(Metric(partial, "grossProfit"));
        Assert.Null(Metric(partial, "grossMargin"));
    }

    [SqlServerFact]
    public async Task Sales_BI_denies_missing_module_grants_and_omits_sensitive_values_and_invoice_links()
    {
        await using var scope = fixture.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ErpDbContext>();
        var ct = CancellationToken.None;
        var day = new DateOnly(2098, 1, 1);
        var report = new SalesAnalysis(db, new PostingClock(BusinessCalendar.StartUtc(day.AddDays(1))));
        var grants = new HashSet<string> { Permissions.ViewReports, Permissions.ViewSales };
        var filter = new BiFilter(day, day, WarehouseId: Guid.NewGuid());
        var forbidden = await Assert.ThrowsAsync<ErpException>(() => report.RunAsync(filter, new HashSet<string> { Permissions.ViewReports }, ct));
        Assert.Equal(FailureKind.Forbidden, forbidden.Kind);
        var invalid = await Assert.ThrowsAsync<ErpException>(() => report.SourcesAsync(filter with { Group = "time", Grain = "month", Key = "2098-01-02" }, grants, ct));
        Assert.Equal(FailureKind.Invalid, invalid.Kind);
        var empty = await report.RunAsync(filter, grants, ct);
        Assert.Equal(0, empty.Total);
        Assert.Null(Metric(empty, "averageOrderValue"));
        Assert.Null(Metric(empty, "returnRate"));
        Assert.DoesNotContain(empty.Columns, c => c.Key is "revenue" or "cost" or "grossProfit");
        Assert.DoesNotContain(empty.Metrics, m => m.Key is "revenue" or "cost" or "grossProfit" or "cash");
    }

    private static decimal? Metric(BiReport report, string key) => Assert.Single(report.Metrics, m => m.Key == key).Value;
}

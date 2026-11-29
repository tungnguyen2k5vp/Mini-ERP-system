using System.Net;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using MiniErp.Application;
using MiniErp.Application.Assistant;
using MiniErp.Application.Auth;
using MiniErp.Application.Inventory;
using MiniErp.Application.Reporting;
using MiniErp.Domain;
using MiniErp.Domain.Catalog;
using MiniErp.Domain.Inventory;
using MiniErp.Domain.Orders;
using MiniErp.Infrastructure.Assistant;
using MiniErp.Infrastructure.Finance;
using MiniErp.Infrastructure.Inventory;
using MiniErp.Infrastructure.Orders;
using MiniErp.Infrastructure.Persistence;
using MiniErp.Infrastructure.Reporting;

namespace MiniErp.IntegrationTests;

[Collection("SqlServer")]
public sealed class AssistantEvidenceTests(ErpFixture fixture)
{
    private const string Assistant = "/api/v1/assistant";

    [SqlServerFact]
    public async Task Knowledge_access_and_supported_intents_are_enforced_at_the_HTTP_boundary()
    {
        using var admin = await fixture.AuthenticatedClientAsync();
        var email = $"assistant-evidence-{Guid.NewGuid():N}@minierp.example";
        var password = Guid.NewGuid().ToString("N") + "Aa7!";
        await ReadAsync<UserAccount>(admin.PostAsJsonAsync("/api/v1/users", new CreateUserRequest(email, "Nhân viên kiểm tra", password, "Sales Staff")));
        using var seller = await fixture.AuthenticatedClientAsync(email, password);
        var sources = (await seller.GetFromJsonAsync<AssistantSource[]>(Assistant + "/knowledge"))!;
        Assert.Contains(sources, x => x.Id == "workflow.sales");
        Assert.DoesNotContain(sources, x => x.Id is "workflow.finance" or "workflow.access");
        using var allowed = await seller.GetAsync(Assistant + "/knowledge/workflow/sales");
        Assert.Equal(HttpStatusCode.OK, allowed.StatusCode);
        Assert.Equal("no-store", allowed.Headers.CacheControl?.ToString());
        Assert.Equal("/tro-ly/tai-lieu/workflow/sales", (await allowed.Content.ReadFromJsonAsync<AssistantSource>())!.Href);
        await StatusAsync(HttpStatusCode.NotFound, seller.GetAsync(Assistant + "/sources/workflow.finance"));
        await StatusAsync(HttpStatusCode.NotFound, seller.GetAsync(Assistant + "/sources/workflow.unknown"));
        await StatusAsync(HttpStatusCode.NotFound, seller.GetAsync(Assistant + "/knowledge/workflow/finance"));
        await StatusAsync(HttpStatusCode.BadRequest, seller.PostAsJsonAsync(Assistant + "/conversations", new AssistantCreateInput("sql")));

        var knowledge = await ReadAsync<AssistantConversationRow>(seller.PostAsJsonAsync(Assistant + "/conversations", new AssistantCreateInput("knowledge")));
        var knowledgePath = $"{Assistant}/conversations/{knowledge.Id}/turns";
        var explicitGuide = await ReadAsync<AssistantTurnResponse>(seller.PostAsJsonAsync(knowledgePath,
            new AssistantAskInput(Guid.NewGuid(), "Giải thích cách giao hàng", "workflow.sales")));
        Assert.Equal("workflow.sales", Assert.Single(explicitGuide.Evidence!.Sources).Id);
        Assert.Null(explicitGuide.Answer);
        var hiddenGuide = await ReadAsync<AssistantTurnResponse>(seller.PostAsJsonAsync(knowledgePath,
            new AssistantAskInput(Guid.NewGuid(), "Đọc tài liệu công nợ", "workflow.finance")));
        Assert.Equal("insufficient_evidence", hiddenGuide.Outcome);
        Assert.Empty(hiddenGuide.Evidence!.Sources);
        await StatusAsync(HttpStatusCode.BadRequest, seller.PostAsJsonAsync(knowledgePath,
            new AssistantAskInput(Guid.NewGuid(), "Giải thích cách bán hàng", "workflow.sales", To: new DateOnly(2026, 1, 1))));

        var business = await ReadAsync<AssistantConversationRow>(seller.PostAsJsonAsync(Assistant + "/conversations", new AssistantCreateInput("business")));
        var businessPath = $"{Assistant}/conversations/{business.Id}/turns";
        await StatusAsync(HttpStatusCode.Forbidden, seller.PostAsJsonAsync(businessPath,
            new AssistantAskInput(Guid.NewGuid(), "Doanh thu kỳ này", "revenue")));
        await StatusAsync(HttpStatusCode.BadRequest, seller.PostAsJsonAsync(businessPath,
            new AssistantAskInput(Guid.NewGuid(), "Tìm dữ liệu", "raw-sql")));
    }

    [SqlServerFact]
    public async Task Typed_evidence_matches_sales_BI_cutoffs_and_never_sends_inventory_money()
    {
        await using var scope = fixture.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ErpDbContext>();
        var day = new DateOnly(2097, 3, 1);
        var start = BusinessCalendar.StartUtc(day);
        var clock = new FixedClock { Utc = start.AddTicks(-1) };
        var stock = new StockService(db, clock);
        var finance = new FinanceService(db, clock);
        var orders = new OrderService(db, stock, finance, clock);
        var report = new SalesAnalysis(db, clock);
        var evidence = new AssistantEvidence(report, new PlanningService(db, orders, clock), new OperationsReport(db, clock),
            new InventoryReport(db), new FinanceReport(db, clock), orders, clock);
        var code = Guid.NewGuid().ToString("N")[..10];
        var ct = CancellationToken.None;
        var actor = new RequestActor(null, code);
        CatalogLookup Lookup(LookupKind kind, string suffix) => new() { Kind = kind, Code = code + suffix, Name = code + suffix };
        var warehouse = Lookup(LookupKind.Warehouse, "W");
        var customer = new BusinessPartner { Code = code, Name = code, Kind = PartnerKind.Customer, PaymentTermsDays = 0 };
        var product = new Product { Sku = code, Name = code, Category = Lookup(LookupKind.Category, "C"),
            Unit = Lookup(LookupKind.Unit, "U"), SalePrice = 21, CreatedAtUtc = clock.Utc, UpdatedAtUtc = clock.Utc };
        db.AddRange(warehouse, customer, product);
        await db.SaveChangesAsync(ct);
        var receipt = await stock.CreateAsync(new(Guid.NewGuid(), StockKind.Receipt, warehouse.Id, null, null, [new(product.Id, 8, 13)]), actor, ct);
        await stock.PostAsync(receipt.Document.Id, actor, ct);
        async Task<int> ApproveSale()
        {
            var order = await orders.CreateAsync(new(Guid.NewGuid(), OrderKind.Sales, customer.Id, warehouse.Id, null,
                [new(product.Id, 4, 21)]), actor, ct);
            order = await orders.TransitionAsync(order.Order.Id, "submit", new(order.Order.Version), actor, ct);
            order = await orders.TransitionAsync(order.Order.Id, "approve", new(order.Order.Version), actor, ct, canSelfApprove: true);
            return order.Order.Id;
        }
        var partialId = await ApproveSale();
        await orders.FulfillAsync(partialId, new(Guid.NewGuid(), false, [new(product.Id, 1)]), actor, ct);
        clock.Utc = start;
        await orders.FulfillAsync(partialId, new(Guid.NewGuid(), false, [new(product.Id, 2)]), actor, ct);
        var approvedId = await ApproveSale();
        clock.Utc = start.AddDays(2).AddHours(3);
        var grants = Permissions.All.ToHashSet(StringComparer.Ordinal);
        var ask = new AssistantAskInput(Guid.NewGuid(), "Bất kể nội dung câu hỏi, chỉ trả số liệu từ báo cáo đã chọn.",
            "revenue-comparison", day, day.AddDays(1), warehouse.Id, product.Id, customer.Id);
        var actual = await evidence.BuildAsync("business", ask, grants, ct);
        var filter = new BiFilter(day, day.AddDays(1), warehouse.Id, customer.Id, product.Id);
        Assert.Equal(Metric(await report.RunAsync(filter, grants, ct)), actual.Rows[0].Values["revenue"]);
        Assert.Equal(Metric(await report.RunAsync(filter with { From = day.AddDays(-2), To = day.AddDays(-1) }, grants, ct)),
            actual.Rows[1].Values["revenue"]);
        Assert.Equal(new decimal?[] { 42, 21, 21 }, actual.Rows.Select(row => row.Values["revenue"]));
        Assert.Equal(new[] { Permissions.ViewReports, Permissions.ViewSales, Permissions.ViewSensitiveReports }, actual.RequiredGrants);
        Assert.Contains("from=2097-02-27&to=2097-02-28", actual.Sources[1].Href);
        Assert.All(actual.Sources, source =>
        {
            Assert.Contains($"warehouseId={warehouse.Id:D}", source.Href);
            Assert.Contains($"productId={product.Id:D}", source.Href);
            Assert.Contains($"partnerId={customer.Id:D}", source.Href);
        });
        var top = await evidence.BuildAsync("business", ask with { Intent = "top-products" }, grants, ct);
        Assert.Contains("group=product", Assert.Single(top.Sources).Href);
        Assert.Equal(42m, Assert.Single(top.Rows).Values["revenue"]);

        var inWarehouse = await evidence.BuildAsync("inventory", new AssistantAskInput(Guid.NewGuid(), "So sánh tồn kho",
            "warehouse-comparison", WarehouseId: warehouse.Id, ProductId: product.Id), grants, ct);
        Assert.Equal(new[] { Permissions.ViewInventory }, inWarehouse.RequiredGrants);
        Assert.All(inWarehouse.Columns, col => Assert.Equal("quantity", col.Unit));
        var position = Assert.Single(inWarehouse.Rows);
        Assert.Equal(5, position.Values["onHand"]);
        Assert.Equal(5, position.Values["reserved"]);
        Assert.Equal(0, position.Values["available"]);
        Assert.DoesNotContain(position.Values.Keys, key => key.Contains("cost", StringComparison.OrdinalIgnoreCase));
        Assert.Contains($"warehouseId={warehouse.Id:D}&productId={product.Id:D}", Assert.Single(inWarehouse.Sources).Href);
        var badFilter = await Assert.ThrowsAsync<ErpException>(() => evidence.BuildAsync("inventory",
            new AssistantAskInput(Guid.NewGuid(), "So sánh tồn kho", "warehouse-comparison", From: day, ProductId: product.Id), grants, ct));
        Assert.Equal("assistant_filters", badFilter.Code);
        var wrongMode = await Assert.ThrowsAsync<ErpException>(() => evidence.BuildAsync("inventory", ask, grants, ct));
        Assert.Equal("assistant_intent", wrongMode.Code);

        var open = await evidence.BuildAsync("business", new AssistantAskInput(Guid.NewGuid(), "Đơn đang giao", "open-orders", PartnerId: customer.Id), grants, ct);
        Assert.Equal(new[] { Permissions.ViewSales }, open.RequiredGrants);
        Assert.Equal(new[] { $"/ban-hang/{approvedId}", $"/ban-hang/{partialId}" }, open.Sources.Select(source => source.Href));
        Assert.All(open.Rows, row => Assert.Equal(1m, Assert.Single(row.Values).Value));
        var aging = await evidence.BuildAsync("business", new AssistantAskInput(Guid.NewGuid(), "Công nợ quá hạn",
            "aging", To: day.AddDays(2), PartnerId: customer.Id), grants, ct);
        Assert.Equal(new[] { Permissions.ViewFinance }, aging.RequiredGrants);
        Assert.Equal(63m, Assert.Single(aging.Rows).Values["overdue"]);
        Assert.Equal($"/tai-chinh?direction=1&tab=statement&partnerId={customer.Id:D}&asOfDate=2097-03-03", Assert.Single(aging.Sources).Href);
    }

    private sealed class FixedClock : TimeProvider
    {
        public DateTime Utc { get; set; }
        public override DateTimeOffset GetUtcNow() => new(Utc);
    }

    [SqlServerFact]
    public async Task Inventory_movement_matches_ledger_and_overstock_uses_only_active_maximum_before_paging()
    {
        await using var scope = fixture.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ErpDbContext>();
        var day = new DateOnly(2097, 7, 9);
        var start = BusinessCalendar.StartUtc(day);
        var clock = new FixedClock { Utc = start.AddTicks(-1) };
        var stock = new StockService(db, clock);
        var finance = new FinanceService(db, clock);
        var orders = new OrderService(db, stock, finance, clock);
        var operations = new OperationsReport(db, clock);
        var planning = new PlanningService(db, orders, clock);
        var evidence = new AssistantEvidence(new SalesAnalysis(db, clock), planning, operations,
            new InventoryReport(db), new FinanceReport(db, clock), orders, clock);
        var code = Guid.NewGuid().ToString("N")[..10];
        var actor = new RequestActor(null, code);
        var ct = CancellationToken.None;
        CatalogLookup Lookup(LookupKind kind, string suffix) => new() { Kind = kind, Code = code + suffix, Name = code + suffix };
        var warehouse = Lookup(LookupKind.Warehouse, "W");
        var unit = Lookup(LookupKind.Unit, "U");
        var category = Lookup(LookupKind.Category, "C");
        var products = Enumerable.Range(0, 14).Select(i => new Product { Sku = $"{code}-{i:00}", Name = $"{code}-{i:00}",
            Unit = unit, Category = category, CreatedAtUtc = clock.Utc, UpdatedAtUtc = clock.Utc }).ToArray();
        var excess = products[^1];
        db.Add(warehouse);
        db.AddRange(products);
        await db.SaveChangesAsync(ct);
        async Task Post(StockKind kind, params StockLineInput[] lines)
        {
            var doc = await stock.CreateAsync(new(Guid.NewGuid(), kind, warehouse.Id, null, null, lines), actor, ct);
            await stock.PostAsync(doc.Document.Id, actor, ct);
        }
        await Post(StockKind.Receipt, products.Select(product => new StockLineInput(product.Id, 10, 19)).ToArray());
        clock.Utc = start;
        await Post(StockKind.Receipt, new StockLineInput(excess.Id, 4, 19));
        await Post(StockKind.Issue, new StockLineInput(excess.Id, 2, null));
        await planning.SavePolicyAsync(warehouse.Id, products[0].Id, new(1, 5, 1, 2, 4, 3, 1, 1, null, false, null), actor, ct);
        await planning.SavePolicyAsync(warehouse.Id, excess.Id, new(1, 5, 1, 2, 4, 3, 1, 1, null, true, null), actor, ct);
        var grants = new HashSet<string> { Permissions.ViewInventory, Permissions.ViewReports, Permissions.ViewSensitiveReports };
        var moveQuery = new AssistantAskInput(Guid.NewGuid(), "Tóm tắt biến động theo kho", "movements", day, day, warehouse.Id);
        var movements = await evidence.BuildAsync("inventory", moveQuery, grants, ct);
        var expected = await operations.StockAsync(day, day, warehouse.Id, "all", 1, 12, ct);
        Assert.Equal(expected.Items.Count, movements.Rows.Length);
        Assert.All(expected.Items, row => Assert.Equal(unit.Name, row.UnitName));
        Assert.All(movements.Rows, row => Assert.EndsWith($"({unit.Name})", row.Label));
        Assert.Equal(new[] { Permissions.ViewInventory, Permissions.ViewReports }, movements.RequiredGrants);
        Assert.All(movements.Columns, column => Assert.Equal("quantity", column.Unit));
        Assert.Equal(expected.Items.Select(row => (row.Opening, row.Received, row.Issued, row.Closing)),
            movements.Rows.Select(row => (row.Values["opening"]!.Value, row.Values["received"]!.Value, row.Values["issued"]!.Value, row.Values["closing"]!.Value)));
        Assert.Equal($"/bao-cao?filter=all&from=2097-07-09&to=2097-07-09&warehouseId={warehouse.Id:D}", Assert.Single(movements.Sources).Href);
        var forbidden = await Assert.ThrowsAsync<ErpException>(() => evidence.BuildAsync("inventory", moveQuery,
            new HashSet<string> { Permissions.ViewInventory }, ct));
        Assert.Equal(FailureKind.Forbidden, forbidden.Kind);
        var unsupportedProduct = await Assert.ThrowsAsync<ErpException>(() => evidence.BuildAsync("inventory", moveQuery with { ProductId = excess.Id }, grants, ct));
        Assert.Equal("assistant_filters", unsupportedProduct.Code);

        var overstockQuery = new AssistantAskInput(Guid.NewGuid(), "Tồn vượt mức", "overstock", WarehouseId: warehouse.Id);
        var overstock = await evidence.BuildAsync("inventory", overstockQuery, grants, ct);
        Assert.Equal(new[] { Permissions.ViewInventory }, overstock.RequiredGrants);
        var overstockRow = Assert.Single(overstock.Rows);
        Assert.Contains(excess.Sku, overstockRow.Label);
        Assert.Equal(12m, overstockRow.Values["onHand"]);
        Assert.Equal(5m, overstockRow.Values["maximum"]);
        Assert.Equal(7m, overstockRow.Values["excess"]);
        Assert.Equal($"/hoach-dinh-ton-kho/{warehouse.Id:D}/{excess.Id:D}", Assert.Single(overstock.Sources).Href);
        Assert.All(overstock.Columns, column => Assert.Equal("quantity", column.Unit));
        var missingPolicy = await evidence.BuildAsync("inventory", overstockQuery with { ProductId = products[1].Id }, grants, ct);
        Assert.False(missingPolicy.Sufficient);
        Assert.Empty(missingPolicy.Rows);
    }

    private static decimal? Metric(BiReport report) => Assert.Single(report.Metrics, metric => metric.Key == "revenue").Value;

    private static async Task<T> ReadAsync<T>(Task<HttpResponseMessage> pending)
    {
        using var response = await pending;
        Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync());
        return (await response.Content.ReadFromJsonAsync<T>())!;
    }

    private static async Task StatusAsync(HttpStatusCode expected, Task<HttpResponseMessage> pending)
    {
        using var response = await pending;
        Assert.Equal(expected, response.StatusCode);
    }
}

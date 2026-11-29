using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using MiniErp.Application;
using MiniErp.Application.Auth;
using MiniErp.Application.Inventory;
using MiniErp.Application.Orders;
using MiniErp.Application.Reporting;
using MiniErp.Domain.Catalog;
using MiniErp.Domain.Inventory;
using MiniErp.Domain.Orders;
using MiniErp.Infrastructure.Persistence;

namespace MiniErp.IntegrationTests;

[Collection("SqlServer")]
public sealed class LotTests(ErpFixture fixture)
{
    private const string Inventory = "/api/v1/inventory";
    private const string Documents = Inventory + "/documents";
    private const string Orders = "/api/v1/orders";
    private static DateOnly Today => BusinessCalendar.DateAt(DateTime.UtcNow);

    [SqlServerFact]
    public async Task Cutover_is_one_way_and_rejects_nonzero_stock_open_drafts_and_legacy_source_changes()
    {
        using var admin = await fixture.AuthenticatedClientAsync();
        var s = await SeedAsync();
        var tracking = Inventory + $"/lot-tracking/{s.Product}";
        Assert.False((await admin.GetFromJsonAsync<LotTrackingStatus>(tracking))!.IsEnabled);
        var draft = await CreateAsync(admin, s, StockKind.Receipt, 1, 5);
        await ProblemAsync(admin.PutAsync(tracking, null), HttpStatusCode.Conflict, "lot_tracking_in_use");
        await PostAsync(admin, draft);
        await ProblemAsync(admin.PutAsync(tracking, null), HttpStatusCode.Conflict, "lot_tracking_in_use");
        var order = await ApproveAsync(admin, await OrderAsync(admin, s, OrderKind.Sales, 1));
        order = await FulfillAsync(admin, order, s, 1);
        Assert.Equal(0m, (await BalanceAsync(admin, s.Warehouse, s.Product)).OnHand);
        var open = await OrderAsync(admin, s, OrderKind.Purchase, 1);
        await ProblemAsync(admin.PutAsync(tracking, null), HttpStatusCode.Conflict, "lot_tracking_in_use");
        await TransitionAsync(admin, open, "cancel");
        var enabled = await ReadAsync<LotTrackingStatus>(admin.PutAsync(tracking, null));
        Assert.True(enabled.IsEnabled);
        Assert.Equal(DateTimeKind.Utc, enabled.EnabledAtUtc!.Value.Kind);
        Assert.Equal(enabled, await ReadAsync<LotTrackingStatus>(admin.PutAsync(tracking, null)));
        var fulfillment = Assert.Single(order.Fulfillments);
        await using (var scope = fixture.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ErpDbContext>();
            var future = enabled.EnabledAtUtc.Value.AddDays(1);
            await db.Database.ExecuteSqlInterpolatedAsync($"UPDATE inventory.Documents SET PostedAtUtc={future} WHERE Id={fulfillment.StockDocumentId}");
        }
        await ProblemAsync(admin.PostAsync($"{Orders}/{order.Order.Id}/fulfillments/{fulfillment.Id}/reverse", null),
            HttpStatusCode.Conflict, "lot_legacy_reversal");
        await ProblemAsync(admin.PostAsJsonAsync($"{Orders}/{order.Order.Id}/fulfill", Request(s, 1, true, [new("NO-TRACE", 1)])),
            HttpStatusCode.Conflict, "lot_return_unavailable");

        var email = $"lots-{Guid.NewGuid():N}@minierp.example";
        var password = Guid.NewGuid().ToString("N") + "Aa7!";
        await ReadAsync<UserAccount>(admin.PostAsJsonAsync("/api/v1/users", new CreateUserRequest(email, "Lot viewer", password, "Viewer")));
        using var viewer = await fixture.AuthenticatedClientAsync(email, password);
        Assert.True((await viewer.GetFromJsonAsync<LotTrackingStatus>(tracking))!.IsEnabled);
        using var denied = await viewer.PutAsync(tracking, null);
        Assert.Equal(HttpStatusCode.Forbidden, denied.StatusCode);
    }

    [SqlServerFact]
    public async Task FEFO_transfer_respects_reservations_and_keeps_aggregate_average_cost()
    {
        using var admin = await fixture.AuthenticatedClientAsync();
        var s = await SeedAsync();
        await EnableAsync(admin, s);
        var day = Today;
        await PostAsync(admin, await CreateAsync(admin, s, StockKind.Receipt, 5, 10, [new("EXPIRED", 5, ExpiryDate: day.AddDays(-1))]));
        await PostAsync(admin, await CreateAsync(admin, s, StockKind.Receipt, 5, 20, [new("TODAY", 5, ExpiryDate: day)]));
        await PostAsync(admin, await CreateAsync(admin, s, StockKind.Receipt, 10, 40, [new("FUTURE", 10, ExpiryDate: day.AddDays(5))]));
        await PostAsync(admin, await CreateAsync(admin, s, StockKind.Receipt, 5, 80, [new("UNDATED", 5)]));
        var original = await BalanceAsync(admin, s.Warehouse, s.Product);
        Assert.Equal(38m, original.AverageCost);
        var demand = await ApproveAsync(admin, await OrderAsync(admin, s, OrderKind.Sales, 6));
        Assert.Equal(6m, Assert.Single(demand.Lines).ReservedQuantity);
        var blocked = await CreateAsync(admin, s, StockKind.Issue, 15);
        await ProblemAsync(admin.PostAsJsonAsync($"{Documents}/{blocked.Document.Id}/post", new StockPostInput(blocked.Document.Version)),
            HttpStatusCode.Conflict, "insufficient_unexpired_lot_stock");

        var transfer = await PostAsync(admin, await CreateAsync(admin, s, StockKind.Transfer, 6, destination: s.Destination));
        var moved = Assert.Single(transfer.Lines).Lots!;
        var today = Assert.Single(moved, x => x.LotCode == "TODAY" && x.QuantityDelta < 0);
        var future = Assert.Single(moved, x => x.LotCode == "FUTURE" && x.QuantityDelta < 0);
        Assert.Equal(-5m, today.QuantityDelta);
        Assert.Equal(day, today.ExpiryDate);
        Assert.Equal(-1m, future.QuantityDelta);
        Assert.Equal(today.LotId, Assert.Single(moved, x => x.LotCode == "TODAY" && x.WarehouseId == s.Destination).LotId);
        Assert.Equal(38m, (await BalanceAsync(admin, s.Destination, s.Product)).AverageCost);
        Assert.Equal(38m, (await BalanceAsync(admin, s.Warehouse, s.Product)).AverageCost);
        Assert.Equal("expired", Assert.Single((await LotsAsync(admin, s, extra: "&expiryState=expired")).Items).ExpiryState);
        var trace = await admin.GetFromJsonAsync<Page<LotMovementRow>>($"{Inventory}/lots/{today.LotId}/movements?warehouseId={s.Destination}");
        Assert.Equal(5m, Assert.Single(trace!.Items).QuantityDelta);
        Assert.Equal(transfer.Document.Number, trace.Items[0].DocumentNumber);
        var reversal = await ReadAsync<StockDocumentResponse>(admin.PostAsync($"{Documents}/{transfer.Document.Id}/reverse", null));
        Assert.Equal(4, Assert.Single(reversal.Lines).Lots!.Length);
        Assert.Equal(25m, (await BalanceAsync(admin, s.Warehouse, s.Product)).OnHand);
        Assert.Equal(0m, (await BalanceAsync(admin, s.Destination, s.Product)).OnHand);
    }

    [SqlServerFact]
    public async Task Counts_require_all_positive_lots_and_zero_net_changes_invalidate_other_counts_and_reverse_exactly()
    {
        using var admin = await fixture.AuthenticatedClientAsync();
        var s = await SeedAsync();
        await EnableAsync(admin, s);
        await PostAsync(admin, await CreateAsync(admin, s, StockKind.Receipt, 7, 9, [new("A", 3), new("B", 3), new("ZERO", 1)]));
        await PostAsync(admin, await CreateAsync(admin, s, StockKind.Adjustment, -1, lots: [new("ZERO", 1)]));
        var incomplete = await CreateAsync(admin, s, StockKind.Count, 6, lots: [new("A", 6)]);
        await ProblemAsync(admin.PostAsJsonAsync($"{Documents}/{incomplete.Document.Id}/post", new StockPostInput(incomplete.Document.Version)),
            HttpStatusCode.Conflict, "lot_count_incomplete");
        var stale = await CreateAsync(admin, s, StockKind.Count, 6, lots: [new("A", 3), new("B", 3)]);
        var correction = await PostAsync(admin, await CreateAsync(admin, s, StockKind.Count, 6, lots: [new("A", 2), new("B", 4), new("ZERO", 0)]));
        var measurements = Assert.Single(correction.Lines).Lots!;
        Assert.Equal(-1m, Assert.Single(measurements, x => x.LotCode == "A").QuantityDelta);
        Assert.Equal(0m, Assert.Single(measurements, x => x.LotCode == "ZERO").QuantityDelta);
        await ProblemAsync(admin.PostAsJsonAsync($"{Documents}/{stale.Document.Id}/post", new StockPostInput(stale.Document.Version)),
            HttpStatusCode.Conflict, "stale_stock_count");
        Assert.Equal(6m, (await BalanceAsync(admin, s.Warehouse, s.Product)).OnHand);
        var reverse = await ReadAsync<StockDocumentResponse>(admin.PostAsync($"{Documents}/{correction.Document.Id}/reverse", null));
        Assert.Equal(1m, Assert.Single(Assert.Single(reverse.Lines).Lots!, x => x.LotCode == "A").QuantityDelta);
        var lots = (await LotsAsync(admin, s, extra: "&positiveOnly=false")).Items.ToDictionary(x => x.LotCode);
        Assert.Equal(3m, lots["A"].OnHand);
        Assert.Equal(3m, lots["B"].OnHand);
        Assert.Equal(0m, lots["ZERO"].OnHand);
        Assert.Equal(9m, (await BalanceAsync(admin, s.Warehouse, s.Product)).AverageCost);
        var secondStale = await CreateAsync(admin, s, StockKind.Count, 6, lots: [new("A", 3), new("B", 3)]);
        var discoversZero = await PostAsync(admin, await CreateAsync(admin, s, StockKind.Count, 6,
            lots: [new("A", 3), new("B", 3), new("DISCOVERED-ZERO", 0)]));
        Assert.Equal(0m, Assert.Single(Assert.Single(discoversZero.Lines).Lots!, x => x.LotCode == "DISCOVERED-ZERO").QuantityDelta);
        await ProblemAsync(admin.PostAsJsonAsync($"{Documents}/{secondStale.Document.Id}/post", new StockPostInput(secondStale.Document.Version)),
            HttpStatusCode.Conflict, "stale_stock_count");
        var noop = await PostAsync(admin, await CreateAsync(admin, s, StockKind.Count, 6, lots: [new("A", 3), new("B", 3)]));
        var noopReversal = await ReadAsync<StockDocumentResponse>(admin.PostAsync($"{Documents}/{noop.Document.Id}/reverse", null));
        Assert.Equal(noop.Document.Id, noopReversal.Document.ReversesId);
        Assert.True(Assert.Single(noopReversal.Lines).Lots is null or { Length: 0 });
    }

    [SqlServerFact]
    public async Task Order_returns_are_bounded_by_the_net_source_lot_history_and_replay_is_once_only()
    {
        using var admin = await fixture.AuthenticatedClientAsync();
        var s = await SeedAsync();
        await EnableAsync(admin, s);
        var today = Today;
        var purchase = await ApproveAsync(admin, await OrderAsync(admin, s, OrderKind.Purchase, 4));
        purchase = await FulfillAsync(admin, purchase, s, 4, lots: [new("A", 2, ExpiryDate: today), new("B", 2, ExpiryDate: today.AddDays(2))]);
        await PostAsync(admin, await CreateAsync(admin, s, StockKind.Receipt, 3, 10, [new("OUTSIDE", 3, ExpiryDate: today.AddDays(4))]));
        var badExpiry = await CreateAsync(admin, s, StockKind.Receipt, 1, 10, [new("A", 1, ExpiryDate: today.AddDays(1))]);
        await ProblemAsync(admin.PostAsJsonAsync($"{Documents}/{badExpiry.Document.Id}/post", new StockPostInput(badExpiry.Document.Version)),
            HttpStatusCode.Conflict, "lot_dates_immutable");
        var purchasePath = $"{Orders}/{purchase.Order.Id}/fulfill";
        await ProblemAsync(admin.PostAsJsonAsync(purchasePath, Request(s, 1, true, [new("OUTSIDE", 1)])), HttpStatusCode.Conflict, "lot_return_unavailable");
        purchase = await FulfillAsync(admin, purchase, s, 1, true, [new("A", 1)]);
        await ProblemAsync(admin.PostAsJsonAsync(purchasePath, Request(s, 2, true, [new("A", 2)])), HttpStatusCode.Conflict, "lot_return_unavailable");
        var returned = Assert.Single(purchase.Fulfillments, x => x.IsReturn);
        purchase = await ReadAsync<OrderDetail>(admin.PostAsync($"{Orders}/{purchase.Order.Id}/fulfillments/{returned.Id}/reverse", null));
        Assert.Equal(0m, Assert.Single(purchase.Lines).ReturnedQuantity);

        var sale = await ApproveAsync(admin, await OrderAsync(admin, s, OrderKind.Sales, 3));
        sale = await FulfillAsync(admin, sale, s, 3);
        var salePath = $"{Orders}/{sale.Order.Id}/fulfill";
        await ProblemAsync(admin.PostAsJsonAsync(salePath, Request(s, 1, true, [new("OUTSIDE", 1)])), HttpStatusCode.Conflict, "lot_return_unavailable");
        var input = Request(s, 1, true, [new(" a ", 1)]);
        sale = await ReadAsync<OrderDetail>(admin.PostAsJsonAsync(salePath, input));
        var replay = await ReadAsync<OrderDetail>(admin.PostAsJsonAsync(salePath, input with { Lines = [new(s.Product, 1, Lots: [new("A", 1)])] }));
        Assert.Equal(sale.Fulfillments, replay.Fulfillments);
        await ProblemAsync(admin.PostAsJsonAsync(salePath, Request(s, 2, true, [new("A", 2)])), HttpStatusCode.Conflict, "lot_return_unavailable");
        Assert.Equal(1m, Assert.Single(replay.Lines).ReturnedQuantity);
        Assert.Equal(5m, (await BalanceAsync(admin, s.Warehouse, s.Product)).OnHand);
    }

    [SqlServerFact]
    public async Task Concurrent_fefo_picks_cannot_oversell_a_lot_or_write_a_partial_second_pick()
    {
        using var admin = await fixture.AuthenticatedClientAsync();
        var s = await SeedAsync();
        await EnableAsync(admin, s);
        await PostAsync(admin, await CreateAsync(admin, s, StockKind.Receipt, 5, 10, [new("ONLY", 5)]));
        var first = await CreateAsync(admin, s, StockKind.Issue, 4);
        var second = await CreateAsync(admin, s, StockKind.Issue, 4);
        var posts = await Task.WhenAll(
            admin.PostAsJsonAsync($"{Documents}/{first.Document.Id}/post", new StockPostInput(first.Document.Version)),
            admin.PostAsJsonAsync($"{Documents}/{second.Document.Id}/post", new StockPostInput(second.Document.Version)));
        try
        {
            Assert.Single(posts, x => x.IsSuccessStatusCode);
            Assert.Single(posts, x => x.StatusCode == HttpStatusCode.Conflict);
        }
        finally { foreach (var response in posts) response.Dispose(); }
        var lot = Assert.Single((await LotsAsync(admin, s, "")).Items);
        Assert.Equal(1m, lot.OnHand);
        Assert.Equal(1m, (await BalanceAsync(admin, s.Warehouse, s.Product)).OnHand);
        var trace = (await admin.GetFromJsonAsync<Page<LotMovementRow>>($"{Inventory}/lots/{lot.LotId}/movements"))!;
        Assert.Equal(2, trace.Total);
        Assert.Equal(-4m, Assert.Single(trace.Items, x => x.QuantityDelta < 0).QuantityDelta);
    }

    [SqlServerFact]
    public async Task Positive_lot_capacity_allows_existing_receipts_and_rejects_new_receipts_transfers_and_reversals()
    {
        using var admin = await fixture.AuthenticatedClientAsync();
        var s = await SeedAsync();
        await EnableAsync(admin, s);
        await SeedPositionsAsync(s, s.Warehouse, 1_000);
        await PostAsync(admin, await CreateAsync(admin, s, StockKind.Receipt, 1, 10, [new("SEED-0000", 1)]));
        var extra = await CreateAsync(admin, s, StockKind.Receipt, 1, 10, [new("OVERFLOW", 1)]);
        await ProblemAsync(admin.PostAsJsonAsync($"{Documents}/{extra.Document.Id}/post", new StockPostInput(extra.Document.Version)),
            HttpStatusCode.Conflict, "lot_capacity_exceeded");
        var other = s with { Warehouse = s.Destination, Destination = s.Warehouse };
        await PostAsync(admin, await CreateAsync(admin, other, StockKind.Receipt, 1, 10, [new("TRANSFER", 1)]));
        var transfer = await CreateAsync(admin, other, StockKind.Transfer, 1, destination: s.Warehouse);
        await ProblemAsync(admin.PostAsJsonAsync($"{Documents}/{transfer.Document.Id}/post", new StockPostInput(transfer.Document.Version)),
            HttpStatusCode.Conflict, "lot_capacity_exceeded");
        Assert.Equal(1m, (await BalanceAsync(admin, other.Warehouse, s.Product)).OnHand);

        var reverseSeed = await SeedAsync();
        await EnableAsync(admin, reverseSeed);
        await PostAsync(admin, await CreateAsync(admin, reverseSeed, StockKind.Receipt, 1, 10, [new("ORIGINAL", 1)]));
        var issue = await PostAsync(admin, await CreateAsync(admin, reverseSeed, StockKind.Issue, 1));
        // Seed a coherent capacity boundary without a newer movement that would block reversal independently.
        await SeedPositionsAsync(reverseSeed, reverseSeed.Warehouse, 1_000);
        await ProblemAsync(admin.PostAsync($"{Documents}/{issue.Document.Id}/reverse", null), HttpStatusCode.Conflict, "lot_capacity_exceeded");
        Assert.Equal(1000m, (await BalanceAsync(admin, reverseSeed.Warehouse, reverseSeed.Product)).OnHand);
        Assert.Equal(1001m, (await BalanceAsync(admin, s.Warehouse, s.Product)).OnHand);
    }

    private async Task SeedPositionsAsync(Seed s, Guid warehouse, int count)
    {
        await using var scope = fixture.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ErpDbContext>();
        var aggregate = await db.StockBalances.SingleOrDefaultAsync(x => x.WarehouseId == warehouse && x.ProductId == s.Product);
        if (aggregate is null)
        {
            aggregate = new StockBalance { WarehouseId = warehouse, ProductId = s.Product };
            db.Add(aggregate);
        }
        aggregate.Receive(count, 10);
        foreach (var index in Enumerable.Range(0, count))
        {
            var lot = new InventoryLot { ProductId = s.Product, Code = $"SEED-{index:0000}" };
            var position = new LotBalance { WarehouseId = warehouse, ProductId = s.Product, LotId = lot.Id, Lot = lot };
            position.Apply(1);
            db.Add(position);
        }
        await db.SaveChangesAsync();
    }

    private sealed record Seed(Guid Product, Guid Warehouse, Guid Destination, Guid Supplier, Guid Customer);

    private async Task<Seed> SeedAsync()
    {
        var code = Guid.NewGuid().ToString("N")[..12];
        CatalogLookup Lookup(LookupKind kind, string suffix) => new() { Kind = kind, Code = code + suffix, Name = code + suffix };
        var category = Lookup(LookupKind.Category, "C");
        var unit = Lookup(LookupKind.Unit, "U");
        var warehouse = Lookup(LookupKind.Warehouse, "W");
        var destination = Lookup(LookupKind.Warehouse, "D");
        var supplier = new BusinessPartner { Kind = PartnerKind.Supplier, Code = code, Name = code };
        var customer = new BusinessPartner { Kind = PartnerKind.Customer, Code = code, Name = code, CreditLimit = 1000 };
        var product = new Product { Sku = code, Name = code, CategoryId = category.Id, UnitId = unit.Id, PurchasePrice = 10,
            SalePrice = 10, CreatedAtUtc = DateTime.UtcNow, UpdatedAtUtc = DateTime.UtcNow };
        await using var scope = fixture.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ErpDbContext>();
        db.AddRange(category, unit, warehouse, destination, supplier, customer, product);
        await db.SaveChangesAsync();
        return new(product.Id, warehouse.Id, destination.Id, supplier.Id, customer.Id);
    }

    private static Task<LotTrackingStatus> EnableAsync(HttpClient client, Seed s) =>
        ReadAsync<LotTrackingStatus>(client.PutAsync($"{Inventory}/lot-tracking/{s.Product}", null));

    private static Task<StockDocumentResponse> CreateAsync(HttpClient client, Seed s, StockKind kind, decimal quantity,
        decimal? cost = null, StockLotInput[]? lots = null, Guid? destination = null) =>
        ReadAsync<StockDocumentResponse>(client.PostAsJsonAsync(Documents, new StockDocumentInput(Guid.NewGuid(), kind, s.Warehouse,
            destination, kind is StockKind.Count or StockKind.Adjustment ? "Test reason" : null, [new(s.Product, quantity, cost, Lots: lots)])));

    private static Task<StockDocumentResponse> PostAsync(HttpClient client, StockDocumentResponse doc) =>
        ReadAsync<StockDocumentResponse>(client.PostAsJsonAsync($"{Documents}/{doc.Document.Id}/post", new StockPostInput(doc.Document.Version)));

    private static Task<OrderDetail> OrderAsync(HttpClient client, Seed s, OrderKind kind, decimal quantity) =>
        ReadAsync<OrderDetail>(client.PostAsJsonAsync(Orders, new OrderInput(Guid.NewGuid(), kind, kind == OrderKind.Sales ? s.Customer : s.Supplier,
            s.Warehouse, null, [new(s.Product, quantity, 10)])));

    private static Task<OrderDetail> TransitionAsync(HttpClient client, OrderDetail order, string action) =>
        ReadAsync<OrderDetail>(client.PostAsJsonAsync($"{Orders}/{order.Order.Id}/{action}", new OrderVersion(order.Order.Version, "Test lot")));

    private static async Task<OrderDetail> ApproveAsync(HttpClient client, OrderDetail order) =>
        await TransitionAsync(client, await TransitionAsync(client, order, "submit"), "approve");

    private static FulfillmentInput Request(Seed s, decimal quantity, bool isReturn = false, StockLotInput[]? lots = null) =>
        new(Guid.NewGuid(), isReturn, [new(s.Product, quantity, Lots: lots)]);

    private static Task<OrderDetail> FulfillAsync(HttpClient client, OrderDetail order, Seed s, decimal quantity, bool isReturn = false, StockLotInput[]? lots = null) =>
        ReadAsync<OrderDetail>(client.PostAsJsonAsync($"{Orders}/{order.Order.Id}/fulfill", Request(s, quantity, isReturn, lots)));

    private static async Task<StockBalanceRow> BalanceAsync(HttpClient client, Guid warehouse, Guid product) =>
        Assert.Single((await client.GetFromJsonAsync<Page<StockBalanceRow>>($"{Inventory}/balances?warehouseId={warehouse}&productId={product}"))!.Items);

    private static async Task<LotPage> LotsAsync(HttpClient client, Seed s, string extra) =>
        (await client.GetFromJsonAsync<LotPage>($"{Inventory}/lots?warehouseId={s.Warehouse}&productId={s.Product}{extra}"))!;

    private static async Task<T> ReadAsync<T>(Task<HttpResponseMessage> pending)
    {
        using var response = await pending;
        Assert.True(response.IsSuccessStatusCode, $"HTTP {(int)response.StatusCode}: {await response.Content.ReadAsStringAsync()}");
        return (await response.Content.ReadFromJsonAsync<T>())!;
    }

    private static async Task ProblemAsync(Task<HttpResponseMessage> pending, HttpStatusCode status, string code)
    {
        using var response = await pending;
        Assert.Equal(status, response.StatusCode);
        Assert.Equal(code, (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("code").GetString());
    }
}

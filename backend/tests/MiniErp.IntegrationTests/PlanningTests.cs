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
public sealed class PlanningTests(ErpFixture fixture)
{
    private const string Planning = "/api/v1/inventory/planning";
    private static DateOnly Today => BusinessCalendar.DateAt(DateTime.UtcNow);

    [SqlServerFact]
    public async Task Forecast_counts_reserved_once_and_exposes_partial_undated_and_later_sources()
    {
        using var client = await fixture.AuthenticatedClientAsync();
        var data = await SeedAsync();
        var today = Today;
        var purchase = await ApproveAsync(client, await OrderAsync(client, data, OrderKind.Purchase, 10.0001m, today.AddDays(-1)));
        await FulfillAsync(client, purchase, 3.0001m);
        var sale = await ApproveAsync(client, await OrderAsync(client, data, OrderKind.Sales, 0.5002m, today));
        sale = await FulfillAsync(client, sale, 0.1000m);
        await FulfillAsync(client, sale, 0.0500m, true);
        var laterSale = await ApproveAsync(client, await OrderAsync(client, data, OrderKind.Sales, 0.3003m, today.AddDays(30)));
        var undated = await ApproveAsync(client, await OrderAsync(client, data, OrderKind.Purchase, 1.2501m, null));
        await ApproveAsync(client, await OrderAsync(client, data, OrderKind.Purchase, 20, today.AddDays(30)));
        await TransitionAsync(client, await OrderAsync(client, data, OrderKind.Purchase, 11, today), "submit");
        await OrderAsync(client, data, OrderKind.Purchase, 12, today);
        await TransitionAsync(client, await ApproveAsync(client, await OrderAsync(client, data, OrderKind.Purchase, 13, today)), "cancel");

        var detail = await DetailAsync(client, data, until: today);
        var row = detail.Row;
        Assert.Equal(2.9501m, row.OnHand);
        Assert.Equal(0.7005m, row.Reserved);
        Assert.Equal(2.2496m, row.Available);
        Assert.Equal(0.4002m, row.OutstandingDemand);
        Assert.Equal(0m, row.UnreservedDemand);
        Assert.Equal(8.2501m, row.Incoming);
        Assert.Equal(0m, row.Proposed);
        Assert.Equal(10.4997m, row.Projected);
        Assert.Null(row.Policy);
        Assert.Equal("low", row.Severity);
        Assert.Equal("missing_policy", row.RecommendationIssue);
        Assert.Equal(0m, row.RecommendationQuantity);
        Assert.Equal(4, detail.SourceTotal);
        Assert.Equal(7m, Assert.Single(detail.Sources, x => x.OrderId == purchase.Order.Id).Quantity);
        Assert.Equal(0.4002m, Assert.Single(detail.Sources, x => x.OrderId == sale.Order.Id).Quantity);
        var reserved = Assert.Single(detail.Sources, x => x.OrderId == laterSale.Order.Id);
        Assert.Equal("reservation", reserved.Kind);
        Assert.Equal(0.3003m, reserved.ReservedQuantity);
        Assert.Null(Assert.Single(detail.Sources, x => x.OrderId == undated.Order.Id).ExpectedDate);

        var sourcePage = await client.GetFromJsonAsync<PlanningDetail>($"{Path(data)}?untilDate={today:yyyy-MM-dd}&sourcePage=2&sourcePageSize=1");
        Assert.Equal(4, sourcePage!.SourceTotal);
        Assert.Equal(2, sourcePage.SourcePageNumber);
        Assert.Single(sourcePage.Sources);
        var list = $"{Planning}?warehouseId={data.Warehouse}&productId={data.Products[0]}&categoryId={data.Category}" +
            $"&search={row.Sku}&untilDate={today:yyyy-MM-dd}&onlyShortage=true&severity=low&pageSize=1";
        var page = await client.GetFromJsonAsync<PlanningPage>(list);
        Assert.Equal(DateTimeKind.Utc, page!.AsOfUtc.Kind);
        Assert.Equal(today, page.BusinessDate);
        Assert.Equal(row, Assert.Single(page.Items));
        var empty = await client.GetFromJsonAsync<PlanningPage>(list + "&page=2");
        Assert.Empty(empty!.Items);
        Assert.Equal(1, empty.Total);
    }

    [SqlServerFact]
    public async Task Negative_forecast_rounding_capacity_and_policy_versions_are_checked()
    {
        using var client = await fixture.AuthenticatedClientAsync();
        var data = await SeedAsync();
        var imported = new TradeOrder { Kind = OrderKind.Sales, PartnerId = data.Customer, WarehouseId = data.Warehouse,
            RequestId = Guid.NewGuid(), CreatedAtUtc = DateTime.UtcNow, UpdatedAtUtc = DateTime.UtcNow,
            Lines = [new() { ProductId = data.Products[0], Sku = "IMPORT", ProductName = "Imported order", Quantity = 1 }] };
        imported.Submit();
        imported.Approve();
        await using (var scope = fixture.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ErpDbContext>();
            db.Add(imported);
            await db.SaveChangesAsync();
        }
        var before = await DetailAsync(client, data);
        Assert.Equal(-1m, before.Row.Projected);
        Assert.Equal(1m, before.Row.UnreservedDemand);
        Assert.Equal("critical", before.Row.Severity);

        var input = new PlanningPolicyInput(1, 11, 1, 2, 9, 7, 4.1m, 4, data.Supplier, true, null);
        using var customer = await client.PutAsJsonAsync(Path(data) + "/policy", input with { PreferredSupplierId = data.Customer });
        await ProblemAsync(customer, HttpStatusCode.BadRequest, "invalid_supplier");
        using var invalid = await client.PutAsJsonAsync(Path(data) + "/policy", input with { MinimumOrderQuantity = 10 });
        await ProblemAsync(invalid, HttpStatusCode.BadRequest, "invalid_inventory_policy");
        var policy = await SaveAsync(client, data, input);
        var recommend = await DetailAsync(client, data);
        Assert.Equal(12m, recommend.Row.RecommendationQuantity);
        Assert.Equal(recommend.BusinessDate.AddDays(7), recommend.Row.ExpectedReceiptDate);
        var draft = new PlanningDraftInput(Guid.NewGuid(), recommend.UntilDate, [Select(recommend)]);
        var changed = await SaveAsync(client, data, input with { Maximum = 10, Version = policy.Version });
        Assert.NotEqual(policy.Version, changed.Version);
        var limited = await DetailAsync(client, data);
        Assert.Equal(0m, limited.Row.RecommendationQuantity);
        Assert.Equal("maximum_exceeded", limited.Row.RecommendationIssue);
        using var stalePolicy = await client.PutAsJsonAsync(Path(data) + "/policy", input with { Version = policy.Version });
        await ProblemAsync(stalePolicy, HttpStatusCode.Conflict, "stale_version");
        using var staleDraft = await client.PostAsJsonAsync(Planning + "/purchase-drafts", draft);
        await ProblemAsync(staleDraft, HttpStatusCode.Conflict, "stale_recommendation");
        var source = await client.GetFromJsonAsync<OrderDetail>($"/api/v1/orders/{imported.Id}");
        await TransitionAsync(client, source!, "cancel");
    }

    [SqlServerFact]
    public async Task Draft_batch_is_grouped_atomic_and_once_only_across_concurrent_requests()
    {
        using var client = await fixture.AuthenticatedClientAsync();
        var data = await SeedAsync(4);
        var today = Today;
        var policy = new PlanningPolicyInput(1, 12, 1, 2, 5, 7, 3, 2, data.Supplier, true, null);
        await SaveAsync(client, data, policy);
        await SaveAsync(client, data, policy with { ReorderPoint = 1, Target = 1 }, 1);
        await SaveAsync(client, data, policy with { PreferredSupplierId = data.OtherSupplier }, 2);
        await SaveAsync(client, data, policy with { LeadDays = 30 }, 3);
        var details = new[] { await DetailAsync(client, data, until: today), await DetailAsync(client, data, 1, today),
            await DetailAsync(client, data, 2, today), await DetailAsync(client, data, 3, today) };
        Assert.Equal(new[] { 6m, 4m, 6m, 6m }, details.Select(x => x.Row.RecommendationQuantity));
        var input = new PlanningDraftInput(Guid.NewGuid(), details[0].UntilDate, details.Select(Select).ToArray());
        using var stale = await client.PostAsJsonAsync(Planning + "/purchase-drafts", input with
        {
            Items = [input.Items[0], input.Items[1], input.Items[2] with { ExpectedRecommendationQuantity = 8 }, input.Items[3]]
        });
        await ProblemAsync(stale, HttpStatusCode.Conflict, "stale_recommendation");

        await SetPurchasePriceAsync(data.Products[2], 999_999_999_999m);
        using var failed = await client.PostAsJsonAsync(Planning + "/purchase-drafts", input);
        await ProblemAsync(failed, HttpStatusCode.BadRequest, "order_total_exceeded");
        await using (var scope = fixture.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ErpDbContext>();
            Assert.False(await db.Orders.AnyAsync(x => x.WarehouseId == data.Warehouse));
            Assert.False(await db.Set<PlanningBatch>().AnyAsync(x => x.RequestId == input.RequestId));
        }
        await SetPurchasePriceAsync(data.Products[2], 100);

        var competing = input with { RequestId = Guid.NewGuid() };
        var responses = await Task.WhenAll(client.PostAsJsonAsync(Planning + "/purchase-drafts", input),
            client.PostAsJsonAsync(Planning + "/purchase-drafts", competing));
        PlanningDraftResult result;
        try
        {
            result = await ReadAsync<PlanningDraftResult>(Assert.Single(responses, x => x.IsSuccessStatusCode));
            await ProblemAsync(Assert.Single(responses, x => x.StatusCode == HttpStatusCode.Conflict), HttpStatusCode.Conflict, "stale_recommendation");
        }
        finally { foreach (var response in responses) response.Dispose(); }

        Assert.Equal(3, result.Orders.Length);
        var first = await client.GetFromJsonAsync<OrderDetail>($"/api/v1/orders/{result.Orders[0].Id}");
        Assert.Equal(OrderStatus.Draft, first!.Order.Status);
        Assert.Equal(data.Supplier, first.Order.PartnerId);
        Assert.Equal(today.AddDays(7), first.Order.ExpectedDate);
        Assert.Equal(2, first.Lines.Length);
        Assert.Equal(100m, first.Lines[0].UnitPrice);
        var later = await client.GetFromJsonAsync<OrderDetail>($"/api/v1/orders/{result.Orders[2].Id}");
        Assert.Equal(data.Supplier, later!.Order.PartnerId);
        Assert.Equal(today.AddDays(30), later.Order.ExpectedDate);
        Assert.Equal(data.Products[3], Assert.Single(later.Lines).ProductId);
        var open = await DetailAsync(client, data, until: today);
        Assert.Equal(0m, open.Row.Incoming);
        Assert.Equal(6m, open.Row.Proposed);
        Assert.Equal("proposed_coverage", open.Row.RecommendationIssue);
        Assert.Equal("proposed", Assert.Single(open.Sources).Kind);
        first = await ApproveAsync(client, first);
        await ApproveAsync(client, later);
        var approvedLater = await DetailAsync(client, data, until: today);
        Assert.Equal(0m, approvedLater.Row.Incoming);
        Assert.Equal(6m, approvedLater.Row.Proposed);
        Assert.Equal(0m, approvedLater.Row.RecommendationQuantity);
        Assert.Equal(OrderStatus.Approved, Assert.Single(approvedLater.Sources).Status);
        using var covered = await client.PostAsJsonAsync(Planning + "/purchase-drafts", input with { RequestId = Guid.NewGuid(), Items = [input.Items[0]] });
        await ProblemAsync(covered, HttpStatusCode.Conflict, "stale_recommendation");
        first = await FulfillAsync(client, first, 2, productId: data.Products[0]);
        var partial = await DetailAsync(client, data, until: today);
        Assert.Equal(4m, partial.Row.Proposed);
        Assert.Equal(0m, partial.Row.RecommendationQuantity);
        Assert.Equal(OrderStatus.Partial, Assert.Single(partial.Sources).Status);
        var intermediate = await DetailAsync(client, data, until: today.AddDays(7));
        Assert.Equal(4m, intermediate.Row.Incoming);
        Assert.Equal(0m, intermediate.Row.Proposed);
        var beyond = await DetailAsync(client, data, 3, today.AddDays(7));
        Assert.Equal(0m, beyond.Row.Incoming);
        Assert.Equal(6m, beyond.Row.Proposed);
        first = await TransitionAsync(client, first, "cancel");
        Assert.Equal(OrderStatus.Cancelled, first.Order.Status);
        Assert.Equal(4m, (await DetailAsync(client, data, until: today)).Row.RecommendationQuantity);

        var replayInput = input with { RequestId = result.RequestId, Items = input.Items.Reverse().ToArray() };
        var replays = await Task.WhenAll(client.PostAsJsonAsync(Planning + "/purchase-drafts", replayInput),
            client.PostAsJsonAsync(Planning + "/purchase-drafts", replayInput));
        try
        {
            foreach (var response in replays) Assert.Equal(result.Orders, (await ReadAsync<PlanningDraftResult>(response)).Orders);
        }
        finally { foreach (var response in replays) response.Dispose(); }
        using var changed = await client.PostAsJsonAsync(Planning + "/purchase-drafts", replayInput with { UntilDate = input.UntilDate.AddDays(1) });
        await ProblemAsync(changed, HttpStatusCode.Conflict, "request_id_conflict");
    }

    [SqlServerFact]
    public async Task Viewer_can_read_without_purchase_prices_and_cannot_save_or_generate()
    {
        using var administrator = await fixture.AuthenticatedClientAsync();
        var data = await SeedAsync();
        var email = $"planning-{Guid.NewGuid():N}@minierp.example";
        var password = Guid.NewGuid().ToString("N") + "Aa7!";
        using var created = await administrator.PostAsJsonAsync("/api/v1/users", new CreateUserRequest(email, "Planning Viewer", password, "Viewer"));
        await ReadAsync<UserAccount>(created);
        using var viewer = await fixture.AuthenticatedClientAsync(email, password);
        using var anonymous = fixture.NewClient();
        using var unauthenticated = await anonymous.GetAsync(Planning);
        Assert.Equal(HttpStatusCode.Unauthorized, unauthenticated.StatusCode);
        var options = await viewer.GetFromJsonAsync<PlanningOptions>(Planning + "/options");
        Assert.Contains(options!.Suppliers, x => x.Id == data.Supplier);
        Assert.DoesNotContain(options.Suppliers, x => x.Id == data.Customer);
        var input = new PlanningPolicyInput(1, 12, 1, 2, 5, 7, 3, 2, data.Supplier, true, null);
        await SaveAsync(administrator, data, input);
        using var detail = await viewer.GetAsync(Path(data));
        var row = await ReadAsync<PlanningDetail>(detail);
        var raw = await detail.Content.ReadAsStringAsync();
        Assert.DoesNotContain("price", raw, StringComparison.OrdinalIgnoreCase);
        using var policyDenied = await viewer.PutAsJsonAsync(Path(data) + "/policy", input);
        Assert.Equal(HttpStatusCode.Forbidden, policyDenied.StatusCode);
        using var draftsDenied = await viewer.PostAsJsonAsync(Planning + "/purchase-drafts", new PlanningDraftInput(Guid.NewGuid(), row.UntilDate, [Select(row)]));
        Assert.Equal(HttpStatusCode.Forbidden, draftsDenied.StatusCode);
    }

    [SqlServerFact]
    public async Task Audit_only_access_shows_planning_events_without_policy_or_batch_values()
    {
        using var admin = await fixture.AuthenticatedClientAsync();
        var data = await SeedAsync();
        var input = new PlanningPolicyInput(1, 12, 1, 2, 5, 7, 3, 2, data.Supplier, true, null);
        var policy = await SaveAsync(admin, data, input);
        await SaveAsync(admin, data, input with { Target = 7, Version = policy.Version });
        var planning = await DetailAsync(admin, data);
        var batch = new PlanningDraftInput(Guid.NewGuid(), planning.UntilDate, [Select(planning)]);
        using var generated = await admin.PostAsJsonAsync(Planning + "/purchase-drafts", batch);
        await ReadAsync<PlanningDraftResult>(generated);

        var policyAudit = $"/api/v1/audit?entity=InventoryPolicy&search={Uri.EscapeDataString($"{data.Warehouse:D}/{data.Products[0]:D}")}";
        var batchAudit = $"/api/v1/audit?entity=PlanningBatch&search={batch.RequestId:D}";
        var policyEvents = (await admin.GetFromJsonAsync<Page<AuditRow>>(policyAudit))!;
        var changed = Assert.Single(policyEvents.Items, x => x.Action == "UpdateInventoryPolicy");
        Assert.NotNull(changed.Before);
        Assert.NotNull(changed.After);
        var batchEvents = (await admin.GetFromJsonAsync<Page<AuditRow>>(batchAudit))!;
        Assert.NotNull(Assert.Single(batchEvents.Items).After);

        const string viewerRole = "/api/v1/roles/Viewer";
        var original = Assert.Single((await admin.GetFromJsonAsync<RoleAccess[]>("/api/v1/roles"))!, x => x.Name == "Viewer");
        using var update = await admin.PutAsJsonAsync(viewerRole, new UpdateRoleRequest([Permissions.ViewAudit], original.Version));
        var restricted = await ReadAsync<RoleAccess>(update);
        try
        {
            var email = $"planning-audit-{Guid.NewGuid():N}@minierp.example";
            var password = Guid.NewGuid().ToString("N") + "Aa7!";
            using var account = await admin.PostAsJsonAsync("/api/v1/users", new CreateUserRequest(email, "Planning Auditor", password, "Viewer"));
            await ReadAsync<UserAccount>(account);
            using var auditor = await fixture.AuthenticatedClientAsync(email, password);
            var policies = (await auditor.GetFromJsonAsync<Page<AuditRow>>(policyAudit))!;
            var batches = (await auditor.GetFromJsonAsync<Page<AuditRow>>(batchAudit))!;
            Assert.Equal(policyEvents.Items.Select(x => x.Id), policies.Items.Select(x => x.Id));
            Assert.Equal(batchEvents.Items.Select(x => x.Id), batches.Items.Select(x => x.Id));
            Assert.All(policies.Items.Concat(batches.Items), row =>
            {
                Assert.Null(row.Before);
                Assert.Null(row.After);
                Assert.Equal("[]", row.ChangedFields);
            });
            using var list = await auditor.GetAsync(Planning);
            using var detail = await auditor.GetAsync(Path(data));
            Assert.Equal(HttpStatusCode.Forbidden, list.StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, detail.StatusCode);
        }
        finally
        {
            using var restore = await admin.PutAsJsonAsync(viewerRole, new UpdateRoleRequest(original.Permissions, restricted.Version));
            await ReadAsync<RoleAccess>(restore);
        }
    }

    private async Task<Seed> SeedAsync(int productCount = 1)
    {
        var code = Guid.NewGuid().ToString("N")[..14];
        var category = new CatalogLookup { Kind = LookupKind.Category, Code = code, Name = code };
        var unit = new CatalogLookup { Kind = LookupKind.Unit, Code = code, Name = "Unit " + code };
        var warehouse = new CatalogLookup { Kind = LookupKind.Warehouse, Code = code, Name = code };
        var supplier = new BusinessPartner { Kind = PartnerKind.Supplier, Code = code, Name = code };
        var otherSupplier = new BusinessPartner { Kind = PartnerKind.Supplier, Code = code + "B", Name = code + "B" };
        var customer = new BusinessPartner { Kind = PartnerKind.Customer, Code = code, Name = code, CreditLimit = 1000 };
        var products = Enumerable.Range(0, productCount).Select(i => new Product { Sku = code + i, Name = code + i,
            CategoryId = category.Id, UnitId = unit.Id, PurchasePrice = 100, SalePrice = 100, MinimumStock = 20,
            CreatedAtUtc = DateTime.UtcNow, UpdatedAtUtc = DateTime.UtcNow }).ToArray();
        await using var scope = fixture.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ErpDbContext>();
        db.AddRange(category, unit, warehouse, supplier, otherSupplier, customer);
        db.AddRange(products);
        await db.SaveChangesAsync();
        return new(warehouse.Id, category.Id, supplier.Id, otherSupplier.Id, customer.Id, products.Select(x => x.Id).Order().ToArray());
    }

    private async Task SetPurchasePriceAsync(Guid product, decimal price)
    {
        await using var scope = fixture.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ErpDbContext>();
        var current = await db.Products.SingleAsync(x => x.Id == product);
        current.PurchasePrice = price;
        await db.SaveChangesAsync();
    }

    private sealed record Seed(Guid Warehouse, Guid Category, Guid Supplier, Guid OtherSupplier, Guid Customer, Guid[] Products);

    private static string Path(Seed data, int index = 0) => $"{Planning}/{data.Warehouse}/{data.Products[index]}";
    private static PlanningDraftItem Select(PlanningDetail detail) => new(detail.Row.WarehouseId, detail.Row.ProductId,
        detail.Row.Policy!.Version, detail.Row.RecommendationQuantity);
    private static async Task<PlanningDetail> DetailAsync(HttpClient client, Seed data, int index = 0, DateOnly? until = null)
    {
        using var response = await client.GetAsync(Path(data, index) + (until is null ? "" : $"?untilDate={until:yyyy-MM-dd}"));
        return await ReadAsync<PlanningDetail>(response);
    }
    private static async Task<PlanningPolicy> SaveAsync(HttpClient client, Seed data, PlanningPolicyInput input, int index = 0)
    {
        using var response = await client.PutAsJsonAsync(Path(data, index) + "/policy", input);
        return await ReadAsync<PlanningPolicy>(response);
    }
    private static async Task<OrderDetail> OrderAsync(HttpClient client, Seed data, OrderKind kind, decimal quantity, DateOnly? expected)
    {
        var input = new OrderInput(Guid.NewGuid(), kind, kind == OrderKind.Purchase ? data.Supplier : data.Customer,
            data.Warehouse, null, [new(data.Products[0], quantity, 100)], expected);
        using var response = await client.PostAsJsonAsync("/api/v1/orders", input);
        return await ReadAsync<OrderDetail>(response);
    }
    private static async Task<OrderDetail> TransitionAsync(HttpClient client, OrderDetail order, string action)
    {
        using var response = await client.PostAsJsonAsync($"/api/v1/orders/{order.Order.Id}/{action}", new OrderVersion(order.Order.Version, "Planning test"));
        return await ReadAsync<OrderDetail>(response);
    }
    private static async Task<OrderDetail> ApproveAsync(HttpClient client, OrderDetail order) =>
        await TransitionAsync(client, await TransitionAsync(client, order, "submit"), "approve");
    private static async Task<OrderDetail> FulfillAsync(HttpClient client, OrderDetail order, decimal quantity, bool isReturn = false, Guid? productId = null)
    {
        using var response = await client.PostAsJsonAsync($"/api/v1/orders/{order.Order.Id}/fulfill",
            new FulfillmentInput(Guid.NewGuid(), isReturn, [new(productId ?? order.Lines[0].ProductId, quantity)]));
        return await ReadAsync<OrderDetail>(response);
    }
    private static async Task<T> ReadAsync<T>(HttpResponseMessage response)
    {
        Assert.True(response.IsSuccessStatusCode, $"HTTP {(int)response.StatusCode}: {await response.Content.ReadAsStringAsync()}");
        return (await response.Content.ReadFromJsonAsync<T>())!;
    }
    private static async Task ProblemAsync(HttpResponseMessage response, HttpStatusCode status, string code)
    {
        Assert.Equal(status, response.StatusCode);
        Assert.Equal(code, (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("code").GetString());
    }
}

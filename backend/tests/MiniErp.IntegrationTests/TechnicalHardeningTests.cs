using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using MiniErp.Application;
using MiniErp.Application.Auth;
using MiniErp.Application.Catalog;
using MiniErp.Application.Orders;
using MiniErp.Application.Reporting;
using MiniErp.Domain.Catalog;
using MiniErp.Infrastructure.Persistence;

namespace MiniErp.IntegrationTests;

[Collection("SqlServer")]
public sealed class TechnicalHardeningTests(ErpFixture fixture)
{
    [Fact]
    public void Structured_audit_ignores_decimal_scale_when_the_value_did_not_change()
    {
        var entry = AuditEntry.Change(new RequestActor(null, "scale-check"), DateTime.UtcNow, "UpdateProduct", "Product", "test",
            new { SalePrice = 12.3400m }, new { SalePrice = 12.34m });
        Assert.Equal("[]", entry.ChangedFields);
    }

    [SqlServerFact]
    public async Task Product_lookup_pages_filters_prioritizes_exact_sku_and_restores_inactive_selection()
    {
        using var admin = await fixture.AuthenticatedClientAsync();
        var code = "V3-" + Guid.NewGuid().ToString("N")[..8];
        var category = await Lookup(admin, "categories", code);
        var unit = await Lookup(admin, "units", code);
        await using var scope = fixture.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ErpDbContext>();
        var products = Enumerable.Range(0, 33).Select(i => new Product
        {
            Sku = $"{code}-{i:D3}", Name = $"Tìm hàng {code} {i}", CategoryId = category.Id, UnitId = unit.Id,
            IsActive = i != 32, PurchasePrice = 123.45m, SalePrice = 200,
            CreatedAtUtc = DateTime.UtcNow, UpdatedAtUtc = DateTime.UtcNow
        }).ToArray();
        db.Products.AddRange(products);
        await db.SaveChangesAsync();
        var path = $"/api/v1/inventory/product-search?search={code}&categoryId={category.Id}&pageSize=10";
        var first = (await admin.GetFromJsonAsync<Page<ProductChoice>>(path))!;
        var second = (await admin.GetFromJsonAsync<Page<ProductChoice>>(path + "&page=2"))!;
        Assert.Equal(32, first.Total); Assert.Equal(10, first.Items.Count);
        Assert.Empty(first.Items.Select(x => x.Id).Intersect(second.Items.Select(x => x.Id)));
        var exact = (await admin.GetFromJsonAsync<Page<ProductChoice>>($"/api/v1/orders/product-search?kind=2&search={products[3].Sku.ToLowerInvariant()}"))!;
        Assert.Equal(products[3].Id, Assert.Single(exact.Items).Id); Assert.Equal(1, exact.Total);
        var inactive = (await admin.GetFromJsonAsync<Page<ProductChoice>>($"/api/v1/inventory/product-search?search={products[32].Sku}"))!;
        Assert.Empty(inactive.Items);
        var restored = (await admin.GetFromJsonAsync<Page<ProductChoice>>($"/api/v1/inventory/product-search?includedId={products[32].Id}"))!;
        Assert.False(Assert.Single(restored.Items).IsActive);
        using var oversized = await admin.GetAsync(path + "&pageSize=51");
        Assert.Equal(HttpStatusCode.BadRequest, oversized.StatusCode);
        var metadata = (await admin.GetFromJsonAsync<OrderOptions>("/api/v1/orders/options?kind=2&includeProducts=false"))!;
        Assert.Empty(metadata.Products);
        using var viewer = await Viewer(admin);
        var restricted = (await viewer.GetFromJsonAsync<Page<ProductChoice>>(path))!;
        Assert.All(restricted.Items, product => Assert.Null(product.PurchasePrice));
        using var denied = await viewer.GetAsync($"/api/v1/orders/product-search?kind=2&search={products[3].Sku}");
        Assert.Equal(HttpStatusCode.Forbidden, denied.StatusCode);
        using var seller = await Viewer(admin, "Sales Staff");
        var sales = (await seller.GetFromJsonAsync<Page<ProductChoice>>($"/api/v1/orders/product-search?kind=2&search={products[3].Sku}"))!;
        Assert.Null(Assert.Single(sales.Items).PurchasePrice);
    }

    [SqlServerFact]
    public async Task Audit_records_changed_values_and_masks_money_for_auditors_without_financial_grants()
    {
        using var admin = await fixture.AuthenticatedClientAsync();
        var code = "AU-" + Guid.NewGuid().ToString("N")[..8];
        var category = await Lookup(admin, "categories", code);
        var unit = await Lookup(admin, "units", code);
        var input = new ProductInput(code, "Nhật ký thay đổi", category.Id, unit.Id, 123.45m, 200, 3, null, null, true, null);
        var product = await Read<ProductResponse>(await admin.PostAsJsonAsync("/api/v1/products", input));
        await Read<ProductResponse>(await admin.PutAsJsonAsync($"/api/v1/products/{product.Id}",
            input with { Version = product.Version, PurchasePrice = 456.12m, SalePrice = 999.88m, MinimumStock = 7 }));
        var path = $"/api/v1/audit?entity=Product&search={product.Id}";
        var events = (await admin.GetFromJsonAsync<Page<AuditRow>>(path))!;
        var changed = Assert.Single(events.Items, row => row.Action == "UpdateProduct");
        Assert.Equal(123.45m, JsonDocument.Parse(changed.Before!).RootElement.GetProperty("purchasePrice").GetDecimal());
        Assert.Equal(456.12m, JsonDocument.Parse(changed.After!).RootElement.GetProperty("purchasePrice").GetDecimal());
        Assert.Equal(new[] { "minimumStock", "purchasePrice", "salePrice" }, JsonSerializer.Deserialize<string[]>(changed.ChangedFields!)!.Order().ToArray());
        Assert.False(string.IsNullOrWhiteSpace(changed.RequestId));
        Assert.Equal($"/san-pham/{product.Id}", changed.SourceHref);
        var profile = (await admin.GetFromJsonAsync<UserProfile>("/api/v1/auth/me"))!;
        var actorFiltered = (await admin.GetFromJsonAsync<Page<AuditRow>>(path + "&actor=" + Uri.EscapeDataString(profile.DisplayName)))!;
        Assert.Equal(events.Total, actorFiltered.Total);
        var role = (await admin.GetFromJsonAsync<RoleAccess[]>("/api/v1/roles"))!.Single(x => x.Name == "Viewer");
        var edited = await Read<RoleAccess>(await admin.PutAsJsonAsync("/api/v1/roles/Viewer", new UpdateRoleRequest([.. role.Permissions, Permissions.ViewAudit], role.Version)));
        try
        {
            using var viewer = await Viewer(admin);
            var audit = (await viewer.GetFromJsonAsync<Page<AuditRow>>(path))!;
            var visible = Assert.Single(audit.Items, row => row.Action == "UpdateProduct");
            Assert.False(JsonDocument.Parse(visible.After!).RootElement.TryGetProperty("purchasePrice", out _));
            Assert.DoesNotContain("purchasePrice", JsonSerializer.Deserialize<string[]>(visible.ChangedFields!)!);
            Assert.Equal(999.88m, JsonDocument.Parse(visible.After!).RootElement.GetProperty("salePrice").GetDecimal());
            edited = await Read<RoleAccess>(await admin.PutAsJsonAsync("/api/v1/roles/Viewer", new UpdateRoleRequest(
                [.. role.Permissions.Where(grant => grant != Permissions.ViewCatalog), Permissions.ViewAudit], edited.Version)));
            using var metadataOnly = await Viewer(admin);
            var restricted = (await metadataOnly.GetFromJsonAsync<Page<AuditRow>>(path))!;
            Assert.All(restricted.Items, entry => { Assert.Null(entry.Before); Assert.Null(entry.After); Assert.Null(entry.SourceHref); Assert.Equal("[]", entry.ChangedFields); });
        }
        finally
        {
            await Read<RoleAccess>(await admin.PutAsJsonAsync("/api/v1/roles/Viewer", new UpdateRoleRequest(role.Permissions, edited.Version)));
        }
    }

    [SqlServerFact]
    public async Task Only_trusted_proxy_can_select_rate_limit_client_address()
    {
        using var app = fixture.WithWebHostBuilder(builder => builder.ConfigureAppConfiguration((_, config) =>
            config.AddInMemoryCollection(new Dictionary<string, string?> { ["ReverseProxy:KnownProxies:0"] = "10.7.1.1" })));
        HttpClient Client(string peer) => new(app.Server.CreateHandler(context => context.Connection.RemoteIpAddress = IPAddress.Parse(peer)))
        { BaseAddress = new Uri(ErpFixture.Origin) };
        static async Task<HttpStatusCode> Attempt(HttpClient client, string forwarded, string protocol = "http")
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, "/api/v1/auth/login") { Content = JsonContent.Create(new { }) };
            request.Headers.Add("Origin", ErpFixture.Origin);
            request.Headers.Add("X-MiniErp-Session", "1");
            request.Headers.Add("X-Forwarded-For", forwarded);
            request.Headers.Add("X-Forwarded-Proto", protocol);
            using var response = await client.SendAsync(request);
            return response.StatusCode;
        }
        using var untrusted = Client("10.7.1.2");
        for (var i = 1; i <= 20; i++) Assert.Equal(HttpStatusCode.BadRequest, await Attempt(untrusted, $"198.51.100.{i}"));
        Assert.Equal(HttpStatusCode.TooManyRequests, await Attempt(untrusted, "198.51.100.99"));
        using var trusted = Client("10.7.1.1");
        for (var i = 0; i < 20; i++) Assert.Equal(HttpStatusCode.BadRequest, await Attempt(trusted, "203.0.113.10"));
        Assert.Equal(HttpStatusCode.TooManyRequests, await Attempt(trusted, "203.0.113.10"));
        Assert.Equal(HttpStatusCode.BadRequest, await Attempt(trusted, "203.0.113.11"));
        Assert.Equal(HttpStatusCode.TooManyRequests, await Attempt(trusted, "203.0.113.99, 203.0.113.10", "https, http"));
        Assert.Equal(HttpStatusCode.BadRequest, await Attempt(trusted, "203.0.113.99, 203.0.113.10")); // Mismatched headers are ignored.
    }

    private static Task<LookupResponse> Lookup(HttpClient client, string resource, string code) =>
        CreateLookup(client, resource, new LookupInput(code, "Kiểm tra " + code, true, null));
    private static async Task<LookupResponse> CreateLookup(HttpClient client, string resource, LookupInput input) =>
        await Read<LookupResponse>(await client.PostAsJsonAsync("/api/v1/" + resource, input));
    private async Task<HttpClient> Viewer(HttpClient admin, string role = "Viewer")
    {
        var email = $"v3-{Guid.NewGuid():N}@minierp.example";
        var password = Guid.NewGuid().ToString("N") + "Aa7!";
        await Read<UserAccount>(await admin.PostAsJsonAsync("/api/v1/users", new CreateUserRequest(email, "Người xem V3", password, role)));
        return await fixture.AuthenticatedClientAsync(email, password);
    }
    private static async Task<T> Read<T>(HttpResponseMessage response)
    {
        using (response) { response.EnsureSuccessStatusCode(); return (await response.Content.ReadFromJsonAsync<T>())!; }
    }
}

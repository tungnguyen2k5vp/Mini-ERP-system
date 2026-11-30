using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using MiniErp.Application;
using MiniErp.Application.Auth;
using MiniErp.Application.Catalog;
using MiniErp.Application.Orders;
using MiniErp.Infrastructure.Persistence;

namespace MiniErp.IntegrationTests;

[Collection("SqlServer")]
public sealed class PricingTests(ErpFixture fixture)
{
    private const string Groups = "/api/v1/pricing/groups";
    private const string Lists = "/api/v1/pricing/price-lists";
    private const string Resolve = "/api/v1/pricing/resolve";
    private static readonly DateOnly Date = new(2026, 11, 28);

    [SqlServerFact]
    public async Task Resolver_orders_scope_priority_tier_date_and_code_and_uses_current_base_unit()
    {
        using var admin = await fixture.AuthenticatedClientAsync();
        var (product, customer, prefix) = await Setup(admin);
        var other = await Partner(admin, "customers", prefix + "-OTHER");
        var group = await Post<CustomerGroupDetail>(admin, Groups, new CustomerGroupInput(Guid.NewGuid(), prefix, prefix, true, [customer.Id], null));
        var inactive = await Post<CustomerGroupDetail>(admin, Groups, new CustomerGroupInput(Guid.NewGuid(), prefix + "-OFF", prefix, false, [customer.Id], null));

        async Task<PriceListDetail> Add(string suffix, int priority, DateOnly from, decimal minimum, decimal price,
            Guid? groupId = null, Guid? customerId = null, DateOnly? until = null, bool active = true) =>
            await Post<PriceListDetail>(admin, Lists, new PriceListInput(Guid.NewGuid(), prefix + suffix, prefix, active, from,
                until, priority, customerId, groupId, [new(product.Id, product.UnitId, minimum, price)], null));

        var general = await Add("-GENERAL", 1000, Date, 1, 40);
        await Add("-OFF-GROUP", 1000, Date, 1, 10, groupId: inactive.Group.Id);
        await Add("-OFF-DIRECT", 1000, Date, 1, 10, customerId: customer.Id, active: false);
        await Add("-OLD", 5, Date.AddDays(-1), 2, 23, groupId: group.Group.Id);
        var winningCode = await Add("-A", 5, Date, 2, 22, groupId: group.Group.Id);
        await Add("-B", 5, Date, 2, 21, groupId: group.Group.Id);
        var winningTier = await Add("-TIER", 5, Date.AddDays(-1), 4, 20, groupId: group.Group.Id);
        await Add("-LOW-PRIORITY", 4, Date, 5, 19, groupId: group.Group.Id);
        var exact = await Add("-DIRECT", 0, Date, 6, 0, customerId: customer.Id, until: Date);

        async Task Check(Guid customerId, DateOnly date, decimal quantity, PriceListDetail? expected, decimal price, string source)
        {
            var lines = await Post<ResolvedPrice[]>(admin, Resolve, new PriceResolveInput(customerId, date, [new(product.Id, quantity)]));
            var row = Assert.Single(lines);
            Assert.Equal(product.Id, row.ProductId);
            Assert.Equal(product.UnitId, row.UnitId);
            Assert.Equal(1m, row.UnitFactor);
            Assert.Equal(price, row.ReferencePrice);
            Assert.Equal(expected?.PriceList.Id, row.PriceListId);
            Assert.Equal(expected?.PriceList.Code, row.PriceListCode);
            Assert.Equal(source, row.PriceSource);
        }

        await Check(customer.Id, Date.AddDays(-2), 9, null, 42, "Giá bán sản phẩm");
        await Check(customer.Id, Date, 1, general, 40, "Bảng giá chung");
        await Check(customer.Id, Date, 2, winningCode, 22, "Bảng giá nhóm khách hàng");
        await Check(customer.Id, Date, 5, winningTier, 20, "Bảng giá nhóm khách hàng");
        await Check(customer.Id, Date, 6, exact, 0, "Bảng giá khách hàng");
        await Check(customer.Id, Date.AddDays(1), 6, winningTier, 20, "Bảng giá nhóm khách hàng");
        await Check(other.Id, Date, 6, general, 40, "Bảng giá chung");

        var nextUnit = await Post<LookupResponse>(admin, "/api/v1/units", new LookupInput(prefix + "-NEW", "Hộp", true, null));
        product = await Put<ProductResponse>(admin, $"/api/v1/products/{product.Id}", new ProductInput(product.Sku, product.Name,
            product.CategoryId, nextUnit.Id, 7, product.SalePrice, 0, null, null, true, product.Version));
        await Check(customer.Id, Date, 6, null, 42, "Giá bán sản phẩm");
    }

    [SqlServerFact]
    public async Task Price_list_retries_survive_edits_and_inactive_references_while_row_versions_and_audits_are_atomic()
    {
        using var admin = await fixture.AuthenticatedClientAsync();
        var (product, customer, code) = await Setup(admin);
        var rows = Enumerable.Range(0, 20).Select(i => new PriceTierInput(product.Id, product.UnitId,
            999_999_999_998.9999m - i, 999_999_999_998.9999m)).ToArray();
        var input = new PriceListInput(Guid.NewGuid(), code.ToLowerInvariant(), new string('☃', 160), true,
            Date, Date, 1000, customer.Id, null, rows, null);
        var concurrent = await Task.WhenAll(Post<PriceListDetail>(admin, Lists, input),
            Post<PriceListDetail>(admin, Lists, input with { Rows = rows.Reverse().ToArray() }));
        Assert.All(concurrent, list => Assert.Equal(input.RequestId, list.PriceList.Id));
        var original = concurrent[0];
        Assert.Equal(code, original.PriceList.Code);
        var path = $"{Lists}/{original.PriceList.Id}";
        var replacement = input with { Rows = rows.Select(x => x with { UnitPrice = x.UnitPrice - 1m }).ToArray(), Version = original.PriceList.Version };
        var edited = await Put<PriceListDetail>(admin, path, replacement);
        Assert.False(edited.PriceList.Version.SequenceEqual(original.PriceList.Version));
        using var stale = await admin.PutAsJsonAsync(path, replacement);
        Assert.Equal(HttpStatusCode.Conflict, stale.StatusCode);
        Assert.Contains("stale_version", await stale.Content.ReadAsStringAsync());

        var otherList = await Post<PriceListDetail>(admin, Lists, input with { RequestId = Guid.NewGuid(), Code = code + "-OTHER" });
        using var conflictingEdit = await admin.PutAsJsonAsync(path, replacement with
        {
            Code = otherList.PriceList.Code, Rows = rows, Version = edited.PriceList.Version
        });
        Assert.Equal(HttpStatusCode.Conflict, conflictingEdit.StatusCode);
        await Put<PartnerResponse>(admin, $"/api/v1/customers/{customer.Id}",
            new PartnerInput(customer.Code, customer.Name, null, null, null, null, 0, 0, false, customer.Version));
        var replay = await Post<PriceListDetail>(admin, Lists, input);
        Assert.Equal(edited.PriceList.Version, replay.PriceList.Version);
        Assert.All(replay.Rows, row => Assert.Equal(rows[0].UnitPrice - 1m, row.UnitPrice));
        using var changed = await admin.PostAsJsonAsync(Lists, input with { Name = "Different payload" });
        Assert.Equal(HttpStatusCode.Conflict, changed.StatusCode);

        await using var scope = fixture.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ErpDbContext>();
        var key = input.RequestId.ToString();
        var audit = await db.AuditEntries.Where(x => x.Entity == "PriceList" && x.EntityId == key).OrderBy(x => x.Id).ToArrayAsync();
        Assert.Equal(2, audit.Length);
        var edit = audit[1];
        Assert.Equal("UpdatePriceList", edit.Action);
        Assert.Contains("rows", edit.ChangedFields);
        Assert.InRange(edit.Before!.Length, 1, 4000);
        Assert.InRange(edit.After!.Length, 1, 4000);
        using var before = JsonDocument.Parse(edit.Before);
        using var after = JsonDocument.Parse(edit.After);
        var oldTiers = before.RootElement.GetProperty("rows");
        var newTiers = after.RootElement.GetProperty("rows");
        Assert.Equal(rows.Length, oldTiers.GetArrayLength());
        Assert.Equal(rows.Length, newTiers.GetArrayLength());
        Assert.Equal(rows[0].UnitPrice, oldTiers[0].GetProperty("price").GetDecimal());
        Assert.Equal(rows[0].UnitPrice - 1m, newTiers[0].GetProperty("price").GetDecimal());
    }

    [SqlServerFact]
    public async Task Group_management_uses_explicit_grants_versions_and_active_customer_inputs()
    {
        using var admin = await fixture.AuthenticatedClientAsync();
        var (product, customer, code) = await Setup(admin);
        var supplier = await Partner(admin, "suppliers", code);
        var input = new CustomerGroupInput(Guid.NewGuid(), code, code, true, [supplier.Id], null);
        using var invalid = await admin.PostAsJsonAsync(Groups, input);
        Assert.Equal(HttpStatusCode.BadRequest, invalid.StatusCode);
        input = input with { CustomerIds = [customer.Id] };
        var group = await Post<CustomerGroupDetail>(admin, Groups, input);
        Assert.Equal(input.RequestId, group.Group.Id);
        var path = $"{Groups}/{group.Group.Id}";
        var edit = input with { CustomerIds = [], Version = group.Group.Version };
        var edited = await Put<CustomerGroupDetail>(admin, path, edit);
        Assert.False(edited.Group.Version.SequenceEqual(group.Group.Version));
        using var stale = await admin.PutAsJsonAsync(path, edit);
        Assert.Equal(HttpStatusCode.Conflict, stale.StatusCode);
        Assert.Empty((await Post<CustomerGroupDetail>(admin, Groups, input)).CustomerIds);

        var email = $"pricing-{Guid.NewGuid():N}@minierp.example";
        var password = Guid.NewGuid().ToString("N") + "Aa7!";
        await Post<UserAccount>(admin, "/api/v1/users", new CreateUserRequest(email, "Nhân viên bán hàng", password, "Sales Staff"));
        using var seller = await fixture.AuthenticatedClientAsync(email, password);
        using var metadata = await seller.GetAsync($"{Groups}?search={code}");
        Assert.Equal(HttpStatusCode.OK, metadata.StatusCode);
        Assert.DoesNotContain("customerIds", await metadata.Content.ReadAsStringAsync());
        Assert.Single((await metadata.Content.ReadFromJsonAsync<Page<CustomerGroupRow>>())!.Items);
        using var details = await seller.GetAsync(path);
        Assert.Equal(HttpStatusCode.Forbidden, details.StatusCode);
        using var write = await seller.PostAsJsonAsync(Groups, input with { RequestId = Guid.NewGuid() });
        Assert.Equal(HttpStatusCode.Forbidden, write.StatusCode);
        using var prices = await seller.PostAsJsonAsync(Resolve, new PriceResolveInput(customer.Id, Date, [new(product.Id, 1)]));
        Assert.Equal(HttpStatusCode.OK, prices.StatusCode);
        Assert.DoesNotContain("purchasePrice", await prices.Content.ReadAsStringAsync());
        using var duplicates = await seller.PostAsJsonAsync(Resolve, new PriceResolveInput(customer.Id, Date,
            [new(product.Id, 1), new(product.Id, 2)]));
        Assert.Equal(HttpStatusCode.BadRequest, duplicates.StatusCode);
    }

    [SqlServerFact]
    public async Task Deactivation_retains_archived_references_and_validates_changes_to_tiers_and_membership()
    {
        using var admin = await fixture.AuthenticatedClientAsync();
        var (product, customer, code) = await Setup(admin);
        var other = await Partner(admin, "customers", code + "-OTHER");
        var groupInput = new CustomerGroupInput(Guid.NewGuid(), code, code, true, [customer.Id], null);
        var group = await Post<CustomerGroupDetail>(admin, Groups, groupInput);
        var groupPath = $"{Groups}/{group.Group.Id}";
        var listInput = new PriceListInput(Guid.NewGuid(), code, code, true, Date, null, 0, null, group.Group.Id,
            [new(product.Id, product.UnitId, 1, 40)], null);
        var list = await Post<PriceListDetail>(admin, Lists, listInput);
        var listPath = $"{Lists}/{list.PriceList.Id}";
        var directInput = listInput with
        {
            RequestId = Guid.NewGuid(), Code = code + "-DIRECT", CustomerId = customer.Id, CustomerGroupId = null
        };
        var direct = await Post<PriceListDetail>(admin, Lists, directInput);

        await Put<PartnerResponse>(admin, $"/api/v1/customers/{customer.Id}",
            new PartnerInput(customer.Code, customer.Name, null, null, null, null, 0, 0, false, customer.Version));
        var unitPath = $"/api/v1/units/{product.UnitId}";
        var unit = (await admin.GetFromJsonAsync<LookupResponse>(unitPath))!;
        await Put<LookupResponse>(admin, unitPath, new LookupInput(unit.Code, unit.Name, false, unit.Version));

        var retireGroup = groupInput with { IsActive = false, Version = group.Group.Version };
        using var invalidMembership = await admin.PutAsJsonAsync(groupPath, retireGroup with { CustomerIds = [customer.Id, other.Id] });
        Assert.Equal(HttpStatusCode.BadRequest, invalidMembership.StatusCode);
        var inactiveGroup = await Put<CustomerGroupDetail>(admin, groupPath, retireGroup);
        Assert.False(inactiveGroup.Group.IsActive);
        Assert.Equal(customer.Id, Assert.Single(inactiveGroup.CustomerIds));
        Assert.False(group.Group.Version.SequenceEqual(inactiveGroup.Group.Version));

        var retireList = listInput with { IsActive = false, Version = list.PriceList.Version };
        using var invalidPrice = await admin.PutAsJsonAsync(listPath, retireList with
        {
            Rows = [listInput.Rows[0] with { UnitPrice = 39 }]
        });
        Assert.Equal(HttpStatusCode.BadRequest, invalidPrice.StatusCode);
        Assert.Contains("invalid_price_unit", await invalidPrice.Content.ReadAsStringAsync());
        var inactiveList = await Put<PriceListDetail>(admin, listPath, retireList);
        Assert.False(inactiveList.PriceList.IsActive);
        Assert.Equal(listInput.Rows[0], Assert.Single(inactiveList.Rows));
        Assert.False(list.PriceList.Version.SequenceEqual(inactiveList.PriceList.Version));
        var inactiveDirect = await Put<PriceListDetail>(admin, $"{Lists}/{direct.PriceList.Id}", directInput with
        {
            IsActive = false, Version = direct.PriceList.Version
        });
        Assert.False(inactiveDirect.PriceList.IsActive);
        Assert.Equal(customer.Id, inactiveDirect.PriceList.CustomerId);

        var updated = await Put<CustomerGroupDetail>(admin, groupPath, retireGroup with
        {
            CustomerIds = [other.Id], Version = inactiveGroup.Group.Version
        });
        Assert.Equal(other.Id, Assert.Single(updated.CustomerIds));
    }

    private static async Task<(ProductResponse Product, PartnerResponse Customer, string Code)> Setup(HttpClient client)
    {
        var code = "PR-" + Guid.NewGuid().ToString("N")[..8].ToUpperInvariant();
        var category = await Post<LookupResponse>(client, "/api/v1/categories", new LookupInput(code, code, true, null));
        var unit = await Post<LookupResponse>(client, "/api/v1/units", new LookupInput(code, "Cái", true, null));
        var product = await Post<ProductResponse>(client, "/api/v1/products", new ProductInput(code, code, category.Id, unit.Id,
            7, 42, 0, null, null, true, null));
        return (product, await Partner(client, "customers", code), code);
    }

    private static Task<PartnerResponse> Partner(HttpClient client, string path, string code) =>
        Post<PartnerResponse>(client, "/api/v1/" + path, new PartnerInput(code, code, null, null, null, null, 0, 0, true, null));

    private static async Task<T> Post<T>(HttpClient client, string path, object input) =>
        await Read<T>(await client.PostAsJsonAsync(path, input));

    private static async Task<T> Put<T>(HttpClient client, string path, object input) =>
        await Read<T>(await client.PutAsJsonAsync(path, input));

    private static async Task<T> Read<T>(HttpResponseMessage result)
    {
        using (result)
        {
            Assert.True(result.IsSuccessStatusCode, $"{result.StatusCode}: {await result.Content.ReadAsStringAsync()}");
            return (await result.Content.ReadFromJsonAsync<T>())!;
        }
    }
}

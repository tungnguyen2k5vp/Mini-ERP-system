using System.Net;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using MiniErp.Application.Auth;
using MiniErp.Application.Catalog;
using MiniErp.Application.Inventory;
using MiniErp.Domain.Inventory;
using MiniErp.Infrastructure.Persistence;

namespace MiniErp.IntegrationTests;

[Collection("SqlServer")]
public sealed class BarcodeTests(ErpFixture fixture)
{
    private const string Scan = "/api/v1/barcodes/scan";
    private const string Docs = "/api/v1/inventory/documents";

    [SqlServerFact]
    public async Task Codes_are_exact_global_and_versioned_without_exposing_financial_fields()
    {
        using var admin = await fixture.AuthenticatedClientAsync();
        var data = await SetupAsync(admin);
        var code = "00Ab-" + data.Code;
        var path = Registry(data.Product.Id);
        var input = new BarcodeInput(code, data.Alternate.Id, true);
        var registrations = await Task.WhenAll(admin.PutAsJsonAsync(path, input), admin.PutAsJsonAsync(path, input));
        var row = await ReadAsync<BarcodeRow>(registrations[0]);
        Assert.Equal(row.Version, (await ReadAsync<BarcodeRow>(registrations[1])).Version);
        Assert.Equal(3, row.UnitFactor);
        Assert.True(row.CanScan);

        var variant = await PutAsync<BarcodeRow>(admin, path, input with { Code = code.ToUpperInvariant(), UnitId = data.Product.UnitId });
        Assert.Equal(1, variant.UnitFactor);
        var scan = await ReadAsync<BarcodeScanResult>(await admin.PostAsJsonAsync(Scan, new BarcodeScanInput(code + "\r\n", "catalog")));
        Assert.Equal(code, scan.Code);
        Assert.Equal(data.Alternate.Id, scan.UnitId);
        Assert.Equal(data.Product.UnitId, scan.BaseUnitId);
        await ExpectStatusAsync(HttpStatusCode.NotFound, admin.PostAsJsonAsync(Scan, new BarcodeScanInput(code.ToLowerInvariant(), "catalog")));
        await ExpectStatusAsync(HttpStatusCode.BadRequest, admin.PostAsJsonAsync(Scan, new BarcodeScanInput(" " + code, "catalog")));
        await ExpectStatusAsync(HttpStatusCode.BadRequest, admin.PostAsJsonAsync(Scan, new BarcodeScanInput(code + "\t", "catalog")));
        await ExpectStatusAsync(HttpStatusCode.Conflict, admin.PutAsJsonAsync(path, input with { UnitId = data.Product.UnitId }));

        var otherProduct = await CreateProductAsync(admin, data.Code + "-OTHER", data.Product.CategoryId, data.Product.UnitId);
        await ExpectStatusAsync(HttpStatusCode.Conflict, admin.PutAsJsonAsync(Registry(otherProduct.Id), input with { UnitId = otherProduct.UnitId }));
        var inactive = await PutAsync<BarcodeRow>(admin, path, input with { IsActive = false, Version = row.Version });
        Assert.False(inactive.CanScan);
        Assert.False(row.Version.SequenceEqual(inactive.Version));
        await ExpectStatusAsync(HttpStatusCode.Conflict, admin.PostAsJsonAsync(Scan, new BarcodeScanInput(code, "inventory")));
        await ExpectStatusAsync(HttpStatusCode.Conflict, admin.PutAsJsonAsync(path, input with { Version = row.Version }));
        Assert.True((await PutAsync<BarcodeRow>(admin, path, input with { Version = inactive.Version })).CanScan);

        async Task<HttpClient> LoginRoleAsync(string role)
        {
            var email = "barcode-" + Guid.NewGuid().ToString("N") + "@minierp.example";
            var password = Guid.NewGuid().ToString("N") + "Aa7!";
            await ReadAsync<UserAccount>(await admin.PostAsJsonAsync("/api/v1/users", new CreateUserRequest(email, role, password, role)));
            return await fixture.AuthenticatedClientAsync(email, password);
        }
        using var warehouse = await LoginRoleAsync("Warehouse Staff");
        using var safe = await warehouse.PostAsJsonAsync(Scan, new BarcodeScanInput(code, "inventory"));
        Assert.Equal(HttpStatusCode.OK, safe.StatusCode);
        var json = await safe.Content.ReadAsStringAsync();
        Assert.DoesNotContain("price", json, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("cost", json, StringComparison.OrdinalIgnoreCase);
        await ExpectStatusAsync(HttpStatusCode.Forbidden, warehouse.PutAsJsonAsync(path, input));
        using var seller = await LoginRoleAsync("Sales Staff");
        await ExpectStatusAsync(HttpStatusCode.OK, seller.PostAsJsonAsync(Scan, new BarcodeScanInput(code, "sales")));
        await ExpectStatusAsync(HttpStatusCode.Forbidden, seller.PostAsJsonAsync(Scan, new BarcodeScanInput(code, "purchase")));

        await using var scope = fixture.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ErpDbContext>();
        var productId = data.Product.Id.ToString();
        Assert.Equal(2, await db.AuditEntries.CountAsync(x => x.Action == "RegisterProductBarcode" && x.EntityId == productId));
        Assert.Equal(2, await db.AuditEntries.CountAsync(x => x.Action == "UpdateProductBarcode" && x.EntityId == productId));
    }

    [SqlServerFact]
    public async Task Stale_or_retired_package_scan_cannot_change_a_draft_and_original_request_still_replays()
    {
        using var admin = await fixture.AuthenticatedClientAsync();
        var data = await SetupAsync(admin);
        var code = "000-" + data.Code;
        var path = Registry(data.Product.Id);
        var input = new BarcodeInput(code, data.Alternate.Id, true);
        var barcode = await PutAsync<BarcodeRow>(admin, path, input);
        var receipt = new StockDocumentInput(Guid.NewGuid(), StockKind.Receipt, data.Warehouse.Id, null, null,
            [new StockLineInput(data.Product.Id, 2, 30, data.Alternate.Id, Barcode: code)]);
        var saved = await ReadAsync<StockDocumentResponse>(await admin.PostAsJsonAsync(Docs, receipt));
        Assert.Equal(6, Assert.Single(saved.Lines).Quantity);
        Assert.Equal(2, Assert.Single(saved.Lines).EnteredQuantity);

        var map = await PutAsync<ProductUnitChoice[]>(admin, UnitPath(data.Product.Id, data.Alternate.Id),
            new ProductUnitInput(5, true, data.Unit.Version));
        await ExpectStatusAsync(HttpStatusCode.Conflict, admin.PostAsJsonAsync(Scan, new BarcodeScanInput(code, "inventory")));
        await ExpectStatusAsync(HttpStatusCode.Conflict, admin.PostAsJsonAsync(Docs, receipt with { RequestId = Guid.NewGuid() }));
        var replay = await ReadAsync<StockDocumentResponse>(await admin.PostAsJsonAsync(Docs, receipt));
        Assert.Equal(saved.Document.Id, replay.Document.Id);
        Assert.Equal(6, Assert.Single(replay.Lines).Quantity);

        var archived = await PutAsync<BarcodeRow>(admin, path, input with { IsActive = false, Version = barcode.Version });
        await ExpectStatusAsync(HttpStatusCode.Conflict, admin.PutAsJsonAsync(path, input with { Version = archived.Version }));
        var current = await PutAsync<BarcodeRow>(admin, path, input with { Code = code + "-NEW" });
        Assert.Equal(5, current.UnitFactor);
        var currentMap = Assert.Single(map, x => !x.IsBase);
        await PutAsync<ProductUnitChoice[]>(admin, UnitPath(data.Product.Id, data.Alternate.Id), new ProductUnitInput(5, false, currentMap.Version));
        await ExpectStatusAsync(HttpStatusCode.BadRequest, admin.PostAsJsonAsync(Scan, new BarcodeScanInput(current.Code, "inventory")));
    }

    private static string Registry(Guid product) => $"/api/v1/products/{product}/barcodes";
    private static string UnitPath(Guid product, Guid unit) => $"/api/v1/products/{product}/units/{unit}";

    private static async Task<(string Code, ProductResponse Product, LookupResponse Alternate, LookupResponse Warehouse, ProductUnitChoice Unit)> SetupAsync(HttpClient admin)
    {
        var code = "BAR-" + Guid.NewGuid().ToString("N")[..10];
        async Task<LookupResponse> Lookup(string kind, string suffix) =>
            await ReadAsync<LookupResponse>(await admin.PostAsJsonAsync("/api/v1/" + kind, new LookupInput(code + suffix, code + suffix, true, null)));
        var category = await Lookup("categories", "-CAT");
        var unit = await Lookup("units", "-BASE");
        var alternate = await Lookup("units", "-PACK");
        var warehouse = await Lookup("warehouses", "-WH");
        var product = await CreateProductAsync(admin, code, category.Id, unit.Id);
        var unitRows = await PutAsync<ProductUnitChoice[]>(admin, UnitPath(product.Id, alternate.Id), new ProductUnitInput(3, true, null));
        return (code, product, alternate, warehouse, Assert.Single(unitRows, x => !x.IsBase));
    }

    private static async Task<ProductResponse> CreateProductAsync(HttpClient admin, string code, Guid category, Guid unit) =>
        await ReadAsync<ProductResponse>(await admin.PostAsJsonAsync("/api/v1/products",
            new ProductInput(code, code, category, unit, 10, 20, 0, null, null, true, null)));

    private static async Task<T> PutAsync<T>(HttpClient client, string path, object input) =>
        await ReadAsync<T>(await client.PutAsJsonAsync(path, input));

    private static async Task<T> ReadAsync<T>(HttpResponseMessage response)
    {
        using (response)
        {
            Assert.True(response.IsSuccessStatusCode, $"{response.StatusCode}: {await response.Content.ReadAsStringAsync()}");
            return (await response.Content.ReadFromJsonAsync<T>())!;
        }
    }

    private static async Task ExpectStatusAsync(HttpStatusCode expected, Task<HttpResponseMessage> request)
    {
        using var response = await request;
        Assert.True(response.StatusCode == expected, $"{response.StatusCode}: {await response.Content.ReadAsStringAsync()}");
    }
}

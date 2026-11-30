using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using MiniErp.Application;
using MiniErp.Application.Auth;
using MiniErp.Application.Catalog;
using MiniErp.Application.Finance;
using MiniErp.Application.Inventory;
using MiniErp.Application.Orders;
using MiniErp.Application.Reporting;
using MiniErp.Domain.Catalog;
using MiniErp.Domain.Inventory;
using MiniErp.Domain.Orders;
using MiniErp.Infrastructure.Persistence;

namespace MiniErp.IntegrationTests;

[Collection("SqlServer")]
public sealed class UnitOfMeasureTests(ErpFixture fixture)
{
    private const string Api = "/api/v1";
    private const string Stocks = Api + "/inventory/documents";
    private const string Quotes = Api + "/quotations";
    private const string Orders = Api + "/orders";
    private const string Lists = Api + "/pricing/price-lists";

    [SqlServerFact]
    public async Task Purchase_edit_and_fulfillment_use_the_captured_factor_and_close_exact_invoice_cents()
    {
        using var admin = await fixture.AuthenticatedClientAsync();
        var s = await SeedAsync();
        var mapping = await SetUnitAsync(admin, s, s.Pack, 3);
        var input = new OrderInput(Guid.NewGuid(), OrderKind.Purchase, s.Supplier, s.Warehouse, "Original", [new(s.Product, 1, 1, s.Pack)]);
        var purchase = await ReadAsync<OrderDetail>(admin.PostAsJsonAsync(Orders, input));
        var explicitPack = await ReadAsync<OrderDetail>(admin.PostAsJsonAsync(Orders,
            input with { RequestId = Guid.NewGuid(), Lines = [new(s.Product, 2, 1, s.Pack)] }));
        var original = Assert.Single(purchase.Lines);
        Assert.Equal(3m, original.Quantity);
        Assert.Equal(.3333m, original.UnitPrice);
        Assert.Equal(1m, original.NetAmount);
        Assert.Equal(s.Base, original.BaseUnitId);
        Assert.Equal(s.Pack, original.SelectedUnitId);
        Assert.Equal(1m, original.EnteredQuantity);
        Assert.Equal(1m, original.EnteredUnitPrice);

        mapping = await SetUnitAsync(admin, s, s.Pack, 5, mapping.Version);
        purchase = await ReadAsync<OrderDetail>(admin.PutAsJsonAsync($"{Orders}/{purchase.Order.Id}",
            new OrderEditInput(purchase.Order.Version, s.Supplier, s.Warehouse, "Edited note", null, input.Lines)));
        Assert.Equal("Edited note", purchase.Note);
        Assert.Equal(original, Assert.Single(purchase.Lines));
        await SetUnitAsync(admin, s, s.Pack, 5, mapping.Version, active: false);
        purchase = await ApproveAsync(admin, purchase);
        for (var i = 0; i < 3; i++)
            purchase = await FulfillAsync(admin, purchase, s.Product, 1);
        Assert.Equal(OrderStatus.Fulfilled, purchase.Order.Status);
        Assert.Equal(3m, Assert.Single(purchase.Lines).FulfilledQuantity);
        var invoices = await admin.GetFromJsonAsync<Page<InvoiceRow>>($"{Api}/finance/invoices?partnerId={s.Supplier}");
        Assert.Equal(new[] { .33m, .34m, .33m },
            invoices!.Items.Where(x => x.OrderId == purchase.Order.Id).OrderBy(x => x.Id).Select(x => x.Amount));
        Assert.Equal(1m, purchase.Fulfillments.Sum(x => x.Amount));

        explicitPack = await ApproveAsync(admin, explicitPack);
        explicitPack = await FulfillAsync(admin, explicitPack, s.Product, .5m, unitId: s.Pack);
        Assert.Equal(OrderStatus.Partial, explicitPack.Order.Status);
        Assert.Equal(1.5m, Assert.Single(explicitPack.Lines).FulfilledQuantity);
        var stock = await admin.GetFromJsonAsync<StockDocumentResponse>($"{Stocks}/{Assert.Single(explicitPack.Fulfillments).StockDocumentId}");
        var received = Assert.Single(stock!.Lines);
        Assert.Equal(1.5m, received.Quantity);
        Assert.Equal(.5m, received.EnteredQuantity);
        Assert.Equal(3m, received.UnitFactor);
        Assert.Equal(s.Pack, received.UnitId);
        Assert.Equal(.3333m, received.UnitCost);
        Assert.Equal(1m, received.EnteredUnitCost);
        var fulfillmentId = Assert.Single(explicitPack.Fulfillments).Id;
        var reversed = await ReadAsync<OrderDetail>(admin.PostAsync($"{Orders}/{explicitPack.Order.Id}/fulfillments/{fulfillmentId}/reverse", null));
        var reversalId = Assert.Single(reversed.Fulfillments, x => x.ReversesId == fulfillmentId).StockDocumentId;
        var reversal = await admin.GetFromJsonAsync<StockDocumentResponse>($"{Stocks}/{reversalId}");
        Assert.Equal(received, Assert.Single(reversal!.Lines));
    }

    [SqlServerFact]
    public async Task Quotation_snapshot_converts_after_unit_retirement_and_republished_tiers_use_the_new_factor()
    {
        using var admin = await fixture.AuthenticatedClientAsync();
        var s = await SeedAsync();
        var mapping = await SetUnitAsync(admin, s, s.Pack, 3);
        var today = BusinessCalendar.DateAt(DateTime.UtcNow);
        var line = new QuotationLineInput(s.Product, 1, UnitId: s.Pack);
        var preview = await ReadAsync<QuotationPreview>(admin.PostAsJsonAsync(Quotes + "/preview",
            new QuotationPreviewInput([line], 0, 0, s.Customer, today)));
        Assert.Equal(3m, Assert.Single(preview.Lines).ReferencePrice);
        Assert.Equal(3m, preview.Totals.NetAmount);
        var quote = await ReadAsync<QuotationDetail>(admin.PostAsJsonAsync(Quotes, new QuotationInput(Guid.NewGuid(), s.Customer,
            s.Warehouse, today, today.AddDays(14), null, 30, null, null, 0, 0, [line with { UnitPrice = 1 }])));
        var frozen = Assert.Single(quote.Lines);
        Assert.Equal(3m, frozen.Quantity);
        Assert.Equal(.3333m, frozen.UnitPrice);
        Assert.Equal(1m, frozen.EnteredUnitPrice);
        Assert.Equal(1m, frozen.NetAmount);
        quote = await AcceptAsync(admin, quote);

        var priceInput = new PriceListInput(Guid.NewGuid(), "UOM-" + Guid.NewGuid().ToString("N")[..10],
            "Pack price", true, today, null, 1, s.Customer, null, [new(s.Product, s.Pack, 1, 2)], null);
        var priceList = await ReadAsync<PriceListDetail>(admin.PostAsJsonAsync(Lists, priceInput));
        Assert.Equal(3m, Assert.Single(priceList.Rows).UnitFactor);
        var resolve = new PriceResolveInput(s.Customer, today, [new(s.Product, 1, s.Pack)]);
        var listed = await ReadAsync<ResolvedPrice[]>(admin.PostAsJsonAsync(Api + "/pricing/resolve", resolve));
        Assert.Equal(2m, Assert.Single(listed).ReferencePrice);

        mapping = await SetUnitAsync(admin, s, s.Pack, 5, mapping.Version);
        var fallback = Assert.Single(await ReadAsync<ResolvedPrice[]>(admin.PostAsJsonAsync(Api + "/pricing/resolve", resolve)));
        Assert.Equal(5m, fallback.ReferencePrice);
        Assert.Null(fallback.PriceListId);
        priceList = await ReadAsync<PriceListDetail>(admin.PutAsJsonAsync($"{Lists}/{priceList.PriceList.Id}", priceInput with { Version = priceList.PriceList.Version }));
        Assert.Equal(5m, Assert.Single(priceList.Rows).UnitFactor);
        var republished = Assert.Single(await ReadAsync<ResolvedPrice[]>(admin.PostAsJsonAsync(Api + "/pricing/resolve", resolve)));
        Assert.Equal(2m, republished.ReferencePrice);
        Assert.Equal(priceList.PriceList.Id, republished.PriceListId);
        await SetUnitAsync(admin, s, s.Pack, 5, mapping.Version, active: false);
        await ProblemAsync(admin.PostAsJsonAsync($"{Quotes}/{quote.Quotation.Id}/copy", new QuotationCopyInput(Guid.NewGuid(), quote.Quotation.Version)),
            HttpStatusCode.BadRequest, "invalid_price_product");

        var order = await ReadAsync<OrderDetail>(admin.PostAsJsonAsync($"{Quotes}/{quote.Quotation.Id}/convert", new OrderVersion(quote.Quotation.Version)));
        var sold = Assert.Single(order.Lines);
        Assert.Equal(3m, sold.Quantity);
        Assert.Equal(3m, sold.UnitFactor);
        Assert.Equal(s.Pack, sold.SelectedUnitId);
        Assert.Equal(1m, order.Order.Total);
        await PostAsync(admin, await StockAsync(admin, s, StockKind.Receipt, new(s.Product, 4, 1)));
        order = await ApproveAsync(admin, order);
        Assert.Equal(3m, Assert.Single(order.Lines).ReservedQuantity);
        order = await FulfillAsync(admin, order, s.Product, 1);
        order = await FulfillAsync(admin, order, s.Product, .5m, isReturn: true);
        var partial = Assert.Single(order.Lines);
        Assert.Equal(1m, partial.FulfilledQuantity);
        Assert.Equal(.5m, partial.ReturnedQuantity);
        Assert.Equal(2m, partial.ReservedQuantity);
        var balance = await BalanceAsync(admin, s);
        Assert.Equal(3.5m, balance.OnHand);
        Assert.Equal(2m, balance.Reserved);
    }

    [SqlServerFact]
    public async Task Legacy_quotation_note_edit_retains_the_original_base_unit_even_after_a_catalog_change()
    {
        using var admin = await fixture.AuthenticatedClientAsync();
        var s = await SeedAsync();
        var today = BusinessCalendar.DateAt(DateTime.UtcNow);
        var input = new QuotationInput(Guid.NewGuid(), s.Customer, s.Warehouse, today, today.AddDays(14),
            null, 30, null, null, 0, 0, [new(s.Product, 1)]);
        var quote = await ReadAsync<QuotationDetail>(admin.PostAsJsonAsync(Quotes, input));
        await using (var scope = fixture.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ErpDbContext>();
            var updated = await db.Set<QuotationLine>().Where(x => x.QuotationId == quote.Quotation.Id)
                .ExecuteUpdateAsync(set => set.SetProperty(x => x.BaseUnitId, (Guid?)null)
                    .SetProperty(x => x.EnteredQuantity, (decimal?)null).SetProperty(x => x.EnteredUnitPrice, (decimal?)null));
            Assert.Equal(1, updated);
        }
        var product = (await admin.GetFromJsonAsync<ProductResponse>($"{Api}/products/{s.Product}"))!;
        await ReadAsync<ProductResponse>(admin.PutAsJsonAsync($"{Api}/products/{s.Product}", new ProductInput(product.Sku, product.Name,
            product.CategoryId, s.Other, 1, 1, 0, null, null, true, product.Version)));
        quote = await ReadAsync<QuotationDetail>(admin.PutAsJsonAsync($"{Quotes}/{quote.Quotation.Id}",
            input with { Note = "Legacy note edit", Version = quote.Quotation.Version }));
        var line = Assert.Single(quote.Lines);
        Assert.Equal(s.Base, line.BaseUnitId);
        Assert.Equal(s.Base, line.SelectedUnitId);
        Assert.Equal(1m, line.UnitFactor);
        quote = await AcceptAsync(admin, quote);
        await ProblemAsync(admin.PostAsJsonAsync($"{Quotes}/{quote.Quotation.Id}/convert", new OrderVersion(quote.Quotation.Version)),
            HttpStatusCode.Conflict, "quotation_unit_changed");
        var unconverted = (await admin.GetFromJsonAsync<QuotationDetail>($"{Quotes}/{quote.Quotation.Id}"))!;
        Assert.Equal(QuotationStatus.Accepted, unconverted.Quotation.Status);
        Assert.Null(unconverted.Quotation.SalesOrderId);
    }

    [SqlServerFact]
    public async Task Accepted_quotation_at_amount_limit_uses_exact_agreed_total_when_converting()
    {
        using var admin = await fixture.AuthenticatedClientAsync();
        var s = await SeedAsync();
        await SetUnitAsync(admin, s, s.Pack, 4);
        var today = BusinessCalendar.DateAt(DateTime.UtcNow);
        var quote = await ReadAsync<QuotationDetail>(admin.PostAsJsonAsync(Quotes, new QuotationInput(Guid.NewGuid(), s.Customer,
            s.Warehouse, today, today.AddDays(14), null, 30, null, null, 0, 0, [new(s.Product, 100_000_000_000m, 9.9999m, UnitId: s.Pack)])));
        Assert.Equal(999_990_000_000m, quote.Quotation.NetAmount);
        quote = await AcceptAsync(admin, quote);
        var order = await ReadAsync<OrderDetail>(admin.PostAsJsonAsync($"{Quotes}/{quote.Quotation.Id}/convert", new OrderVersion(quote.Quotation.Version)));
        var line = Assert.Single(order.Lines);
        Assert.Equal(400_000_000_000m, line.Quantity);
        Assert.Equal(2.5m, line.UnitPrice);
        Assert.Equal(1_000_000_000_000m, line.Quantity * line.UnitPrice);
        Assert.Equal(999_990_000_000m, order.Order.Total);
        Assert.Equal(OrderStatus.Draft, order.Order.Status);
        Assert.Empty(order.Fulfillments);
        await using var scope = fixture.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ErpDbContext>();
        Assert.False(await db.StockBalances.AnyAsync(x => x.ProductId == s.Product));
    }

    [SqlServerFact]
    public async Task Stock_documents_preserve_conversions_and_hidden_base_cost_during_edits()
    {
        using var admin = await fixture.AuthenticatedClientAsync();
        var s = await SeedAsync();
        var mapping = await SetUnitAsync(admin, s, s.Pack, 24);
        var crate = await SetUnitAsync(admin, s, s.Other, 30);
        var line = new StockLineInput(s.Product, 2, 240, s.Pack);
        var receipt = await StockAsync(admin, s, StockKind.Receipt, line);
        var hidden = await StockAsync(admin, s, StockKind.Receipt, line);
        var original = Assert.Single(receipt.Lines);
        Assert.Equal(48m, original.Quantity);
        Assert.Equal(10m, original.UnitCost);
        Assert.Equal(2m, original.EnteredQuantity);
        Assert.Equal(240m, original.EnteredUnitCost);
        var second = await SeedAsync();
        await ProblemAsync(admin.PutAsJsonAsync($"{Stocks}/{receipt.Document.Id}", new StockDocumentEditInput(
            receipt.Document.Version, s.Warehouse, null, "Add a product", [line, new(second.Product, 1, null)])),
            HttpStatusCode.BadRequest, "unit_cost_required");
        var unchanged = (await admin.GetFromJsonAsync<StockDocumentResponse>($"{Stocks}/{receipt.Document.Id}"))!;
        Assert.Equal(receipt.Document.Version, unchanged.Document.Version);
        Assert.Equal(original, Assert.Single(unchanged.Lines));

        await SetUnitAsync(admin, s, s.Pack, 30, mapping.Version);
        receipt = await ReadAsync<StockDocumentResponse>(admin.PutAsJsonAsync($"{Stocks}/{receipt.Document.Id}",
            new StockDocumentEditInput(receipt.Document.Version, s.Warehouse, null, "Edited note", [line])));
        Assert.Equal(original, Assert.Single(receipt.Lines));
        receipt = await PostAsync(admin, receipt);
        Assert.Equal(48m, (await BalanceAsync(admin, s)).OnHand);
        var reversal = await ReadAsync<StockDocumentResponse>(admin.PostAsync($"{Stocks}/{receipt.Document.Id}/reverse", null));
        Assert.Equal(original, Assert.Single(reversal.Lines));
        Assert.Equal(receipt.Document.Id, reversal.Document.ReversesId);
        Assert.Equal(0m, (await BalanceAsync(admin, s)).OnHand);

        using var warehouse = await RegisterAsync(admin, "Warehouse Staff");
        var stockPath = $"{Stocks}/{hidden.Document.Id}";
        var redacted = (await warehouse.GetFromJsonAsync<StockDocumentResponse>(stockPath))!;
        Assert.Null(Assert.Single(redacted.Lines).UnitCost);
        Assert.Null(redacted.Lines[0].EnteredUnitCost);
        var edited = await ReadAsync<StockDocumentResponse>(warehouse.PutAsJsonAsync(stockPath,
            new StockDocumentEditInput(redacted.Document.Version, s.Warehouse, null, "Change unit", [new(s.Product, 1, null, s.Other)])));
        Assert.Null(Assert.Single(edited.Lines).UnitCost);
        Assert.Null(edited.Lines[0].EnteredUnitCost);
        var persisted = (await admin.GetFromJsonAsync<StockDocumentResponse>(stockPath))!;
        Assert.Equal(30m, Assert.Single(persisted.Lines).Quantity);
        Assert.Equal(10m, persisted.Lines[0].UnitCost);
        Assert.Equal(300m, persisted.Lines[0].EnteredUnitCost);
        await PostAsync(admin, persisted);

        var adjustment = await PostAsync(admin, await StockAsync(admin, s, StockKind.Adjustment, new(s.Product, -.5m, null, s.Other)));
        Assert.Equal(-15m, Assert.Single(adjustment.Lines).Quantity);
        Assert.Equal(15m, (await BalanceAsync(admin, s)).OnHand);
        var count = await PostAsync(admin, await StockAsync(admin, s, StockKind.Count, new(s.Product, 0, null, s.Other)));
        Assert.Equal(0m, Assert.Single(count.Lines).EnteredQuantity);
        Assert.Equal(0m, (await BalanceAsync(admin, s)).OnHand);

        await SetUnitAsync(admin, s, s.Other, 30.0001m, crate.Version);
        var requestId = Guid.NewGuid();
        await ProblemAsync(admin.PostAsJsonAsync(Stocks, new StockDocumentInput(requestId, StockKind.Receipt, s.Warehouse, null, null,
            [new(s.Product, .0001m, 10, s.Other)])), HttpStatusCode.BadRequest, "invalid_decimal");
        await using var scope = fixture.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ErpDbContext>();
        Assert.False(await db.StockDocuments.AnyAsync(x => x.RequestId == requestId));
    }

    [SqlServerFact]
    public async Task Registry_enforces_permissions_versions_base_unit_and_capacity()
    {
        using var admin = await fixture.AuthenticatedClientAsync();
        var s = await SeedAsync();
        var mapping = await SetUnitAsync(admin, s, s.Pack, 3);
        var updated = await SetUnitAsync(admin, s, s.Pack, 5, mapping.Version);
        var units = (await admin.GetFromJsonAsync<ProductUnitChoice[]>(UnitPath(s)))!;
        Assert.Equal(1m, Assert.Single(units, x => x.IsBase).Factor);
        Assert.Equal(5m, Assert.Single(units, x => x.UnitId == s.Pack).Factor);
        Assert.False(mapping.Version!.SequenceEqual(updated.Version!));
        await ProblemAsync(admin.PutAsJsonAsync($"{UnitPath(s)}/{s.Pack}", new ProductUnitInput(7, true, mapping.Version)),
            HttpStatusCode.Conflict, "stale_version");
        await ProblemAsync(admin.PutAsJsonAsync($"{UnitPath(s)}/{s.Base}", new ProductUnitInput(7, true, null)),
            HttpStatusCode.BadRequest, "base_unit_fixed");
        var product = (await admin.GetFromJsonAsync<ProductResponse>($"{Api}/products/{s.Product}"))!;
        await ProblemAsync(admin.PutAsJsonAsync($"{Api}/products/{s.Product}", new ProductInput(product.Sku, product.Name,
            product.CategoryId, s.Other, 1, 1, 0, null, null, true, product.Version)), HttpStatusCode.Conflict, "product_unit_in_use");
        using var viewer = await RegisterAsync(admin, "Viewer");
        Assert.NotNull(await viewer.GetFromJsonAsync<ProductUnitChoice[]>(UnitPath(s)));
        using var denied = await viewer.PutAsJsonAsync($"{UnitPath(s)}/{s.Pack}", new ProductUnitInput(7, true, updated.Version));
        Assert.Equal(HttpStatusCode.Forbidden, denied.StatusCode);

        var code = Guid.NewGuid().ToString("N")[..12];
        var added = Enumerable.Range(0, 19).Select(i => new CatalogLookup { Kind = LookupKind.Unit, Code = code + i, Name = code + i }).ToArray();
        await using (var scope = fixture.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ErpDbContext>();
            db.AddRange(added);
            db.AddRange(added.Select(x => new ProductUnit { ProductId = s.Product, UnitId = x.Id, Factor = 2, IsActive = true }));
            await db.SaveChangesAsync();
        }
        await ProblemAsync(admin.PutAsJsonAsync($"{UnitPath(s)}/{s.Other}", new ProductUnitInput(7, true, null)),
            HttpStatusCode.BadRequest, "unit_limit");
    }

    private sealed record Seed(Guid Product, Guid Base, Guid Pack, Guid Other, Guid Warehouse, Guid Customer, Guid Supplier);

    private async Task<Seed> SeedAsync()
    {
        var code = Guid.NewGuid().ToString("N")[..12];
        CatalogLookup Lookup(LookupKind kind, string suffix) => new() { Kind = kind, Code = code + suffix, Name = code + suffix };
        var category = Lookup(LookupKind.Category, "C");
        var warehouse = Lookup(LookupKind.Warehouse, "W");
        var unit = Lookup(LookupKind.Unit, "U");
        var pack = Lookup(LookupKind.Unit, "P");
        var other = Lookup(LookupKind.Unit, "B");
        var customer = new BusinessPartner { Kind = PartnerKind.Customer, Code = code, Name = code, CreditLimit = 1000 };
        var supplier = new BusinessPartner { Kind = PartnerKind.Supplier, Code = code, Name = code };
        var product = new Product { Sku = code, Name = code, CategoryId = category.Id, UnitId = unit.Id,
            PurchasePrice = 1, SalePrice = 1, CreatedAtUtc = DateTime.UtcNow, UpdatedAtUtc = DateTime.UtcNow };
        await using var scope = fixture.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ErpDbContext>();
        db.AddRange(category, warehouse, unit, pack, other, customer, supplier, product);
        await db.SaveChangesAsync();
        return new(product.Id, unit.Id, pack.Id, other.Id, warehouse.Id, customer.Id, supplier.Id);
    }

    private async Task<HttpClient> RegisterAsync(HttpClient admin, string role)
    {
        var email = $"uom-{Guid.NewGuid():N}@minierp.example";
        var password = Guid.NewGuid().ToString("N") + "Aa7!";
        await ReadAsync<UserAccount>(admin.PostAsJsonAsync(Api + "/users", new CreateUserRequest(email, "Unit tests", password, role)));
        return await fixture.AuthenticatedClientAsync(email, password);
    }

    private static string UnitPath(Seed s) => $"{Api}/products/{s.Product}/units";

    private static async Task<ProductUnitChoice> SetUnitAsync(HttpClient client, Seed s, Guid unitId, decimal factor,
        byte[]? version = null, bool active = true) =>
        Assert.Single(await ReadAsync<ProductUnitChoice[]>(client.PutAsJsonAsync($"{UnitPath(s)}/{unitId}", new ProductUnitInput(factor, active, version))),
            x => x.UnitId == unitId);

    private static async Task<OrderDetail> ApproveAsync(HttpClient client, OrderDetail order)
    {
        foreach (var action in new[] { "submit", "approve" })
            order = await ReadAsync<OrderDetail>(client.PostAsJsonAsync($"{Orders}/{order.Order.Id}/{action}", new OrderVersion(order.Order.Version)));
        return order;
    }

    private static async Task<QuotationDetail> AcceptAsync(HttpClient client, QuotationDetail quote)
    {
        foreach (var action in new[] { "submit", "approve", "mark-sent", "accept" })
            quote = await ReadAsync<QuotationDetail>(client.PostAsJsonAsync($"{Quotes}/{quote.Quotation.Id}/{action}", new OrderVersion(quote.Quotation.Version)));
        return quote;
    }

    private static Task<OrderDetail> FulfillAsync(HttpClient client, OrderDetail order, Guid product, decimal quantity,
        Guid? unitId = null, bool isReturn = false) =>
        ReadAsync<OrderDetail>(client.PostAsJsonAsync($"{Orders}/{order.Order.Id}/fulfill",
            new FulfillmentInput(Guid.NewGuid(), isReturn, [new(product, quantity, unitId)])));

    private static Task<StockDocumentResponse> StockAsync(HttpClient client, Seed s, StockKind kind, StockLineInput line) =>
        ReadAsync<StockDocumentResponse>(client.PostAsJsonAsync(Stocks, new StockDocumentInput(Guid.NewGuid(), kind, s.Warehouse, null,
            kind is StockKind.Adjustment or StockKind.Count ? "Kiểm tra điều chỉnh và kiểm kê theo quy cách" : null, [line])));

    private static Task<StockDocumentResponse> PostAsync(HttpClient client, StockDocumentResponse stock) =>
        ReadAsync<StockDocumentResponse>(client.PostAsJsonAsync($"{Stocks}/{stock.Document.Id}/post", new StockPostInput(stock.Document.Version)));

    private static async Task<StockBalanceRow> BalanceAsync(HttpClient client, Seed s) =>
        Assert.Single((await client.GetFromJsonAsync<Page<StockBalanceRow>>($"{Api}/inventory/balances?productId={s.Product}&warehouseId={s.Warehouse}"))!.Items);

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

using System.Net;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Data.SqlClient;
using System.Data;
using MiniErp.Application;
using MiniErp.Application.Auth;
using MiniErp.Application.Catalog;
using MiniErp.Application.Finance;
using MiniErp.Application.Inventory;
using MiniErp.Application.Orders;
using MiniErp.Domain.Orders;
using MiniErp.Infrastructure.Persistence;

namespace MiniErp.IntegrationTests;

[Collection("SqlServer")]
public sealed class QuotationTests(ErpFixture fixture)
{
    [SqlServerFact]
    public async Task Automatic_prices_freeze_on_unrelated_edits_reprice_changed_quantities_and_reject_unseen_changes()
    {
        using var admin = await fixture.AuthenticatedClientAsync();
        var s = await Setup(admin);
        var input = Input(s) with { Lines = [new(s.Product, 3)] };
        var product = (await admin.GetFromJsonAsync<ProductResponse>($"/api/v1/products/{s.Product}"))!;
        var listInput = new PriceListInput(Guid.NewGuid(), "QTP-" + Guid.NewGuid().ToString("N")[..9], "Giá thỏa thuận", true,
            input.IssueDate, input.ValidUntil, 1, s.Customer, null,
            [new(s.Product, product.UnitId, 1, .8m), new(s.Product, product.UnitId, 5, .6m)], null);
        var list = await Read<PriceListDetail>(await admin.PostAsJsonAsync("/api/v1/pricing/price-lists", listInput));
        var quote = await Read<QuotationDetail>(await admin.PostAsJsonAsync("/api/v1/quotations", input));
        Assert.Equal(.8m, Assert.Single(quote.Lines).UnitPrice);
        Assert.Equal(list.PriceList.Id, quote.Lines[0].PriceListId);
        list = await Read<PriceListDetail>(await admin.PutAsJsonAsync($"/api/v1/pricing/price-lists/{list.PriceList.Id}", listInput with
        { Version = list.PriceList.Version, Code = listInput.Code + "-V2", Rows = [new(s.Product, product.UnitId, 1, .7m), new(s.Product, product.UnitId, 5, .6m)] }));
        await Read<ProductResponse>(await admin.PutAsJsonAsync($"/api/v1/products/{s.Product}", new ProductInput(product.Sku + "-NEW", "Tên sản phẩm mới",
            product.CategoryId, product.UnitId, 1, 2, 0, null, null, true, product.Version)));
        quote = await Read<QuotationDetail>(await admin.PutAsJsonAsync($"/api/v1/quotations/{quote.Quotation.Id}", input with
        { Version = quote.Quotation.Version, Note = "Chỉ sửa ghi chú" }));
        Assert.Equal(.8m, quote.Lines[0].UnitPrice);
        Assert.Equal(listInput.Code.ToUpperInvariant(), quote.Lines[0].PriceListCode);
        Assert.Equal(product.Sku, quote.Lines[0].Sku);
        Assert.Equal(product.Name, quote.Lines[0].ProductName);
        var unseen = input with { RequestId = Guid.NewGuid(), Lines = [new(s.Product, 3, ExpectedUnitPrice: .8m, ExpectedUnitId: product.UnitId)] };
        using var changedPrice = await admin.PostAsJsonAsync("/api/v1/quotations", unseen);
        Assert.Equal(HttpStatusCode.Conflict, changedPrice.StatusCode);
        Assert.Contains("pricing_changed", await changedPrice.Content.ReadAsStringAsync());
        await using (var scope = fixture.Services.CreateAsyncScope())
            Assert.False(await scope.ServiceProvider.GetRequiredService<ErpDbContext>().Quotations.AnyAsync(q => q.RequestId == unseen.RequestId));
        var preview = await Read<QuotationPreview>(await admin.PostAsJsonAsync("/api/v1/quotations/preview",
            new QuotationPreviewInput([new(s.Product, 5)], 0, 0, s.Customer, input.IssueDate, quote.Quotation.Id, quote.Quotation.Version)));
        Assert.Equal(3m, preview.Totals.NetAmount);
        quote = await Read<QuotationDetail>(await admin.PutAsJsonAsync($"/api/v1/quotations/{quote.Quotation.Id}", input with
        { Version = quote.Quotation.Version, Lines = [new(s.Product, 5)] }));
        Assert.Equal(.6m, quote.Lines[0].UnitPrice);
        Assert.Equal(list.PriceList.Code, quote.Lines[0].PriceListCode);
        foreach (var action in new[] { "submit", "approve", "mark-sent", "accept" }) quote = await Transition(admin, quote, action);
        var order = await Read<OrderDetail>(await admin.PostAsJsonAsync($"/api/v1/quotations/{quote.Quotation.Id}/convert", new OrderVersion(quote.Quotation.Version)));
        Assert.Equal(.6m, Assert.Single(order.Lines).ReferencePrice);
        Assert.Equal(list.PriceList.Id, order.Lines[0].PriceListId);
        Assert.Equal(list.PriceList.Code, order.Lines[0].PriceListCode);
        Assert.Equal(3m, order.Order.Total);
        Assert.Equal("Tên sản phẩm mới", order.Lines[0].ProductName); // Quantity change explicitly refreshed the line.
        var latestProduct = (await admin.GetFromJsonAsync<ProductResponse>($"/api/v1/products/{s.Product}"))!;
        var newUnit = await Read<LookupResponse>(await admin.PostAsJsonAsync("/api/v1/units", new LookupInput("GUARD-" + Guid.NewGuid().ToString("N")[..8], "Đơn vị khác", true, null)));
        using var blockedUnit = await admin.PutAsJsonAsync($"/api/v1/products/{s.Product}", new ProductInput(latestProduct.Sku, latestProduct.Name,
            product.CategoryId, newUnit.Id, 1, 2, 0, null, null, true, latestProduct.Version));
        Assert.Equal(HttpStatusCode.Conflict, blockedUnit.StatusCode);
        Assert.Contains("product_unit_in_use", await blockedUnit.Content.ReadAsStringAsync());
    }

    [SqlServerFact]
    public async Task Manual_price_preview_rejects_a_changed_reference_and_winning_source_even_at_the_same_applied_price()
    {
        using var admin = await fixture.AuthenticatedClientAsync();
        var s = await Setup(admin);
        var product = (await admin.GetFromJsonAsync<ProductResponse>($"/api/v1/products/{s.Product}"))!;
        var input = Input(s) with { Lines = [new(s.Product, 3, .7m)] };
        var preview = await Read<QuotationPreview>(await admin.PostAsJsonAsync("/api/v1/quotations/preview",
            new QuotationPreviewInput(input.Lines, 0, 0, s.Customer, input.IssueDate)));
        var listInput = new PriceListInput(Guid.NewGuid(), "CAS-" + Guid.NewGuid().ToString("N")[..8], "Giá mới", true, input.IssueDate,
            null, 1, s.Customer, null, [new(s.Product, product.UnitId, 1, .2m)], null);
        var list = await Read<PriceListDetail>(await admin.PostAsJsonAsync("/api/v1/pricing/price-lists", listInput));
        using var changed = await admin.PostAsJsonAsync("/api/v1/quotations", input with
        { Lines = [new(s.Product, 3, .7m, ExpectedPricingToken: preview.Lines[0].PricingToken)] });
        Assert.Equal(HttpStatusCode.Conflict, changed.StatusCode);
        Assert.Contains("pricing_changed", await changed.Content.ReadAsStringAsync());
        var automatic = input with { Lines = [new(s.Product, 3)] };
        var automaticPreview = await Read<QuotationPreview>(await admin.PostAsJsonAsync("/api/v1/quotations/preview",
            new QuotationPreviewInput(automatic.Lines, 0, 0, s.Customer, input.IssueDate)));
        await Read<PriceListDetail>(await admin.PostAsJsonAsync("/api/v1/pricing/price-lists", listInput with
        { RequestId = Guid.NewGuid(), Code = list.PriceList.Code + "-WIN", Priority = 2 }));
        using var changedSource = await admin.PostAsJsonAsync("/api/v1/quotations", automatic with
        { Lines = [new(s.Product, 3, ExpectedPricingToken: automaticPreview.Lines[0].PricingToken)] });
        Assert.Equal(HttpStatusCode.Conflict, changedSource.StatusCode);
    }

    [SqlServerFact]
    public async Task Concurrent_conversion_and_base_unit_change_cannot_both_succeed()
    {
        using var admin = await fixture.AuthenticatedClientAsync();
        var s = await Setup(admin);
        var quote = await Read<QuotationDetail>(await admin.PostAsJsonAsync("/api/v1/quotations", Input(s)));
        foreach (var action in new[] { "submit", "approve", "mark-sent", "accept" }) quote = await Transition(admin, quote, action);
        var product = (await admin.GetFromJsonAsync<ProductResponse>($"/api/v1/products/{s.Product}"))!;
        var unit = await Read<LookupResponse>(await admin.PostAsJsonAsync("/api/v1/units", new LookupInput("RACE-" + Guid.NewGuid().ToString("N")[..8], "Đơn vị cạnh tranh", true, null)));
        var results = await Task.WhenAll(
            admin.PostAsJsonAsync($"/api/v1/quotations/{quote.Quotation.Id}/convert", new OrderVersion(quote.Quotation.Version)),
            admin.PutAsJsonAsync($"/api/v1/products/{s.Product}", new ProductInput(product.Sku, product.Name, product.CategoryId, unit.Id, 1, 1, 0, null, null, true, product.Version)));
        Assert.Single(results, r => r.IsSuccessStatusCode);
        Assert.Single(results, r => r.StatusCode == HttpStatusCode.Conflict);
        foreach (var response in results) response.Dispose();
    }

    [SqlServerFact]
    public async Task Copy_replays_the_command_after_source_and_catalog_changes_and_reprices_for_every_actor()
    {
        using var admin = await fixture.AuthenticatedClientAsync();
        var s = await Setup(admin);
        var input = Input(s) with { Lines = [new(s.Product, 3, .5m)] };
        var source = await Read<QuotationDetail>(await admin.PostAsJsonAsync("/api/v1/quotations", input));
        var copyInput = new QuotationCopyInput(Guid.NewGuid(), source.Quotation.Version);
        var copy = await Read<QuotationDetail>(await admin.PostAsJsonAsync($"/api/v1/quotations/{source.Quotation.Id}/copy", copyInput));
        Assert.Equal(1m, Assert.Single(copy.Lines).UnitPrice);
        await Read<QuotationDetail>(await admin.PutAsJsonAsync($"/api/v1/quotations/{source.Quotation.Id}", input with
        { Version = source.Quotation.Version, Note = "Nguồn đã thay đổi" }));
        var product = (await admin.GetFromJsonAsync<ProductResponse>($"/api/v1/products/{s.Product}"))!;
        var updated = await Read<ProductResponse>(await admin.PutAsJsonAsync($"/api/v1/products/{s.Product}", new ProductInput(product.Sku, product.Name,
            product.CategoryId, product.UnitId, 1, 2, 0, null, null, true, product.Version)));
        var replay = await Read<QuotationDetail>(await admin.PostAsJsonAsync($"/api/v1/quotations/{source.Quotation.Id}/copy", copyInput));
        Assert.Equal(copy.Quotation.Id, replay.Quotation.Id);
        Assert.Equal(1m, Assert.Single(replay.Lines).UnitPrice);
        foreach (var action in new[] { "submit", "approve", "mark-sent", "accept" }) copy = await Transition(admin, copy, action);
        var unit = await Read<LookupResponse>(await admin.PostAsJsonAsync("/api/v1/units", new LookupInput("QTU-" + Guid.NewGuid().ToString("N")[..9], "Đơn vị mới", true, null)));
        await Read<ProductResponse>(await admin.PutAsJsonAsync($"/api/v1/products/{s.Product}", new ProductInput(product.Sku, product.Name,
            product.CategoryId, unit.Id, 1, 2, 0, null, null, true, updated.Version)));
        using var wrongUnit = await admin.PostAsJsonAsync($"/api/v1/quotations/{copy.Quotation.Id}/convert", new OrderVersion(copy.Quotation.Version));
        Assert.Equal(HttpStatusCode.Conflict, wrongUnit.StatusCode);
        Assert.Contains("quotation_unit_changed", await wrongUnit.Content.ReadAsStringAsync());
        var retained = (await admin.GetFromJsonAsync<QuotationDetail>($"/api/v1/quotations/{copy.Quotation.Id}"))!;
        Assert.Equal(QuotationStatus.Accepted, retained.Quotation.Status);
        Assert.Null(retained.Quotation.SalesOrderId);
    }

    [SqlServerFact]
    public async Task Failed_conversion_rolls_back_order_audit_and_state_then_normal_credit_approval_still_applies()
    {
        using var admin = await fixture.AuthenticatedClientAsync();
        var s = await Setup(admin);
        var input = Input(s) with { DiscountAmount = 2.98m };
        var quote = await Read<QuotationDetail>(await admin.PostAsJsonAsync("/api/v1/quotations", input));
        foreach (var action in new[] { "submit", "approve", "mark-sent", "accept" }) quote = await Transition(admin, quote, action, "Duyệt thử nghiệm");
        await using (var scope = fixture.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ErpDbContext>();
            await db.Database.ExecuteSqlRawAsync("ALTER TABLE orders.Orders WITH NOCHECK ADD CONSTRAINT CK_V3_ConversionFailure CHECK (SourceQuotationId IS NULL)");
            try
            {
                using var failed = await admin.PostAsJsonAsync($"/api/v1/quotations/{quote.Quotation.Id}/convert", new OrderVersion(quote.Quotation.Version));
                Assert.Equal(HttpStatusCode.InternalServerError, failed.StatusCode);
                Assert.False(await db.Orders.AnyAsync(o => o.SourceQuotationId == quote.Quotation.Id));
                var unchanged = (await admin.GetFromJsonAsync<QuotationDetail>($"/api/v1/quotations/{quote.Quotation.Id}"))!;
                Assert.Equal(quote.Quotation.Version, unchanged.Quotation.Version);
                Assert.Equal(QuotationStatus.Accepted, unchanged.Quotation.Status);
                Assert.DoesNotContain(unchanged.History, entry => entry.Action == "convertQuotation");
            }
            finally { await db.Database.ExecuteSqlRawAsync("ALTER TABLE orders.Orders DROP CONSTRAINT CK_V3_ConversionFailure"); }
        }
        var order = await Read<OrderDetail>(await admin.PostAsJsonAsync($"/api/v1/quotations/{quote.Quotation.Id}/convert", new OrderVersion(quote.Quotation.Version)));
        using var edit = await admin.PutAsJsonAsync($"/api/v1/orders/{order.Order.Id}", new OrderEditInput(order.Order.Version, s.Customer, s.Warehouse, "Must remain frozen", null, [new(s.Product, 3, 100)]));
        Assert.Equal(HttpStatusCode.Conflict, edit.StatusCode);
        var customer = (await admin.GetFromJsonAsync<PartnerResponse>($"/api/v1/customers/{s.Customer}"))!;
        await Read<PartnerResponse>(await admin.PutAsJsonAsync($"/api/v1/customers/{s.Customer}", new PartnerInput(customer.Code, customer.Name, null, null, null, null, .01m, 7, true, customer.Version)));
        order = await Read<OrderDetail>(await admin.PostAsJsonAsync($"/api/v1/orders/{order.Order.Id}/submit", new OrderVersion(order.Order.Version)));
        var email = $"quote-manager-{Guid.NewGuid():N}@minierp.example"; var password = Guid.NewGuid().ToString("N") + "Aa7!";
        await Read<UserAccount>(await admin.PostAsJsonAsync("/api/v1/users", new CreateUserRequest(email, "Người duyệt độc lập", password, "Manager")));
        using var manager = await fixture.AuthenticatedClientAsync(email, password);
        using var denied = await manager.PostAsJsonAsync($"/api/v1/orders/{order.Order.Id}/approve", new OrderVersion(order.Order.Version));
        Assert.Equal(HttpStatusCode.Forbidden, denied.StatusCode);
        Assert.Contains("credit_limit_override_required", await denied.Content.ReadAsStringAsync());
        var unchangedOrder = (await admin.GetFromJsonAsync<OrderDetail>($"/api/v1/orders/{order.Order.Id}"))!;
        Assert.Equal(OrderStatus.PendingApproval, unchangedOrder.Order.Status);
        Assert.Equal(0, Assert.Single(unchangedOrder.Lines).ReservedQuantity);
    }

    [SqlServerFact]
    public async Task Conversion_retries_and_competing_requests_create_one_draft_and_keep_discount_cents_through_returns()
    {
        using var admin = await fixture.AuthenticatedClientAsync();
        var s = await Setup(admin);
        var input = Input(s) with { DiscountAmount = 2.99m, PaymentTermsDays = 17 };
        var quote = await Read<QuotationDetail>(await admin.PostAsJsonAsync("/api/v1/quotations", input));
        Assert.Equal(.01m, quote.Quotation.NetAmount);
        var replay = await Read<QuotationDetail>(await admin.PostAsJsonAsync("/api/v1/quotations", input));
        Assert.Equal(quote.Quotation.Id, replay.Quotation.Id);
        using var changed = await admin.PostAsJsonAsync("/api/v1/quotations", input with { Note = "Different payload" });
        Assert.Equal(HttpStatusCode.Conflict, changed.StatusCode);
        foreach (var action in new[] { "submit", "approve", "mark-sent", "accept" }) quote = await Transition(admin, quote, action, "Duyệt chiết khấu kiểm thử");
        var version = new OrderVersion(quote.Quotation.Version);
        var conversions = await Task.WhenAll(Enumerable.Range(0, 2).Select(_ => admin.PostAsJsonAsync($"/api/v1/quotations/{quote.Quotation.Id}/convert", version)));
        var orders = new List<OrderDetail>();
        foreach (var response in conversions) orders.Add(await Read<OrderDetail>(response));
        Assert.Equal(orders[0].Order.Id, orders[1].Order.Id);
        var order = orders[0];
        Assert.Equal(OrderStatus.Draft, order.Order.Status); Assert.Equal(.01m, order.Order.Total);
        Assert.Equal(quote.Quotation.Id, order.SourceQuotationId); Assert.Equal(17, order.PaymentTermsDays);
        Assert.Equal(0, Assert.Single(order.Lines).ReservedQuantity);
        await using (var scope = fixture.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ErpDbContext>();
            Assert.Equal(1, await db.Orders.CountAsync(o => o.SourceQuotationId == quote.Quotation.Id));
            Assert.Equal(0, await db.StockMovements.CountAsync(m => m.ProductId == s.Product));
            Assert.Equal(0, await db.Set<MiniErp.Domain.Finance.FinanceInvoice>().CountAsync(i => i.OrderId == order.Order.Id));
        }
        // Change current catalog terms after conversion. The posted invoice must use the quotation snapshot.
        var customer = (await admin.GetFromJsonAsync<PartnerResponse>($"/api/v1/customers/{s.Customer}"))!;
        await Read<PartnerResponse>(await admin.PutAsJsonAsync($"/api/v1/customers/{s.Customer}", new PartnerInput(customer.Code, customer.Name,
            null, null, null, null, 0, 30, true, customer.Version)));
        var receipt = await Read<StockDocumentResponse>(await admin.PostAsJsonAsync("/api/v1/inventory/documents",
            new StockDocumentInput(Guid.NewGuid(), MiniErp.Domain.Inventory.StockKind.Receipt, s.Warehouse, null, null, [new(s.Product, 3, 1)])));
        await Read<StockDocumentResponse>(await admin.PostAsJsonAsync($"/api/v1/inventory/documents/{receipt.Document.Id}/post", new StockPostInput(receipt.Document.Version)));
        foreach (var action in new[] { "submit", "approve" })
            order = await Read<OrderDetail>(await admin.PostAsJsonAsync($"/api/v1/orders/{order.Order.Id}/{action}", new OrderVersion(order.Order.Version)));
        for (var i = 0; i < 3; i++)
        {
            order = await Fulfill(admin, order, s.Product, false);
            var exposure = (await admin.GetFromJsonAsync<CreditExposure>($"/api/v1/orders/{order.Order.Id}/credit-exposure"))!;
            Assert.Equal(.01m, exposure.Used);
            Assert.Equal(.01m, exposure.Outstanding + exposure.Unbilled);
        }
        Assert.Equal(.01m, order.Fulfillments.Sum(f => f.Amount));
        var invoices = (await admin.GetFromJsonAsync<Page<InvoiceRow>>($"/api/v1/finance/invoices?partnerId={s.Customer}"))!;
        Assert.All(invoices.Items, invoice => Assert.Equal(17, (invoice.DueAtUtc - invoice.IssuedAtUtc).Days));
        var method = await Read<LookupResponse>(await admin.PostAsJsonAsync("/api/v1/payment-methods",
            new LookupInput("QTPAY-" + Guid.NewGuid().ToString("N")[..8], "Thanh toán kiểm thử báo giá", true, null)));
        var debit = Assert.Single(invoices.Items, invoice => invoice.Amount > 0);
        var paid = await Read<PaymentRow>(await admin.PostAsJsonAsync("/api/v1/finance/payments", new PaymentInput(Guid.NewGuid(),
            s.Customer, MiniErp.Domain.Finance.FinanceDirection.Receivable, false, method.Id, .01m, null, [new(debit.Id, .01m)])));
        for (var i = 0; i < 3; i++) order = await Fulfill(admin, order, s.Product, true);
        Assert.Equal(0, order.Fulfillments.Sum(f => f.IsReturn ? -f.Amount : f.Amount));
        var credits = (await admin.GetFromJsonAsync<Page<InvoiceRow>>($"/api/v1/finance/invoices?partnerId={s.Customer}"))!;
        var credit = Assert.Single(credits.Items, invoice => invoice.IsCredit && invoice.Amount > 0);
        var refundInput = new PaymentInput(Guid.NewGuid(), s.Customer, MiniErp.Domain.Finance.FinanceDirection.Receivable,
            true, method.Id, .01m, null, [new(credit.Id, .01m)]);
        var refunded = await Read<PaymentRow>(await admin.PostAsJsonAsync("/api/v1/finance/payments", refundInput));
        var refundReplay = await Read<PaymentRow>(await admin.PostAsJsonAsync("/api/v1/finance/payments", refundInput));
        Assert.Equal(refunded.Id, refundReplay.Id);
        foreach (var payment in new[] { refunded, paid })
            await Read<PaymentRow>(await admin.PostAsJsonAsync($"/api/v1/finance/payments/{payment.Id}/reverse",
                new PaymentReversalInput(Guid.NewGuid(), "Kiểm tra sửa thu hoàn sau chiết khấu")));
        var reconciliation = (await admin.GetFromJsonAsync<ReconciliationRow[]>("/api/v1/finance/reconciliation"))!;
        Assert.All(reconciliation, row => Assert.Equal(0m, row.Difference));
        var copied = await Read<QuotationDetail>(await admin.PostAsJsonAsync($"/api/v1/quotations/{quote.Quotation.Id}/copy", new QuotationCopyInput(Guid.NewGuid(),
            (await admin.GetFromJsonAsync<QuotationDetail>($"/api/v1/quotations/{quote.Quotation.Id}"))!.Quotation.Version)));
        Assert.Equal(QuotationStatus.Draft, copied.Quotation.Status);
        Assert.Null(copied.Quotation.SalesOrderId);
    }

    [SqlServerFact]
    public async Task Invalid_transition_stale_edit_expiry_and_price_permissions_are_enforced()
    {
        using var admin = await fixture.AuthenticatedClientAsync();
        var s = await Setup(admin);
        var input = Input(s);
        var quote = await Read<QuotationDetail>(await admin.PostAsJsonAsync("/api/v1/quotations", input));
        using var early = await admin.PostAsJsonAsync($"/api/v1/quotations/{quote.Quotation.Id}/convert", new OrderVersion(quote.Quotation.Version));
        Assert.Equal(HttpStatusCode.Conflict, early.StatusCode);
        var edited = await Read<QuotationDetail>(await admin.PutAsJsonAsync($"/api/v1/quotations/{quote.Quotation.Id}", input with { Version = quote.Quotation.Version, Note = "Edited" }));
        using var stale = await admin.PutAsJsonAsync($"/api/v1/quotations/{quote.Quotation.Id}", input with { Version = quote.Quotation.Version, Note = "Stale" });
        Assert.Equal(HttpStatusCode.Conflict, stale.StatusCode);
        var past = await Read<QuotationDetail>(await admin.PostAsJsonAsync("/api/v1/quotations", input with { RequestId = Guid.NewGuid(),
            IssueDate = input.IssueDate.AddDays(-10), ValidUntil = input.IssueDate.AddDays(-1) }));
        using var expired = await admin.PostAsJsonAsync($"/api/v1/quotations/{past.Quotation.Id}/submit", new OrderVersion(past.Quotation.Version));
        Assert.Equal(HttpStatusCode.Conflict, expired.StatusCode);
        var email = $"quote-seller-{Guid.NewGuid():N}@minierp.example"; var password = Guid.NewGuid().ToString("N") + "Aa7!";
        await Read<UserAccount>(await admin.PostAsJsonAsync("/api/v1/users", new CreateUserRequest(email, "Nhân viên báo giá", password, "Sales Staff")));
        using var seller = await fixture.AuthenticatedClientAsync(email, password);
        using var forbidden = await seller.PostAsJsonAsync("/api/v1/quotations", input with { RequestId = Guid.NewGuid(), Lines = [new(s.Product, 3, 2)] });
        Assert.Equal(HttpStatusCode.Forbidden, forbidden.StatusCode);
        var own = await Read<QuotationDetail>(await seller.PostAsJsonAsync("/api/v1/quotations", input with { RequestId = Guid.NewGuid() }));
        own = await Transition(seller, own, "submit");
        using var denied = await seller.PostAsJsonAsync($"/api/v1/quotations/{own.Quotation.Id}/approve", new OrderVersion(own.Quotation.Version));
        Assert.Equal(HttpStatusCode.Forbidden, denied.StatusCode);
        Assert.Equal("Edited", edited.Note);
    }

    [SqlServerFact]
    public async Task Sql_cumulative_pricing_matches_exact_domain_rounding_at_boundary_quantities()
    {
        await using var scope = fixture.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ErpDbContext>();
        foreach (var (net, ordered, quantity) in new[] { (.01m, 3m, 1m), (.01m, 3m, 2m),
            (999_999_999_998.99m, 999_999_999_999m, 123_456_789.1234m), (1m, 20000.0001m, 100.0000m), (0m, 1m, 1m) })
        {
            var result = await db.Database.SqlQueryRaw<decimal>("SELECT orders.PriceAtQuantity(@net,@ordered,@quantity) AS [Value]",
                new SqlParameter("@net", SqlDbType.Decimal) { Precision = 19, Scale = 2, Value = net },
                new SqlParameter("@ordered", SqlDbType.Decimal) { Precision = 19, Scale = 4, Value = ordered },
                new SqlParameter("@quantity", SqlDbType.Decimal) { Precision = 19, Scale = 4, Value = quantity }).SingleAsync();
            var expected = CommercialPricing.Cumulative(net, ordered, quantity);
            Assert.True(expected == result, $"net={net}, ordered={ordered}, quantity={quantity}, domain={expected}, SQL={result}");
        }
    }

    private sealed record SetupData(Guid Product, Guid Customer, Guid Warehouse);
    private static QuotationInput Input(SetupData s)
    {
        var today = DateOnly.FromDateTime(DateTime.UtcNow.AddHours(7));
        return new(Guid.NewGuid(), s.Customer, s.Warehouse, today, today.AddDays(30), "Địa chỉ đã chốt", 7, "Báo giá kiểm thử", "Điều kiện nội bộ", 0, 0, [new(s.Product, 3, 1)]);
    }
    private static async Task<SetupData> Setup(HttpClient client)
    {
        var code = "QT-" + Guid.NewGuid().ToString("N")[..9];
        async Task<LookupResponse> Lookup(string resource) => await Read<LookupResponse>(await client.PostAsJsonAsync("/api/v1/" + resource, new LookupInput(code, code, true, null)));
        var category = await Lookup("categories"); var unit = await Lookup("units"); var warehouse = await Lookup("warehouses");
        var product = await Read<ProductResponse>(await client.PostAsJsonAsync("/api/v1/products", new ProductInput(code, code, category.Id, unit.Id, 1, 1, 0, null, null, true, null)));
        var partner = await Read<PartnerResponse>(await client.PostAsJsonAsync("/api/v1/customers", new PartnerInput(code, code, null, null, null, null, 0, 7, true, null)));
        return new(product.Id, partner.Id, warehouse.Id);
    }
    private static async Task<QuotationDetail> Transition(HttpClient client, QuotationDetail quote, string action, string? reason = null) =>
        await Read<QuotationDetail>(await client.PostAsJsonAsync($"/api/v1/quotations/{quote.Quotation.Id}/{action}", new OrderVersion(quote.Quotation.Version, reason)));
    private static async Task<OrderDetail> Fulfill(HttpClient client, OrderDetail order, Guid product, bool returns) =>
        await Read<OrderDetail>(await client.PostAsJsonAsync($"/api/v1/orders/{order.Order.Id}/fulfill", new FulfillmentInput(Guid.NewGuid(), returns, [new(product, 1)])));
    private static async Task<T> Read<T>(HttpResponseMessage response)
    {
        using (response) { Assert.True(response.IsSuccessStatusCode, $"{response.StatusCode}: {await response.Content.ReadAsStringAsync()}"); return (await response.Content.ReadFromJsonAsync<T>())!; }
    }
}

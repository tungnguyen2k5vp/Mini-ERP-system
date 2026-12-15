using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using MiniErp.Application;
using MiniErp.Application.Auth;
using MiniErp.Application.Catalog;
using MiniErp.Application.Mes;
using MiniErp.Application.Reporting;
using MiniErp.Domain.Mes;
using MiniErp.Infrastructure.Persistence;

namespace MiniErp.IntegrationTests;

[Collection("SqlServer")]
public sealed class MesTests(ErpFixture fixture)
{
    private const string Root = "/api/v1/mes";
    private const string Orders = Root + "/orders";
    private const string Header = "eventId,serial,stationCode,outcome,occurredAtUtc,note\r\n";

    [SqlServerFact]
    public async Task Replays_keep_the_original_event_across_transport_and_order_completion()
    {
        using var admin = await fixture.AuthenticatedClientAsync();
        var order = await ReleasedAsync(admin);
        var serial = Assert.Single(order.Serials.Items).Serial;
        var path = $"{Orders}/{order.Order.Id}/events";
        var input = Event(" " + serial.ToLowerInvariant(), "assembly-01", MesOutcome.Pass) with { Note = " a, \"b\"\r\nc " };
        var first = await PostAsync<MesEventResult>(admin, path, input);
        Assert.False(first.Duplicate);
        var fileRow = $"{input.EventId},{serial},ASSEMBLY-01,PASS,,\"a, \"\"b\"\"\r\nc\"\r\n";
        var csv = await ReadAsync<MesBatchResult>(await CsvAsync(admin, path, Encoding.UTF8.GetBytes("\uFEFF" + Header + fileRow + fileRow)));
        Assert.Equal((0, 2), (csv.Created, csv.Duplicates));
        Assert.All(csv.Results, row => { Assert.True(row.Duplicate); Assert.Equal(first.Event, row.Event); });
        using var other = await LoginAsync(admin, "Production Operator");
        await ExpectAsync(HttpStatusCode.Conflict, other.PostAsJsonAsync(path, input));
        await ExpectAsync(HttpStatusCode.Conflict, admin.PostAsJsonAsync(path, input with { Note = "different" }));
        await ExpectAsync(HttpStatusCode.Conflict, admin.PostAsJsonAsync(path, input with { EventId = Guid.NewGuid() }));
        var qaFail = await PostAsync<MesEventResult>(admin, path, Event(serial, "INSPECTION-01", MesOutcome.Fail));
        Assert.Equal((1, 2), (qaFail.Event.Attempt, qaFail.Event.Sequence));
        var waiting = (await admin.GetFromJsonAsync<MesOrderDetail>($"{Orders}/{order.Order.Id}"))!;
        Assert.Equal(1, waiting.Order.FailedQuantity);
        Assert.Equal(MesStage.Inspection, Assert.Single(waiting.Serials.Items).Stage);
        await ExpectAsync(HttpStatusCode.Conflict, admin.PostAsJsonAsync($"{Orders}/{order.Order.Id}/cancel", new MesOrderCommand(waiting.Order.Version, "stop")));
        var qaPass = await PostAsync<MesEventResult>(admin, path, Event(serial, "INSPECTION-01"));
        Assert.Equal((2, 3), (qaPass.Event.Attempt, qaPass.Event.Sequence));
        await PostAsync<MesEventResult>(admin, path, Event(serial, "PACKAGING-01"));
        var completed = (await admin.GetFromJsonAsync<MesOrderDetail>($"{Orders}/{order.Order.Id}"))!;
        Assert.Equal((MesOrderStatus.Completed, 1, 0), (completed.Order.Status, completed.Order.CompletedQuantity, completed.Order.FailedQuantity));
        Assert.Equal(4, Assert.Single(completed.Serials.Items).Sequence);
        var replay = await PostAsync<MesEventResult>(admin, path, input);
        Assert.True(replay.Duplicate);
        Assert.Equal(first.Event, replay.Event);
        Assert.Equal(first.Event, await admin.GetFromJsonAsync<MesEventRow>($"{Root}/events/{input.EventId}"));
        var audit = (await admin.GetFromJsonAsync<Page<AuditRow>>($"/api/v1/audit?entity=MesEvent&search={input.EventId:D}"))!;
        Assert.Equal($"/san-xuat/serial/{first.Event.SerialId:D}", Assert.Single(audit.Items).SourceHref, ignoreCase: true);
    }

    [SqlServerFact]
    public async Task Atomic_csv_rolls_back_route_errors_and_requires_every_station_grant()
    {
        using var admin = await fixture.AuthenticatedClientAsync();
        var order = await ReleasedAsync(admin);
        var serial = Assert.Single(order.Serials.Items).Serial;
        var path = $"{Orders}/{order.Order.Id}/events";
        var assembly = Event(serial, "ASSEMBLY-01");
        var inspection = Event(serial, "INSPECTION-01");
        var package = Event(serial, "PACKAGING-01");
        using var worker = await LoginAsync(admin, "Production Operator");
        using var inspector = await LoginAsync(admin, "Quality Inspector");
        await ExpectAsync(HttpStatusCode.Conflict, CsvAsync(admin, path, Csv(assembly, package)));
        var multilineRow = $"{assembly.EventId},{serial},ASSEMBLY-01,PASS,,\"first\r\nline\"\r\n";
        foreach (var (user, station, status) in new[]
        {
            (admin, "UNKNOWN", HttpStatusCode.BadRequest),
            (worker, inspection.StationCode, HttpStatusCode.Forbidden)
        })
        {
            var file = Encoding.UTF8.GetBytes(Header + multilineRow + $"{inspection.EventId},{serial},{station},PASS,,\r\n");
            using var invalidStation = await CsvAsync(user, path, file);
            Assert.Equal(status, invalidStation.StatusCode);
            var detail = (await invalidStation.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("detail").GetString();
            Assert.Contains("Dòng 4", detail);
            Assert.Contains("stationCode", detail);
        }
        await ExpectAsync(HttpStatusCode.Forbidden, inspector.PostAsJsonAsync(path, assembly));
        await ExpectAsync(HttpStatusCode.NotFound, admin.GetAsync($"{Root}/events/{assembly.EventId}"));
        var after = (await admin.GetFromJsonAsync<MesOrderDetail>($"{Orders}/{order.Order.Id}"))!;
        Assert.Equal((0, false), (Assert.Single(after.Serials.Items).Sequence, after.Order.HasEvents));
        await using (var scope = fixture.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ErpDbContext>();
            var keys = new[] { assembly.EventId.ToString("D"), package.EventId.ToString("D"), inspection.EventId.ToString("D") };
            Assert.False(await db.AuditEntries.AnyAsync(x => x.Entity == "MesEvent" && keys.Contains(x.EntityId)));
        }
        await PostAsync<MesEventResult>(worker, path, assembly);
        await ExpectAsync(HttpStatusCode.Forbidden, worker.PostAsJsonAsync(path, inspection));
        await PostAsync<MesEventResult>(inspector, path, inspection);
        await ExpectAsync(HttpStatusCode.Forbidden, worker.PostAsJsonAsync(path, inspection));
        await ExpectAsync(HttpStatusCode.Forbidden, inspector.PostAsJsonAsync(path, package));
        using var viewer = await LoginAsync(admin, "Viewer");
        await ExpectAsync(HttpStatusCode.Forbidden, viewer.GetAsync($"{Orders}/{order.Order.Id}"));
        await ExpectAsync(HttpStatusCode.Forbidden, worker.GetAsync($"{Root}/quality?orderId={order.Order.Id}"));
    }

    [SqlServerFact]
    public async Task Csv_enforces_strict_encoding_and_limits_before_writing()
    {
        using var admin = await fixture.AuthenticatedClientAsync();
        var order = await ReleasedAsync(admin);
        var serial = Assert.Single(order.Serials.Items).Serial;
        var path = $"{Orders}/{order.Order.Id}/events";
        var first = Event(serial, "ASSEMBLY-01");
        var row = $"{first.EventId},{serial},ASSEMBLY-01,PASS,,\r\n";
        await ExpectAsync(HttpStatusCode.RequestEntityTooLarge, CsvAsync(admin, path, new byte[1_048_577]));
        using (var oversizedJson = new StringContent(new string(' ', 1_048_577), Encoding.UTF8, "application/json"))
            await ExpectAsync(HttpStatusCode.RequestEntityTooLarge, admin.PostAsync(Orders, oversizedJson));
        byte[] invalid = [.. Encoding.UTF8.GetBytes(Header + row + $"{Guid.NewGuid()},{serial},INSPECTION-01,PASS,,"), 0xc3, 0x28];
        await ExpectAsync(HttpStatusCode.BadRequest, CsvAsync(admin, path, invalid));
        await ExpectAsync(HttpStatusCode.BadRequest, CsvAsync(admin, path, Encoding.UTF8.GetBytes(Header + string.Concat(Enumerable.Repeat(row, 501)))));
        await ExpectAsync(HttpStatusCode.NotFound, admin.GetAsync($"{Root}/events/{first.EventId}"));
        var full = await ReadAsync<MesBatchResult>(await CsvAsync(admin, path, Encoding.UTF8.GetBytes(Header + string.Concat(Enumerable.Repeat(row, 500)))));
        Assert.Equal((1, 499, 500), (full.Created, full.Duplicates, full.Results.Length));
        Assert.False(full.Results[0].Duplicate);
        Assert.All(full.Results.Skip(1), x => Assert.True(x.Duplicate));
    }

    [SqlServerFact]
    public async Task Concurrent_single_and_reversed_batches_apply_each_uuid_once_in_file_order()
    {
        using var admin = await fixture.AuthenticatedClientAsync();
        var order = await ReleasedAsync(admin, 3);
        var path = $"{Orders}/{order.Order.Id}/events";
        var events = order.Serials.Items.Select(x => Event(x.Serial, "ASSEMBLY-01")).ToArray();
        var pair = await Task.WhenAll(PostAsync<MesEventResult>(admin, path, events[0]), PostAsync<MesEventResult>(admin, path, events[0]));
        Assert.Single(pair, x => x.Duplicate);
        Assert.Equal(pair[0].Event, pair[1].Event);
        var batches = await Task.WhenAll(
            PostAsync<MesBatchResult>(admin, path + "/batch", new MesBatchInput([events[1], events[2]])),
            PostAsync<MesBatchResult>(admin, path + "/batch", new MesBatchInput([events[2], events[1]])));
        Assert.Equal(new[] { 0, 2 }, batches.Select(x => x.Created).OrderBy(x => x));
        Assert.Equal(new[] { events[1].EventId, events[2].EventId }, batches[0].Results.Select(x => x.Event.EventId));
        Assert.Equal(new[] { events[2].EventId, events[1].EventId }, batches[1].Results.Select(x => x.Event.EventId));
        var after = (await admin.GetFromJsonAsync<MesOrderDetail>($"{Orders}/{order.Order.Id}"))!;
        Assert.All(after.Serials.Items, x => Assert.Equal((MesStage.Inspection, 1), (x.Stage, x.Sequence)));
    }

    [SqlServerFact]
    public async Task One_global_uuid_cannot_be_claimed_by_two_orders()
    {
        using var admin = await fixture.AuthenticatedClientAsync();
        var first = await ReleasedAsync(admin);
        var second = await ReleasedAsync(admin);
        var id = Guid.NewGuid();
        var orders = new[] { first, second };
        var replies = await Task.WhenAll(orders.Select(o => admin.PostAsJsonAsync($"{Orders}/{o.Order.Id}/events",
            MesTests.Event(Assert.Single(o.Serials.Items).Serial, "ASSEMBLY-01") with { EventId = id })));
        using var loser = Assert.Single(replies, x => x.StatusCode == HttpStatusCode.Conflict);
        var winner = await ReadAsync<MesEventResult>(Assert.Single(replies, x => x.IsSuccessStatusCode));
        Assert.False(winner.Duplicate);
        Assert.Equal(id, winner.Event.EventId);
        var otherOrder = Assert.Single(orders, x => x.Order.Id != winner.Event.OrderId);
        var untouched = (await admin.GetFromJsonAsync<MesOrderDetail>($"{Orders}/{otherOrder.Order.Id}"))!;
        Assert.False(untouched.Order.HasEvents);
        Assert.Equal(0, Assert.Single(untouched.Serials.Items).Sequence);
    }

    [SqlServerFact]
    public async Task First_station_result_and_cancellation_cannot_both_commit()
    {
        using var admin = await fixture.AuthenticatedClientAsync();
        var order = await ReleasedAsync(admin);
        var path = $"{Orders}/{order.Order.Id}";
        var attempt = Event(Assert.Single(order.Serials.Items).Serial, "ASSEMBLY-01");
        var results = await Task.WhenAll(admin.PostAsJsonAsync(path + "/events", attempt),
            admin.PostAsJsonAsync(path + "/cancel", new MesOrderCommand(order.Order.Version, "stop")));
        using var winner = Assert.Single(results, x => x.IsSuccessStatusCode);
        using var loser = Assert.Single(results, x => x.StatusCode == HttpStatusCode.Conflict);
        var after = (await admin.GetFromJsonAsync<MesOrderDetail>(path))!;
        if (after.Order.Status == MesOrderStatus.Cancelled)
        {
            Assert.False(after.Order.HasEvents);
            await ExpectAsync(HttpStatusCode.NotFound, admin.GetAsync($"{Root}/events/{attempt.EventId}"));
        }
        else
        {
            Assert.Equal(MesOrderStatus.Released, after.Order.Status);
            Assert.True(after.Order.HasEvents);
            Assert.Equal(1, Assert.Single(after.Serials.Items).Sequence);
        }
    }

    [SqlServerFact]
    public async Task Concurrent_serial_reservations_preserve_one_owner_and_order_snapshot()
    {
        using var admin = await fixture.AuthenticatedClientAsync();
        var product = await ProductAsync(admin);
        var serial = "000-" + Guid.NewGuid().ToString("N");
        var inputs = new[] { new MesOrderInput(Guid.NewGuid(), product.Id, [serial]), new MesOrderInput(Guid.NewGuid(), product.Id, [serial.ToUpperInvariant()]) };
        var replies = await Task.WhenAll(inputs.Select(input => admin.PostAsJsonAsync(Orders, input)));
        using var conflict = Assert.Single(replies, x => x.StatusCode == HttpStatusCode.Conflict);
        var winner = Array.FindIndex(replies, x => x.IsSuccessStatusCode);
        Assert.InRange(winner, 0, 1);
        var order = await ReadAsync<MesOrderDetail>(replies[winner]);
        var replay = await PostAsync<MesOrderDetail>(admin, Orders, inputs[winner] with { Serials = [" " + serial.ToUpperInvariant()] });
        Assert.Equal(order.Order.Id, replay.Order.Id);
        Assert.Equal(serial.ToUpperInvariant(), Assert.Single(replay.Serials.Items).Serial);
        using var planner = await LoginAsync(admin, "Production Planner");
        await ExpectAsync(HttpStatusCode.Conflict, planner.PostAsJsonAsync(Orders, inputs[winner]));
        await ReadAsync<ProductResponse>(await admin.PutAsJsonAsync($"/api/v1/products/{product.Id}",
            new ProductInput(product.Sku, "Renamed MES product", product.CategoryId, product.UnitId, product.PurchasePrice!.Value,
                product.SalePrice, product.MinimumStock, product.Description, product.ImageUrl, product.IsActive, product.Version)));
        var snapshot = (await admin.GetFromJsonAsync<MesOrderDetail>($"{Orders}/{order.Order.Id}"))!;
        Assert.Equal(product.Name, snapshot.Order.ProductName);
        Assert.Equal(product.Sku, snapshot.Order.Sku);
    }

    [SqlServerFact]
    public async Task Cancellation_checks_rowversion_and_masks_audit_values_for_audit_only_reader()
    {
        using var admin = await fixture.AuthenticatedClientAsync();
        var draft = await DraftAsync(admin, 1);
        var path = $"{Orders}/{draft.Order.Id}";
        var wrong = draft.Order.Version.ToArray();
        wrong[0] ^= 1;
        await ExpectAsync(HttpStatusCode.Conflict, admin.PostAsJsonAsync(path + "/release", new MesOrderCommand(wrong)));
        var released = await PostAsync<MesOrderDetail>(admin, path + "/release", new MesOrderCommand(draft.Order.Version));
        const string reason = "private manufacturing decision";
        await ExpectAsync(HttpStatusCode.Conflict, admin.PostAsJsonAsync(path + "/cancel", new MesOrderCommand(draft.Order.Version, reason)));
        var cancelled = await PostAsync<MesOrderDetail>(admin, path + "/cancel", new MesOrderCommand(released.Order.Version, reason));
        Assert.Equal(MesOrderStatus.Cancelled, cancelled.Order.Status);
        var auditPath = $"/api/v1/audit?entity=MesOrder&search={draft.Order.Id}&pageSize=100";
        var visible = (await admin.GetFromJsonAsync<Page<AuditRow>>(auditPath))!;
        var entry = Assert.Single(visible.Items, x => x.EntityId == draft.Order.Id.ToString() && x.Reason == reason);
        Assert.NotNull(entry.SourceHref);
        var viewer = Assert.Single((await admin.GetFromJsonAsync<RoleAccess[]>("/api/v1/roles"))!, x => x.Name == "Viewer");
        var updated = await ReadAsync<RoleAccess>(await admin.PutAsJsonAsync("/api/v1/roles/Viewer",
            new UpdateRoleRequest([.. viewer.Permissions, Permissions.ViewAudit], viewer.Version)));
        try
        {
            using var auditor = await LoginAsync(admin, "Viewer");
            var page = (await auditor.GetFromJsonAsync<Page<AuditRow>>(auditPath))!;
            var hidden = Assert.Single(page.Items, x => x.Id == entry.Id);
            Assert.Null(hidden.Reason);
            Assert.Null(hidden.Before);
            Assert.Null(hidden.After);
            Assert.Null(hidden.SourceHref);
            Assert.Equal("[]", hidden.ChangedFields);
        }
        finally
        {
            await ReadAsync<RoleAccess>(await admin.PutAsJsonAsync("/api/v1/roles/Viewer", new UpdateRoleRequest(viewer.Permissions, updated.Version)));
        }
    }

    private async Task<HttpClient> LoginAsync(HttpClient admin, string role)
    {
        var email = $"mes-{Guid.NewGuid():N}@minierp.example";
        var password = Guid.NewGuid().ToString("N") + "Aa7!";
        await PostAsync<UserAccount>(admin, "/api/v1/users", new CreateUserRequest(email, role, password, role));
        return await fixture.AuthenticatedClientAsync(email, password);
    }

    private static async Task<MesOrderDetail> DraftAsync(HttpClient admin, int count)
    {
        var product = await ProductAsync(admin);
        var serials = Enumerable.Range(1, count).Select(i => $"000-{product.Sku}-{i}").ToArray();
        return await PostAsync<MesOrderDetail>(admin, Orders, new MesOrderInput(Guid.NewGuid(), product.Id, serials));
    }

    private static async Task<MesOrderDetail> ReleasedAsync(HttpClient admin, int count = 1)
    {
        var draft = await DraftAsync(admin, count);
        return await PostAsync<MesOrderDetail>(admin, $"{Orders}/{draft.Order.Id}/release", new MesOrderCommand(draft.Order.Version));
    }

    internal static async Task<ProductResponse> ProductAsync(HttpClient admin)
    {
        var code = "MES-" + Guid.NewGuid().ToString("N")[..12];
        var lookup = new LookupInput(code, code, true, null);
        var category = await PostAsync<LookupResponse>(admin, "/api/v1/categories", lookup);
        var unit = await PostAsync<LookupResponse>(admin, "/api/v1/units", lookup);
        return await PostAsync<ProductResponse>(admin, "/api/v1/products",
            new ProductInput(code, code, category.Id, unit.Id, 10, 20, 0, null, null, true, null));
    }

    internal static MesEventInput Event(string serial, string station, MesOutcome outcome = MesOutcome.Pass) =>
        new(Guid.NewGuid(), serial, station, outcome);

    private static byte[] Csv(params MesEventInput[] events) => Encoding.UTF8.GetBytes(Header + string.Concat(
        events.Select(e => $"{e.EventId},{e.Serial},{e.StationCode},{e.Outcome.ToString().ToUpperInvariant()},,\r\n")));

    private static async Task<HttpResponseMessage> CsvAsync(HttpClient admin, string path, byte[] bytes)
    {
        using var content = new ByteArrayContent(bytes);
        content.Headers.ContentType = new MediaTypeHeaderValue("text/csv");
        return await admin.PostAsync(path + "/csv", content);
    }

    internal static async Task<T> PostAsync<T>(HttpClient admin, string path, object input) =>
        await ReadAsync<T>(await admin.PostAsJsonAsync(path, input));

    private static async Task<T> ReadAsync<T>(HttpResponseMessage response)
    {
        using (response)
        {
            Assert.True(response.IsSuccessStatusCode, $"{response.StatusCode}: {await response.Content.ReadAsStringAsync()}");
            return (await response.Content.ReadFromJsonAsync<T>())!;
        }
    }

    private static async Task ExpectAsync(HttpStatusCode status, Task<HttpResponseMessage> request)
    {
        using var response = await request;
        Assert.True(status == response.StatusCode, $"{response.StatusCode}: {await response.Content.ReadAsStringAsync()}");
    }
}

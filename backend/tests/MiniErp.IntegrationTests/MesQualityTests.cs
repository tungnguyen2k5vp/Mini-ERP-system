using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using MiniErp.Application;
using MiniErp.Application.Mes;
using MiniErp.Domain.Mes;
using MiniErp.Infrastructure.Mes;
using MiniErp.Infrastructure.Persistence;

namespace MiniErp.IntegrationTests;

[Collection("SqlServer")]
public sealed class MesQualityTests(ErpFixture fixture)
{
    private static readonly CancellationToken Ct = CancellationToken.None;
    private static readonly DateOnly Day = new(2026, 10, 15);
    private static readonly DateTimeOffset Start = new(2026, 10, 15, 16, 55, 0, TimeSpan.Zero);

    [SqlServerFact]
    public async Task Ten_serials_keep_first_pass_yield_separate_from_retest_pass_rate()
    {
        using var admin = await fixture.AuthenticatedClientAsync();
        var product = await MesTests.ProductAsync(admin);
        await using var scope = fixture.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ErpDbContext>();
        var actor = await ActorAsync(db);
        var clock = new ManualClock(Start);
        var service = new MesService(db, clock);
        var report = new MesReport(db, clock);
        var serials = Enumerable.Range(1, 10).Select(i => $"{product.Sku}-{i:D2}").ToArray();
        var order = await ReleasedAsync(service, product.Id, serials, actor);
        var events = new List<MesEventInput>();
        for (var i = 0; i < 9; i++)
        {
            events.Add(MesTests.Event(serials[i], "ASSEMBLY-01"));
            if (i == 8) continue;
            events.Add(MesTests.Event(serials[i], "INSPECTION-01", i < 6 ? MesOutcome.Pass : MesOutcome.Fail));
            if (i == 7) continue;
            if (i == 6) events.Add(MesTests.Event(serials[i], "INSPECTION-01"));
            events.Add(MesTests.Event(serials[i], "PACKAGING-01"));
        }
        var applied = await service.RecordAsync(order.Order.Id, events.ToArray(), actor, "api", Ct);
        Assert.Equal(25, applied.Created);
        clock.Now = Start.AddMinutes(1);
        var filter = new MesReportFilter(Day, Day, order.Order.Id, product.Id);
        var result = await report.RunAsync(filter, Ct);
        Assert.Equal((10, 7, 3), (result.ReleasedSerials, result.CompletedSerials, result.WipSerials));
        var assembly = Assert.Single(result.Wip, x => x.Stage == MesStage.Assembly);
        var inspection = Assert.Single(result.Wip, x => x.Stage == MesStage.Inspection);
        Assert.Equal((1, 0), (assembly.WaitingCount, assembly.FailedCount));
        Assert.Equal((2, 1), (inspection.WaitingCount, inspection.FailedCount));
        var qa = Assert.Single(result.Stages, x => x.Stage == MesStage.Inspection);
        Assert.Equal((8, 6, 9, 7, 2, 1), (qa.FirstAttemptCount, qa.FirstPassCount, qa.AttemptCount, qa.PassCount, qa.FailCount, qa.RetestCount));
        Assert.Equal(75m, qa.FirstPassYield);
        Assert.Equal(77.7778m, decimal.Round(qa.PassRate!.Value, 4));
        var second = Assert.Single(result.Attempts, x => x.Stage == MesStage.Inspection && x.Attempt == 2);
        Assert.Equal((1, 0, 1), (second.PassCount, second.FailCount, second.Total));
        var source = await report.EventsAsync(filter with { Stage = MesStage.Inspection, Attempt = 2, Serial = serials[6] }, Ct);
        var retest = Assert.Single(source.Items);
        Assert.Equal((serials[6], 2, MesOutcome.Pass), (retest.Serial, retest.Attempt, retest.Outcome));
        var noProduct = await report.RunAsync(filter with { ProductId = Guid.NewGuid() }, Ct);
        Assert.Equal((0, 0), (noProduct.ReleasedSerials, noProduct.WipSerials));
        Assert.All(noProduct.Stages, stage => { Assert.Null(stage.PassRate); Assert.Null(stage.FirstPassYield); });
    }

    [SqlServerFact]
    public async Task A_prior_day_failure_stays_in_its_original_cohort_after_a_midnight_retest_and_completion()
    {
        using var admin = await fixture.AuthenticatedClientAsync();
        var product = await MesTests.ProductAsync(admin);
        await using var scope = fixture.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ErpDbContext>();
        var actor = await ActorAsync(db);
        var clock = new ManualClock(Start);
        var service = new MesService(db, clock);
        var report = new MesReport(db, clock);
        var serial = product.Sku + "-MIDNIGHT";
        var order = await ReleasedAsync(service, product.Id, [serial], actor);
        var cancelledLater = await ReleasedAsync(service, product.Id, [product.Sku + "-CANCEL"], actor);
        clock.Now = Start.AddMinutes(4);
        await service.RecordAsync(order.Order.Id,
            [MesTests.Event(serial, "ASSEMBLY-01"), MesTests.Event(serial, "INSPECTION-01", MesOutcome.Fail)], actor, "api", Ct);

        // 17:00 UTC is the exclusive upper bound of the first Vietnam business day.
        clock.Now = Start.AddMinutes(5);
        await service.CommandAsync(cancelledLater.Order.Id, "cancel", new MesOrderCommand(cancelledLater.Order.Version, "closed"), actor, Ct);
        var retest = MesTests.Event(serial, "INSPECTION-01") with { OccurredAtUtc = "2026-10-15T23:59:30+07:00" };
        await service.RecordAsync(order.Order.Id, [retest, MesTests.Event(serial, "PACKAGING-01")], actor, "api", Ct);
        clock.Now = clock.Now.AddMinutes(2);
        var firstDay = new MesReportFilter(Day, Day, ProductId: product.Id);
        var past = await report.RunAsync(firstDay, Ct);
        Assert.Equal((2, 0, 2), (past.ReleasedSerials, past.CompletedSerials, past.WipSerials));
        Assert.Equal(1, Assert.Single(past.Wip, x => x.Stage == MesStage.Assembly).WaitingCount);
        Assert.Equal(1, Assert.Single(past.Wip, x => x.Stage == MesStage.Inspection).FailedCount);
        var firstQa = Assert.Single(past.Stages, x => x.Stage == MesStage.Inspection);
        Assert.Equal(0m, firstQa.FirstPassYield);
        Assert.Equal((1, 1, 0), (firstQa.FirstAttemptCount, firstQa.AttemptCount, firstQa.RetestCount));
        var secondDay = firstDay with { From = Day.AddDays(1), To = Day.AddDays(1) };
        var current = await report.RunAsync(secondDay, Ct);
        Assert.Equal((1, 1, 0), (current.ReleasedSerials, current.CompletedSerials, current.WipSerials));
        var qa = Assert.Single(current.Stages, x => x.Stage == MesStage.Inspection);
        Assert.Null(qa.FirstPassYield);
        Assert.Equal((0, 1, 1, 1), (qa.FirstAttemptCount, qa.PassCount, qa.AttemptCount, qa.RetestCount));
        Assert.Equal(100m, qa.PassRate);
        var source = await report.EventsAsync(secondDay with { Stage = MesStage.Inspection }, Ct);
        var row = Assert.Single(source.Items);
        Assert.Equal(retest.EventId, row.EventId);
        Assert.Equal(Start.AddMinutes(5), row.RecordedAtUtc);
        Assert.Equal(Start.AddMinutes(4).AddSeconds(30), row.OccurredAtUtc);
        Assert.Equal(MesOutcome.Fail, Assert.Single((await report.EventsAsync(firstDay with { Stage = MesStage.Inspection }, Ct)).Items).Outcome);
    }

    private async Task<RequestActor> ActorAsync(ErpDbContext db) =>
        new(await db.Users.Where(u => u.Email == fixture.AdminEmail).Select(u => u.Id).SingleAsync(), Guid.NewGuid().ToString("D"));

    private static async Task<MesOrderDetail> ReleasedAsync(MesService service, Guid product, string[] serials, RequestActor actor)
    {
        var draft = await service.CreateAsync(new MesOrderInput(Guid.NewGuid(), product, serials), actor, Ct);
        return await service.CommandAsync(draft.Order.Id, "release", new MesOrderCommand(draft.Order.Version), actor, Ct);
    }

    private sealed class ManualClock(DateTimeOffset initial) : TimeProvider
    {
        public DateTimeOffset Now { get; set; } = initial;
        public override DateTimeOffset GetUtcNow() => Now;
    }
}

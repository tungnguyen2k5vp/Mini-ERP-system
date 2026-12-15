using MiniErp.Domain;
using MiniErp.Domain.Mes;

namespace MiniErp.UnitTests;

public sealed class MesRulesTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 30, 9, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Failed_stage_retries_in_place_and_every_pass_advances_once()
    {
        var order = Order();
        order.Release(Now);
        var serial = Assert.Single(order.Serials);
        Assert.Equal("000A", serial.Code);
        Assert.Throws<ErpException>(() => Record(order, serial, "INSPECTION-01", MesOutcome.Pass));

        var failure = Record(order, serial, "ASSEMBLY-01", MesOutcome.Fail);
        Assert.Equal((1, 1, MesStage.Assembly, 1), (failure.Sequence, failure.Attempt, serial.Stage, serial.StageAttempts));
        var retry = Record(order, serial, "ASSEMBLY-01", MesOutcome.Pass);
        Assert.Equal((2, 2, MesStage.Inspection, 0), (retry.Sequence, retry.Attempt, serial.Stage, serial.StageAttempts));
        Assert.Throws<ErpException>(() => Record(order, serial, "ASSEMBLY-01", MesOutcome.Pass));
        Assert.Throws<ErpException>(() => order.Cancel("Hủy", hasEvents: true, Now));
        Assert.False(order.CompleteIfReady(0, Now));

        Assert.Equal(1, Record(order, serial, "INSPECTION-01", MesOutcome.Pass).Attempt);
        Assert.Equal(MesStage.Packaging, serial.Stage);
        Assert.Equal(1, Record(order, serial, "PACKAGING-01", MesOutcome.Pass).Attempt);
        Assert.Equal(MesStage.Completed, serial.Stage);
        Assert.Throws<ErpException>(() => Record(order, serial, "PACKAGING-01", MesOutcome.Pass));
        Assert.True(order.CompleteIfReady(1, Now));
        Assert.Equal(MesOrderStatus.Completed, order.Status);
    }

    [Fact]
    public void Attempt_cap_and_invalid_station_times_leave_serial_unchanged()
    {
        var order = Order();
        order.Release(Now);
        var serial = Assert.Single(order.Serials);
        Assert.Throws<ErpException>(() => Record(order, serial, "ASSEMBLY-01", MesOutcome.Fail, Now.AddTicks(-1)));
        Assert.Throws<ErpException>(() => Record(order, serial, "ASSEMBLY-01", MesOutcome.Fail, Now.AddMinutes(5).AddTicks(1)));
        Assert.Equal(0, serial.Sequence);

        var stationTime = Now.AddMinutes(4);
        Record(order, serial, "ASSEMBLY-01", MesOutcome.Fail, stationTime);
        Assert.Throws<ErpException>(() => Record(order, serial, "ASSEMBLY-01", MesOutcome.Fail));
        for (var attempt = 2; attempt <= MesRules.MaxAttempts; attempt++)
            Assert.Equal(attempt, Record(order, serial, "ASSEMBLY-01", MesOutcome.Fail, stationTime).Attempt);
        Assert.Throws<ErpException>(() => Record(order, serial, "ASSEMBLY-01", MesOutcome.Pass, stationTime));
        Assert.Equal((MesStage.Assembly, MesRules.MaxAttempts), (serial.Stage, serial.Sequence));
    }

    [Fact]
    public void Normalization_preserves_serial_identity_and_cancel_retains_release_time()
    {
        Assert.Equal("000A", MesRules.NormalizeSerial(" 000a "));
        Assert.Throws<ErpException>(() => MesRules.NormalizeSerial("S-đ"));
        Assert.Equal(MesStage.Inspection, MesRules.StageForStation(" inspection-01 "));
        Assert.Equal(Now, MesRules.ParseStationTime("2026-11-30T16:00:00+07:00"));
        Assert.Null(MesRules.ParseStationTime(" "));
        Assert.Throws<ErpException>(() => MesRules.ParseStationTime("2026-11-30T09:00:00"));

        var order = Order();
        order.Release(Now);
        Assert.Throws<ErpException>(() => order.Cancel(" ", hasEvents: false, Now));
        order.Cancel(" Thiếu vật liệu ", hasEvents: false, Now.AddMinutes(1));
        Assert.Equal(MesOrderStatus.Cancelled, order.Status);
        Assert.Equal(Now, order.ReleasedAtUtc);
        Assert.Equal("Thiếu vật liệu", order.CancellationReason);
        Assert.Throws<ErpException>(() => order.RequireReleased());
    }

    private static ProductionOrder Order() => new(Guid.NewGuid(), "hash", Guid.NewGuid(), Guid.NewGuid(),
        "SKU01", "Sản phẩm", "Cái", [MesRules.NormalizeSerial("000a")], note: null, Now);

    private static ProductionEvent Record(ProductionOrder order, ProductionSerial serial, string station, MesOutcome outcome,
        DateTimeOffset? occurred = null) =>
        serial.Record(Guid.NewGuid(), station, outcome, "hash", order.CreatedBy, occurred, Now,
            order.RequireReleased(), note: null, ingress: "api");
}

using System.Data;
using Dapper;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using MiniErp.Application;
using MiniErp.Application.Mes;
using MiniErp.Application.Reporting;
using MiniErp.Domain;
using MiniErp.Domain.Mes;
using MiniErp.Infrastructure.Persistence;

namespace MiniErp.Infrastructure.Mes;

public sealed class MesReport(ErpDbContext db, TimeProvider clock)
{
    private static readonly MesStage[] Stages = [MesStage.Assembly, MesStage.Inspection, MesStage.Packaging];
    private static readonly string[] Definitions =
    [
        "Kỳ theo giờ Việt Nam; số liệu theo thời gian máy chủ ghi nhận. Thời gian trạm được giữ riêng trong lịch sử.",
        "FPY = số serial PASS ngay lần đầu tại công đoạn / số serial có lần đầu tại công đoạn được ghi trong kỳ. FAIL rồi PASS không đổi kết quả lần đầu.",
        "Pass theo lượt = mọi lượt PASS / tổng lượt PASS và FAIL được ghi trong kỳ; bao gồm kiểm tra lại. Chưa có mẫu số thì chưa có tỷ lệ.",
        "WIP là serial đã phát hành và chưa đóng gói PASS tại thời điểm chốt. WIP dùng toàn bộ lịch sử trước mốc chốt, không chỉ sự kiện trong kỳ.",
        "Serial đang FAIL được tính trong WIP chờ tại công đoạn đó. Sự kiện gửi trùng không tạo thêm lượt. Mốc chốt là giới hạn thời gian không bao gồm chính mốc đó."
    ];

    public async Task<MesQualityReport> RunAsync(MesReportFilter filter, CancellationToken ct)
    {
        if (filter.Stage is not null || filter.Attempt is not null || !string.IsNullOrWhiteSpace(filter.Serial))
            throw ErpException.Invalid("mes_quality_filter", "Báo cáo chất lượng lọc theo kỳ, lệnh và sản phẩm. Lọc công đoạn/lượt/serial trong chứng từ nguồn.");
        var scope = Scope(filter);
        await using var sql = new SqlConnection(db.Database.GetConnectionString());
        await sql.OpenAsync(ct);
        await using var read = await sql.BeginTransactionAsync(IsolationLevel.Serializable, ct);
        WipAggregate[] wip;
        StageAggregate[] stage;
        AttemptAggregate[] attempts;
        using (var result = await sql.QueryMultipleAsync(new CommandDefinition("""
            SELECT s.Id INTO #ScopeSerials FROM mes.Serials s JOIN mes.ProductionOrders o ON o.Id=s.OrderId
            WHERE o.ReleasedAtUtc<@Until AND (o.CancelledAtUtc IS NULL OR o.CancelledAtUtc>=@Until)
              AND (@OrderId IS NULL OR o.Id=@OrderId) AND (@ProductId IS NULL OR o.ProductId=@ProductId);
            CREATE UNIQUE CLUSTERED INDEX IX_ScopeSerials ON #ScopeSerials(Id);
            SELECT currentState.Stage,COUNT(*) WaitingCount,
              SUM(CASE WHEN lastEvent.Outcome=2 THEN 1 ELSE 0 END) FailedCount
            FROM #ScopeSerials s OUTER APPLY (
              SELECT TOP(1) e.Stage,e.Outcome FROM mes.Events e
              WHERE e.SerialId=s.Id AND e.RecordedAtUtc<@Until ORDER BY e.Sequence DESC
            ) lastEvent CROSS APPLY (
              SELECT CASE WHEN lastEvent.Stage IS NULL THEN 1 WHEN lastEvent.Outcome=1 THEN lastEvent.Stage+1 ELSE lastEvent.Stage END Stage
            ) currentState GROUP BY currentState.Stage;
            SELECT e.Stage,COUNT(CASE WHEN e.Attempt=1 THEN 1 END) FirstAttemptCount,
              COUNT(CASE WHEN e.Attempt=1 AND e.Outcome=1 THEN 1 END) FirstPassCount,
              COUNT(*) AttemptCount,COUNT(CASE WHEN e.Outcome=1 THEN 1 END) PassCount,
              COUNT(CASE WHEN e.Outcome=2 THEN 1 END) FailCount,COUNT(CASE WHEN e.Attempt>1 THEN 1 END) RetestCount
            FROM mes.Events e JOIN mes.ProductionOrders o ON o.Id=e.OrderId
            WHERE e.RecordedAtUtc>=@From AND e.RecordedAtUtc<@Until
              AND (@OrderId IS NULL OR o.Id=@OrderId) AND (@ProductId IS NULL OR o.ProductId=@ProductId)
            GROUP BY e.Stage;
            SELECT e.Stage,e.Attempt,COUNT(CASE WHEN e.Outcome=1 THEN 1 END) PassCount,
              COUNT(CASE WHEN e.Outcome=2 THEN 1 END) FailCount,COUNT(*) Total
            FROM mes.Events e JOIN mes.ProductionOrders o ON o.Id=e.OrderId
            WHERE e.RecordedAtUtc>=@From AND e.RecordedAtUtc<@Until
              AND (@OrderId IS NULL OR o.Id=@OrderId) AND (@ProductId IS NULL OR o.ProductId=@ProductId)
            GROUP BY e.Stage,e.Attempt ORDER BY e.Stage,e.Attempt;
            """, scope.Parameters, read, cancellationToken: ct)))
        {
            wip = (await result.ReadAsync<WipAggregate>()).ToArray();
            stage = (await result.ReadAsync<StageAggregate>()).ToArray();
            attempts = (await result.ReadAsync<AttemptAggregate>()).ToArray();
        }
        await read.CommitAsync(ct);
        var total = wip.Sum(x => x.WaitingCount);
        var completed = wip.Where(x => x.Stage == MesStage.Completed).Sum(x => x.WaitingCount);
        return new(scope.From, scope.To, scope.Until, total, completed, total - completed,
            Stages.Select(value =>
            {
                var row = wip.SingleOrDefault(x => x.Stage == value);
                return new MesWipRow(value, MesRules.StageName(value), row?.WaitingCount ?? 0, row?.FailedCount ?? 0);
            }).ToArray(),
            Stages.Select(value =>
            {
                var row = stage.SingleOrDefault(x => x.Stage == value) ?? new StageAggregate();
                return new MesStageQuality(value, MesRules.StageName(value), row.FirstAttemptCount, row.FirstPassCount,
                    Rate(row.FirstPassCount, row.FirstAttemptCount), row.AttemptCount, row.PassCount, row.FailCount,
                    row.RetestCount, Rate(row.PassCount, row.AttemptCount));
            }).ToArray(),
            attempts.Select(x => new MesAttemptQuality(x.Stage, MesRules.StageName(x.Stage), x.Attempt,
                x.PassCount, x.FailCount, x.Total, Rate(x.PassCount, x.Total))).ToArray(), Definitions);
    }

    public async Task<Page<MesEventRow>> EventsAsync(MesReportFilter filter, CancellationToken ct)
    {
        var scope = Scope(filter);
        await using var sql = new SqlConnection(db.Database.GetConnectionString());
        await sql.OpenAsync(ct);
        await using var read = await sql.BeginTransactionAsync(IsolationLevel.Serializable, ct);
        const string source = """
            FROM mes.Events e JOIN mes.Serials s ON s.Id=e.SerialId AND s.OrderId=e.OrderId
            JOIN mes.ProductionOrders o ON o.Id=e.OrderId LEFT JOIN auth.Users u ON u.Id=e.ActorId
            WHERE e.RecordedAtUtc>=@From AND e.RecordedAtUtc<@Until
              AND (@OrderId IS NULL OR e.OrderId=@OrderId) AND (@ProductId IS NULL OR o.ProductId=@ProductId)
              AND (@Stage IS NULL OR e.Stage=@Stage) AND (@Attempt IS NULL OR e.Attempt=@Attempt)
              AND (@Serial IS NULL OR s.Code=@Serial)
            """;
        int count;
        EventSource[] rows;
        using (var result = await sql.QueryMultipleAsync(new CommandDefinition("SELECT COUNT(*) " + source + ";" + """
            SELECT e.Id EventId,e.OrderId,e.SerialId,s.Code Serial,e.Stage,e.StationCode,e.Outcome,e.Attempt,e.Sequence,
              e.OccurredAtUtc,e.RecordedAtUtc,COALESCE(u.DisplayName,N'Hệ thống') Actor,e.Note,e.Ingress
            """ + " " + source + " ORDER BY e.RecordedAtUtc DESC,e.Id DESC OFFSET @Offset ROWS FETCH NEXT @Size ROWS ONLY;",
            scope.Parameters, read, cancellationToken: ct)))
        {
            count = await result.ReadSingleAsync<int>();
            rows = (await result.ReadAsync<EventSource>()).ToArray();
        }
        await read.CommitAsync(ct);
        return new(rows.Select(x => new MesEventRow(x.EventId, x.OrderId, MesRules.OrderNumber(x.OrderId), x.SerialId,
            x.Serial, x.Stage, MesRules.StageName(x.Stage), x.StationCode, x.Outcome, x.Attempt, x.Sequence,
            x.OccurredAtUtc, x.RecordedAtUtc, x.Actor, x.Note, x.Ingress)).ToArray(), filter.Page, filter.PageSize, count);
    }

    private ReportScope Scope(MesReportFilter filter)
    {
        var now = clock.GetUtcNow().ToUniversalTime();
        var today = BusinessCalendar.DateAt(now.UtcDateTime);
        var to = filter.To ?? today;
        var from = filter.From ?? (to.Year >= 1753 ? to.AddDays(-29) : to);
        if (from.Year < 1753 || from > to || to > today || to.DayNumber - from.DayNumber > 366 ||
            filter.OrderId is <= 0 || filter.ProductId == Guid.Empty ||
            filter.Stage is { } stage && stage is not (MesStage.Assembly or MesStage.Inspection or MesStage.Packaging) ||
            filter.Attempt is < 1 or > MesRules.MaxAttempts || filter.Page is < 1 or > 100_000 || filter.PageSize is < 1 or > 100)
            throw ErpException.Invalid("mes_report_filter", "Chọn kỳ hợp lệ không quá 367 ngày tới hôm nay và bộ lọc/phân trang hợp lệ.");
        var start = new DateTimeOffset(BusinessCalendar.StartUtc(from));
        var until = new DateTimeOffset(BusinessCalendar.StartUtc(to.AddDays(1)));
        if (until > now) until = now;
        var serial = string.IsNullOrWhiteSpace(filter.Serial) ? null : MesRules.NormalizeSerial(filter.Serial);
        var parameters = new DynamicParameters(new { filter.OrderId, filter.ProductId, Stage = (byte?)filter.Stage,
            filter.Attempt, Serial = serial, Offset = (filter.Page - 1) * filter.PageSize, Size = filter.PageSize });
        parameters.Add("From", start, DbType.DateTimeOffset);
        parameters.Add("Until", until, DbType.DateTimeOffset);
        return new(from, to, until, parameters);
    }

    private static decimal? Rate(int count, int total) => total == 0 ? null : decimal.Round(100m * count / total, 4, MidpointRounding.AwayFromZero);
    private sealed record ReportScope(DateOnly From, DateOnly To, DateTimeOffset Until, DynamicParameters Parameters);
    private sealed class WipAggregate
    {
        public MesStage Stage { get; set; }
        public int WaitingCount { get; set; }
        public int FailedCount { get; set; }
    }
    private sealed class StageAggregate
    {
        public MesStage Stage { get; set; }
        public int FirstAttemptCount { get; set; }
        public int FirstPassCount { get; set; }
        public int AttemptCount { get; set; }
        public int PassCount { get; set; }
        public int FailCount { get; set; }
        public int RetestCount { get; set; }
    }
    private sealed class AttemptAggregate
    {
        public MesStage Stage { get; set; }
        public int Attempt { get; set; }
        public int PassCount { get; set; }
        public int FailCount { get; set; }
        public int Total { get; set; }
    }
    private sealed class EventSource
    {
        public Guid EventId { get; set; }
        public int OrderId { get; set; }
        public Guid SerialId { get; set; }
        public string Serial { get; set; } = "";
        public MesStage Stage { get; set; }
        public string StationCode { get; set; } = "";
        public MesOutcome Outcome { get; set; }
        public int Attempt { get; set; }
        public int Sequence { get; set; }
        public DateTimeOffset OccurredAtUtc { get; set; }
        public DateTimeOffset RecordedAtUtc { get; set; }
        public string Actor { get; set; } = "";
        public string? Note { get; set; }
        public string Ingress { get; set; } = "";
    }
}

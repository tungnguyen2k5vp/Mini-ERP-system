using MiniErp.Domain.Mes;

namespace MiniErp.Application.Mes;

/// <summary>Immutable serial manifest for a new production order; request identity survives retries.</summary>
public sealed record MesOrderInput(Guid RequestId, Guid ProductId, string[] Serials, string? Note = null);
/// <summary>Version-checked release/cancellation; cancellation additionally requires a reason.</summary>
public sealed record MesOrderCommand(byte[] Version, string? Reason = null);
/// <summary>Station result identity. Omitted station time uses server receipt time and remains stable on replay.</summary>
public sealed record MesEventInput(Guid EventId, string Serial, string StationCode, MesOutcome Outcome,
    string? OccurredAtUtc = null, string? Note = null);
/// <summary>An atomic, ordered event batch for one production order.</summary>
public sealed record MesBatchInput(MesEventInput[] Events);
/// <summary>A fixed station and its permitted route step.</summary>
public sealed record MesStation(string Code, string Name, MesStage Stage, string StageName);
/// <summary>Server time and station allowlist for the simulator.</summary>
public sealed record MesOptions(DateTimeOffset ServerTimeUtc, MesStation[] Stations);
/// <summary>Price-free product identity for MES autocomplete.</summary>
public sealed record MesProductChoice(Guid Id, string Sku, string Name, string UnitName, Guid UnitId, bool IsActive);
/// <summary>Production order with immutable product identity and current progress.</summary>
public sealed record MesOrderRow(int Id, string Number, Guid ProductId, string Sku, string ProductName, string UnitName,
    int PlannedQuantity, int CompletedQuantity, int FailedQuantity, bool HasEvents, MesOrderStatus Status, string? Note, string? CancellationReason,
    DateTimeOffset CreatedAtUtc, DateTimeOffset? ReleasedAtUtc, DateTimeOffset? CompletedAtUtc, DateTimeOffset? CancelledAtUtc, byte[] Version);
/// <summary>Serial manifest position; stage Completed means packaging has passed.</summary>
public sealed record MesSerialRow(Guid Id, int OrderId, string Serial, MesStage Stage, int StageAttempts, int Sequence,
    MesOutcome? LastOutcome, DateTimeOffset? LastOccurredAtUtc, DateTimeOffset? LastRecordedAtUtc, byte[] Version);
/// <summary>Order header and a bounded, searchable serial page read coherently.</summary>
public sealed record MesOrderDetail(MesOrderRow Order, Page<MesSerialRow> Serials);
/// <summary>Append-only production event; time at the station and server recording time are distinct.</summary>
public sealed record MesEventRow(Guid EventId, int OrderId, string OrderNumber, Guid SerialId, string Serial,
    MesStage Stage, string StageName, string StationCode, MesOutcome Outcome, int Attempt, int Sequence,
    DateTimeOffset OccurredAtUtc, DateTimeOffset RecordedAtUtc, string Actor, string? Note, string Ingress);
/// <summary>One serial and its complete order identity, with paged immutable events.</summary>
public sealed record MesSerialTrace(MesOrderRow Order, MesSerialRow Serial, Page<MesEventRow> Events);
/// <summary>Successful creation or exact replay of one source event.</summary>
public sealed record MesEventResult(MesEventRow Event, bool Duplicate);
/// <summary>Atomic batch/import summary. Results retain original input order, including duplicate rows.</summary>
public sealed record MesBatchResult(int Created, int Duplicates, MesEventResult[] Results);
/// <summary>Shared event/quality period and source filters; dates are Vietnam business days.</summary>
public sealed record MesReportFilter(DateOnly? From = null, DateOnly? To = null, int? OrderId = null, Guid? ProductId = null,
    MesStage? Stage = null, int? Attempt = null, string? Serial = null, int Page = 1, int PageSize = 20);
/// <summary>First-attempt cohort and event-based outcomes for one stage.</summary>
public sealed record MesStageQuality(MesStage Stage, string StageName, int FirstAttemptCount, int FirstPassCount,
    decimal? FirstPassYield, int AttemptCount, int PassCount, int FailCount, int RetestCount, decimal? PassRate);
/// <summary>Outcome distribution for a particular attempt number at one stage.</summary>
public sealed record MesAttemptQuality(MesStage Stage, string StageName, int Attempt, int PassCount, int FailCount, int Total, decimal? PassRate);
/// <summary>Unfinished serials at a historical cutoff, with failed serials included in the waiting total.</summary>
public sealed record MesWipRow(MesStage Stage, string StageName, int WaitingCount, int FailedCount);
/// <summary>Backend-calculated quality metrics and historical WIP, never inferred from current-only counters.</summary>
public sealed record MesQualityReport(DateOnly From, DateOnly To, DateTimeOffset AsOfUtc, int ReleasedSerials,
    int CompletedSerials, int WipSerials, MesWipRow[] Wip, MesStageQuality[] Stages, MesAttemptQuality[] Attempts, string[] Definitions);

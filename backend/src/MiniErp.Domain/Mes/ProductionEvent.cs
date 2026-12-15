namespace MiniErp.Domain.Mes;

public sealed class ProductionEvent
{
    public Guid Id { get; init; }
    public int OrderId { get; init; }
    public Guid SerialId { get; init; }
    public MesStage Stage { get; init; }
    public MesOutcome Outcome { get; init; }
    public int Attempt { get; init; }
    public int Sequence { get; init; }
    public string StationCode { get; init; } = "";
    public string PayloadHash { get; init; } = "";
    public Guid ActorId { get; init; }
    public DateTimeOffset OccurredAtUtc { get; init; }
    public DateTimeOffset RecordedAtUtc { get; init; }
    public string? Note { get; init; }
    public string Ingress { get; init; } = "";
}

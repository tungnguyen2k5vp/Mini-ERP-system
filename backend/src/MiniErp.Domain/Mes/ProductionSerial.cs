namespace MiniErp.Domain.Mes;

public sealed class ProductionSerial
{
    private ProductionSerial() { }

    internal ProductionSerial(string code) => Code = code;

    public Guid Id { get; private set; } = Guid.NewGuid();
    public int OrderId { get; private set; }
    public string Code { get; private set; } = "";
    public MesStage Stage { get; private set; } = MesStage.Assembly;
    public int StageAttempts { get; private set; }
    public int Sequence { get; private set; }
    public MesOutcome? LastOutcome { get; private set; }
    public DateTimeOffset? LastOccurredAtUtc { get; private set; }
    public DateTimeOffset? LastRecordedAtUtc { get; private set; }
    public byte[] Version { get; private set; } = [];

    public ProductionEvent Record(Guid eventId, string stationCode, MesOutcome outcome, string hash, Guid actorId,
        DateTimeOffset? occurredAt, DateTimeOffset recordedAt, DateTimeOffset releasedAt, string? note, string ingress)
    {
        var stage = MesRules.StageForStation(stationCode);
        if (Stage != stage)
            throw ErpException.Conflict("mes_stage_conflict", $"Serial {Code} đang ở bước {MesRules.StageName(Stage)}.");
        if (StageAttempts >= MesRules.MaxAttempts)
            throw ErpException.Conflict("mes_attempt_limit", $"Serial {Code} đã đạt giới hạn {MesRules.MaxAttempts} lượt tại công đoạn này.");
        if (outcome is not (MesOutcome.Pass or MesOutcome.Fail))
            throw ErpException.Invalid("invalid_mes_outcome", "Kết quả cần là PASS hoặc FAIL.");

        var received = recordedAt.ToUniversalTime();
        var occurred = occurredAt?.ToUniversalTime() ?? received;
        if (received < releasedAt || received < LastRecordedAtUtc)
            throw ErpException.Conflict("mes_clock_conflict", "Đồng hồ máy chủ đang lệch. Thử lại sau.");
        if (occurred < releasedAt || occurred < LastOccurredAtUtc || occurred - received > TimeSpan.FromMinutes(5))
            throw ErpException.Invalid("invalid_mes_time", "Thời gian tại trạm cần từ lúc phát hành và sau hoặc bằng lượt trước, chênh tối đa 5 phút về phía tương lai.");

        var result = new ProductionEvent
        {
            Id = eventId, OrderId = OrderId, SerialId = Id, Stage = stage, Outcome = outcome,
            Attempt = ++StageAttempts, Sequence = ++Sequence, StationCode = MesRules.StationCode(stage), PayloadHash = hash,
            ActorId = actorId, OccurredAtUtc = occurred, RecordedAtUtc = received, Note = note, Ingress = ingress
        };
        LastOutcome = outcome;
        LastOccurredAtUtc = occurred;
        LastRecordedAtUtc = received;
        if (outcome == MesOutcome.Pass)
        {
            Stage = (MesStage)((byte)Stage + 1);
            StageAttempts = 0;
        }
        return result;
    }
}

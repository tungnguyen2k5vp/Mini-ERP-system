namespace MiniErp.Domain.Mes;

public sealed class ProductionOrder
{
    private readonly List<ProductionSerial> _serials = [];

    private ProductionOrder() { }

    public ProductionOrder(Guid requestId, string payloadHash, Guid createdBy, Guid productId, string sku,
        string productName, string unitName, IReadOnlyList<string> serials, string? note, DateTimeOffset now)
    {
        RequestId = requestId;
        PayloadHash = payloadHash;
        CreatedBy = createdBy;
        ProductId = productId;
        Sku = sku;
        ProductName = productName;
        UnitName = unitName;
        PlannedQuantity = serials.Count;
        Note = note;
        CreatedAtUtc = now.ToUniversalTime();
        _serials.AddRange(serials.Select(x => new ProductionSerial(x)));
    }

    public int Id { get; private set; }
    public Guid RequestId { get; private set; }
    public string PayloadHash { get; private set; } = "";
    public Guid CreatedBy { get; private set; }
    public Guid ProductId { get; private set; }
    public string Sku { get; private set; } = "";
    public string ProductName { get; private set; } = "";
    public string UnitName { get; private set; } = "";
    public int PlannedQuantity { get; private set; }
    public MesOrderStatus Status { get; private set; } = MesOrderStatus.Draft;
    public string? Note { get; private set; }
    public string? CancellationReason { get; private set; }
    public DateTimeOffset CreatedAtUtc { get; private set; }
    public DateTimeOffset? ReleasedAtUtc { get; private set; }
    public DateTimeOffset? CompletedAtUtc { get; private set; }
    public DateTimeOffset? CancelledAtUtc { get; private set; }
    public byte[] Version { get; private set; } = [];
    public IReadOnlyCollection<ProductionSerial> Serials => _serials;

    public void Release(DateTimeOffset now)
    {
        if (Status != MesOrderStatus.Draft)
            throw ErpException.Conflict("mes_order_state", "Chỉ có thể phát hành lệnh nháp.");
        RequireOrderTime(now);
        Status = MesOrderStatus.Released;
        ReleasedAtUtc = now.ToUniversalTime();
    }

    public void Cancel(string? reason, bool hasEvents, DateTimeOffset now)
    {
        if (Status is not (MesOrderStatus.Draft or MesOrderStatus.Released) || hasEvents)
            throw ErpException.Conflict("mes_order_state", "Chỉ có thể hủy lệnh nháp hoặc đã phát hành khi chưa có sự kiện.");
        var normalized = MesRules.NormalizeText(reason, "invalid_mes_cancellation_reason", "Lý do hủy")
            ?? throw ErpException.Invalid("invalid_mes_cancellation_reason", "Nhập lý do hủy lệnh sản xuất.");
        RequireOrderTime(now);
        Status = MesOrderStatus.Cancelled;
        CancelledAtUtc = now.ToUniversalTime();
        CancellationReason = normalized;
    }

    public DateTimeOffset RequireReleased() => Status == MesOrderStatus.Released && ReleasedAtUtc is { } released
        ? released
        : throw ErpException.Conflict("mes_order_state", "Chỉ có thể ghi kết quả mới cho lệnh đã phát hành.");

    public bool CompleteIfReady(int completedQuantity, DateTimeOffset now)
    {
        if (completedQuantity != PlannedQuantity) return false;
        RequireReleased();
        RequireOrderTime(now);
        Status = MesOrderStatus.Completed;
        CompletedAtUtc = now.ToUniversalTime();
        return true;
    }

    private void RequireOrderTime(DateTimeOffset now)
    {
        if (now < (ReleasedAtUtc ?? CreatedAtUtc))
            throw ErpException.Conflict("mes_clock_conflict", "Đồng hồ máy chủ đang lệch. Thử lại sau.");
    }
}

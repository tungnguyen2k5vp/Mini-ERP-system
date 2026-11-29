using MiniErp.Domain.Catalog;

namespace MiniErp.Domain.Inventory;

public sealed class LotTracking
{
    public Guid ProductId { get; init; }
    public DateTime EnabledAtUtc { get; init; }
}

public sealed class InventoryLot
{
    public Guid Id { get; init; } = Guid.NewGuid();
    public Guid ProductId { get; init; }
    public string Code { get; init; } = "";
    public DateOnly? ManufactureDate { get; init; }
    public DateOnly? ExpiryDate { get; init; }

    public bool IsUsableOn(DateOnly day) => ExpiryDate is null || ExpiryDate.Value >= day;

    public static string NormalizeCode(string? code)
    {
        var value = code?.Trim().ToUpperInvariant();
        if (value is not { Length: >= 1 and <= 64 } ||
            value.Any(c => !char.IsAsciiLetterOrDigit(c) && c is not ('.' or '-' or '_' or '/')))
            throw ErpException.Invalid("invalid_lot_code", "Mã lô cần từ 1 đến 64 ký tự chữ, số, dấu chấm, gạch hoặc gạch chéo.");
        return value;
    }
}

public sealed class LotBalance
{
    public Guid WarehouseId { get; init; }
    public Guid ProductId { get; init; }
    public Guid LotId { get; init; }
    public InventoryLot Lot { get; init; } = null!;
    public decimal OnHand { get; private set; }
    public byte[] Version { get; private set; } = [];

    public void Apply(decimal delta)
    {
        if (OnHand + delta < 0)
            throw ErpException.Conflict("insufficient_lot_stock", "Số lượng của lô không đủ tại kho.");
        OnHand = CatalogRules.NonNegative(OnHand + delta);
    }
}

public sealed class StockLotAllocation
{
    public int DocumentId { get; init; }
    public Guid ProductId { get; init; }
    public string LotCode { get; init; } = "";
    public decimal Quantity { get; init; }
    public DateOnly? ManufactureDate { get; init; }
    public DateOnly? ExpiryDate { get; init; }
}

public sealed class LotMovement
{
    public long Id { get; private set; }
    public int DocumentId { get; init; }
    public Guid WarehouseId { get; init; }
    public Guid ProductId { get; init; }
    public Guid LotId { get; init; }
    public decimal QuantityDelta { get; init; }
    public decimal BalanceAfter { get; init; }
    public DateTime PostedAtUtc { get; init; }
}

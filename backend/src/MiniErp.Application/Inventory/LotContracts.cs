using MiniErp.Domain.Inventory;

namespace MiniErp.Application.Inventory;

public sealed record StockLotInput(string LotCode, decimal Quantity, DateOnly? ManufactureDate = null, DateOnly? ExpiryDate = null);

public sealed record StockLotRow(Guid? LotId, string LotCode, decimal Quantity, DateOnly? ManufactureDate, DateOnly? ExpiryDate,
    Guid? WarehouseId = null, decimal? QuantityDelta = null);

public sealed record LotBalanceRow(Guid LotId, Guid ProductId, string Sku, string ProductName, string LotCode,
    DateOnly? ManufactureDate, DateOnly? ExpiryDate, Guid WarehouseId, string WarehouseName, decimal OnHand,
    string ExpiryState, string Version);

public sealed record LotPage(LotBalanceRow[] Items, int PageNumber, int PageSize, int Total, DateOnly BusinessDate);

public sealed record LotMovementRow(long Id, int DocumentId, StockKind DocumentKind, string DocumentNumber, Guid WarehouseId,
    string WarehouseName, decimal QuantityDelta, decimal BalanceAfter, DateTime PostedAtUtc);

public sealed record LotTrackingStatus(Guid ProductId, bool IsEnabled, DateTime? EnabledAtUtc);

using MiniErp.Domain.Orders;
namespace MiniErp.Application.Orders;
public sealed record OrderLineInput(Guid ProductId, decimal Quantity, decimal UnitPrice, Guid? UnitId = null);
public sealed record OrderInput(Guid RequestId, OrderKind Kind, Guid PartnerId, Guid WarehouseId, string? Note, OrderLineInput[] Lines, DateOnly? ExpectedDate = null);
public sealed record OrderVersion(string Version, string? Reason = null);
public sealed record OrderEditInput(string Version, Guid PartnerId, Guid WarehouseId, string? Note, DateOnly? ExpectedDate, OrderLineInput[] Lines);
public sealed record FulfillmentLineInput(Guid ProductId, decimal Quantity, Guid? UnitId = null,
    MiniErp.Application.Inventory.StockLotInput[]? Lots = null);
public sealed record FulfillmentInput(Guid RequestId, bool IsReturn, FulfillmentLineInput[] Lines);
public sealed record OrderRow(int Id, string Number, OrderKind Kind, OrderStatus Status, Guid PartnerId, string PartnerName,
    Guid WarehouseId, string WarehouseName, decimal? Total, DateTime CreatedAtUtc, string Version, DateOnly? ExpectedDate = null, bool IsOverdue = false);
public sealed record OrderLineResponse(Guid ProductId, string Sku, string ProductName, decimal Quantity, decimal? UnitPrice,
    decimal FulfilledQuantity, decimal ReturnedQuantity, decimal ReservedQuantity, decimal? NetAmount = null,
    decimal? LineDiscount = null, decimal? DocumentDiscount = null, string? UnitName = null, decimal? UnitFactor = null,
    decimal? ReferencePrice = null, Guid? PriceListId = null, string? PriceListCode = null, string? PriceSource = null,
    Guid? SelectedUnitId = null, Guid? BaseUnitId = null, decimal? EnteredQuantity = null, decimal? EnteredUnitPrice = null);
public sealed record FulfillmentResponse(int Id, int StockDocumentId, bool IsReturn, int? ReversesId, DateTime CreatedAtUtc, decimal? Amount);
public sealed record OrderDetail(OrderRow Order, string? Note, OrderLineResponse[] Lines, FulfillmentResponse[] Fulfillments, DocumentEvent[]? History = null, bool CanApprove = false,
    int? SourceQuotationId = null, int? PaymentTermsDays = null, string? DeliveryAddress = null);
public sealed record OrderOption(Guid Id,string Name,bool IsActive);
public sealed record OrderProductOption(Guid Id,string Sku,string Name,decimal? PurchasePrice,decimal SalePrice);
public sealed record OrderOptions(OrderOption[] Partners,OrderOption[] Warehouses,OrderProductOption[] Products);

using MiniErp.Domain.Orders;
namespace MiniErp.Application.Orders;

public sealed record QuotationLineInput(Guid ProductId, decimal Quantity, decimal? UnitPrice = null,
    decimal DiscountPercent = 0, decimal DiscountAmount = 0, bool RefreshPrice = false,
    decimal? ExpectedUnitPrice = null, Guid? ExpectedUnitId = null, string? ExpectedPricingToken = null, Guid? UnitId = null);
public sealed record QuotationPreviewInput(QuotationLineInput[] Lines, decimal DiscountPercent, decimal DiscountAmount,
    Guid CustomerId, DateOnly IssueDate, int? QuotationId = null, string? Version = null);
public sealed record QuotationPriceLine(Guid ProductId, decimal UnitPrice, decimal ReferencePrice,
    Guid UnitId, string UnitName, decimal UnitFactor, Guid? PriceListId, string? PriceListCode, string? PriceSource)
{
    public string PricingToken => DocumentFingerprint.Compute(new { UnitPrice, ReferencePrice, UnitId, UnitFactor, PriceListId, PriceListCode, PriceSource });
}
public sealed record QuotationPreview(CommercialTotal Totals, QuotationPriceLine[] Lines);
public sealed record QuotationCopyInput(Guid RequestId, string Version);
public sealed record QuotationInput(Guid RequestId, Guid CustomerId, Guid WarehouseId, DateOnly IssueDate,
    DateOnly ValidUntil, string? DeliveryAddress, int PaymentTermsDays, string? Note, string? CommercialTerms,
    decimal DiscountPercent, decimal DiscountAmount, QuotationLineInput[] Lines, string? Version = null);
public sealed record QuotationRow(int Id, string Number, Guid CustomerId, string CustomerName,
    QuotationStatus Status, DateOnly IssueDate, DateOnly ValidUntil, decimal GrossAmount, decimal NetAmount,
    string ResponsibleName, string Version, int? SalesOrderId);
public sealed record QuotationLineResponse(Guid ProductId, string Sku, string ProductName, string UnitName,
    decimal UnitFactor, decimal Quantity, decimal UnitPrice, decimal DiscountPercent, decimal DiscountAmount,
    decimal GrossAmount, decimal LineDiscount, decimal DocumentDiscount, decimal NetAmount,
    decimal ReferencePrice, Guid? PriceListId, string? PriceListCode, string? PriceSource,
    Guid? BaseUnitId = null, decimal? EnteredQuantity = null, decimal? EnteredUnitPrice = null, Guid? SelectedUnitId = null);
public sealed record QuotationDetail(QuotationRow Quotation, Guid WarehouseId, string? DeliveryAddress,
    int PaymentTermsDays, string? Note, string? CommercialTerms, decimal DiscountPercent, decimal DiscountAmount,
    decimal LineDiscount, decimal DocumentDiscount, QuotationLineResponse[] Lines, DocumentEvent[] History);

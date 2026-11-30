using MiniErp.Domain.Catalog;
namespace MiniErp.Domain.Orders;

public enum QuotationStatus : byte
{
    Draft = 1, PendingApproval = 2, Approved = 3, Sent = 4, Accepted = 5,
    Converted = 6, Rejected = 7, RevisionRequested = 8, Expired = 9, Cancelled = 10
}

public sealed class Quotation
{
    public int Id { get; set; }
    public Guid RequestId { get; init; }
    public string CreatePayloadHash { get; init; } = "";
    public Guid CustomerId { get; set; }
    public Guid WarehouseId { get; set; }
    public LookupKind WarehouseKind { get; private set; } = LookupKind.Warehouse;
    public Guid ResponsibleUserId { get; set; }
    public string ResponsibleName { get; set; } = "";
    public Guid MakerId { get; set; }
    public DateOnly IssueDate { get; set; }
    public DateOnly ValidUntil { get; set; }
    public string? DeliveryAddress { get; set; }
    public int PaymentTermsDays { get; set; }
    public string? Note { get; set; }
    public string? CommercialTerms { get; set; }
    public decimal DiscountPercent { get; set; }
    public decimal DiscountAmount { get; set; }
    public decimal GrossAmount { get; set; }
    public decimal LineDiscount { get; set; }
    public decimal DocumentDiscount { get; set; }
    public decimal NetAmount { get; set; }
    public QuotationStatus Status { get; private set; } = QuotationStatus.Draft;
    public DateTime CreatedAtUtc { get; init; }
    public DateTime UpdatedAtUtc { get; set; }
    public byte[] Version { get; set; } = [];
    public List<QuotationLine> Lines { get; set; } = [];

    public QuotationStatus EffectiveStatus(DateOnly today) => ValidUntil < today && Status is
        (QuotationStatus.Draft or QuotationStatus.PendingApproval or QuotationStatus.Approved or QuotationStatus.Sent or QuotationStatus.Accepted or QuotationStatus.RevisionRequested)
            ? QuotationStatus.Expired : Status;

    public void RequireEditable()
    {
        if (Status is not (QuotationStatus.Draft or QuotationStatus.RevisionRequested))
            throw ErpException.Conflict("quotation_not_editable", "Chỉ sửa báo giá nháp hoặc được yêu cầu chỉnh sửa.");
    }

    public void Edit() { RequireEditable(); Status = QuotationStatus.Draft; }

    public void Transition(string action, DateOnly today)
    {
        var status = EffectiveStatus(today);
        Status = (status, action) switch
        {
            (QuotationStatus.Draft, "submit") => QuotationStatus.PendingApproval,
            (QuotationStatus.PendingApproval, "approve") => QuotationStatus.Approved,
            (QuotationStatus.PendingApproval, "reject") => QuotationStatus.Rejected,
            (QuotationStatus.PendingApproval, "request-revision") => QuotationStatus.RevisionRequested,
            (QuotationStatus.Approved, "mark-sent") => QuotationStatus.Sent,
            (QuotationStatus.Sent, "accept") => QuotationStatus.Accepted,
            (QuotationStatus.Accepted, "convert") => QuotationStatus.Converted,
            (_, "cancel") when status is not (QuotationStatus.Converted or QuotationStatus.Cancelled or QuotationStatus.Rejected) => QuotationStatus.Cancelled,
            _ => throw ErpException.Conflict(status == QuotationStatus.Expired ? "quotation_expired" : "invalid_quotation_transition",
                status == QuotationStatus.Expired ? "Báo giá đã hết hạn. Nhân bản để phát hành báo giá mới." : "Thao tác không phù hợp với trạng thái báo giá.")
        };
    }
}

public sealed class QuotationLine
{
    public int QuotationId { get; set; }
    public Guid ProductId { get; init; }
    public string Sku { get; init; } = "";
    public string ProductName { get; init; } = "";
    public Guid UnitId { get; init; }
    public Guid? BaseUnitId { get; init; }
    public decimal? EnteredQuantity { get; init; }
    public decimal? EnteredUnitPrice { get; init; }
    public LookupKind UnitKind { get; private set; } = LookupKind.Unit;
    public string UnitName { get; init; } = "";
    // ponytail: quotations currently use the stock base unit; milestone C adds selected purchase/sales factors.
    public decimal UnitFactor { get; init; } = 1;
    public decimal Quantity { get; init; }
    public decimal UnitPrice { get; init; }
    public decimal ReferencePrice { get; init; }
    public Guid? PriceListId { get; init; }
    public string? PriceListCode { get; init; }
    public string? PriceSource { get; init; }
    public decimal DiscountPercent { get; init; }
    public decimal DiscountAmount { get; init; }
    public decimal GrossAmount { get; init; }
    public decimal LineDiscount { get; init; }
    public decimal DocumentDiscount { get; init; }
    public decimal NetAmount { get; init; }
}

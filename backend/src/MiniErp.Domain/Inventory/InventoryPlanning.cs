using MiniErp.Domain.Catalog;

namespace MiniErp.Domain.Inventory;

public sealed class InventoryPolicy
{
    public Guid WarehouseId { get; init; }
    public LookupKind WarehouseKind { get; private set; } = LookupKind.Warehouse;
    public Guid ProductId { get; init; }
    public decimal Minimum { get; set; }
    public decimal Maximum { get; set; }
    public decimal Safety { get; set; }
    public decimal ReorderPoint { get; set; }
    public decimal Target { get; set; }
    public int LeadDays { get; set; }
    public decimal MinimumOrderQuantity { get; set; }
    public decimal PurchaseMultiple { get; set; }
    public PartnerKind SupplierKind { get; private set; } = PartnerKind.Supplier;
    public Guid? PreferredSupplierId { get; set; }
    public bool IsActive { get; set; }
    public DateTime CreatedAtUtc { get; init; }
    public DateTime UpdatedAtUtc { get; set; }
    public byte[] Version { get; set; } = [];

    public void Validate()
    {
        foreach (var quantity in new[] { Minimum, Maximum, Safety, ReorderPoint, Target, MinimumOrderQuantity, PurchaseMultiple })
            CatalogRules.NonNegative(quantity);
        if (WarehouseId == Guid.Empty || ProductId == Guid.Empty || PreferredSupplierId == Guid.Empty || LeadDays is < 0 or > 365 ||
            Minimum > ReorderPoint || Safety > ReorderPoint || ReorderPoint > Target || Target > Maximum ||
            MinimumOrderQuantity <= 0 || PurchaseMultiple <= 0 || RoundUp(MinimumOrderQuantity, PurchaseMultiple) > Maximum)
            throw ErpException.Invalid("invalid_inventory_policy", "Kiểm tra ngưỡng tồn, số lượng đặt tối thiểu, bội số và thời gian cung ứng.");
    }

    public (decimal Quantity, string? Issue) Recommend(decimal projected, decimal proposed, bool supplierActive)
    {
        if (!IsActive) return (0, "inactive_policy");
        if (projected > ReorderPoint || projected >= Target) return (0, null);
        var gap = Target - projected - proposed;
        if (gap <= 0) return (0, "proposed_coverage");
        var quantity = RoundUp(Math.Max(gap, MinimumOrderQuantity), PurchaseMultiple);
        if (quantity > 999_999_999_999m) return (0, "quantity_limit");
        if (projected + proposed + quantity > Maximum) return (0, "maximum_exceeded");
        if (PreferredSupplierId is null) return (quantity, "supplier_required");
        if (!supplierActive) return (quantity, "supplier_inactive");
        return (quantity, null);
    }

    private static decimal RoundUp(decimal quantity, decimal multiple)
    {
        var remainder = quantity % multiple;
        return remainder == 0 ? quantity : quantity + (multiple - remainder);
    }
}

public sealed class PlanningBatch
{
    public Guid RequestId { get; init; }
    public Guid? ActorId { get; init; }
    public string PayloadHash { get; init; } = "";
    public DateOnly UntilDate { get; init; }
    public DateTime CreatedAtUtc { get; init; }
}

public sealed class PlanningBatchOrder
{
    public int OrderId { get; init; }
    public Guid RequestId { get; init; }
}

public sealed class PlanningBatchItem
{
    public int OrderId { get; init; }
    public Guid WarehouseId { get; init; }
    public Guid ProductId { get; init; }
    public Guid SupplierId { get; init; }
    public PartnerKind SupplierKind { get; private set; } = PartnerKind.Supplier;
    public decimal Quantity { get; init; }
    public byte[] PolicyVersion { get; init; } = [];
}

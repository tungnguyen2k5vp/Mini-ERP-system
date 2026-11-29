using System.Text.Json.Serialization;
using MiniErp.Domain.Orders;

namespace MiniErp.Application.Inventory;

public sealed record PlanningPolicyInput(
    [property: JsonRequired] decimal Minimum, [property: JsonRequired] decimal Maximum,
    [property: JsonRequired] decimal Safety, [property: JsonRequired] decimal ReorderPoint,
    [property: JsonRequired] decimal Target, [property: JsonRequired] int LeadDays,
    [property: JsonRequired] decimal MinimumOrderQuantity, [property: JsonRequired] decimal PurchaseMultiple,
    Guid? PreferredSupplierId, [property: JsonRequired] bool IsActive, string? Version);

public sealed record PlanningPolicy(decimal Minimum, decimal Maximum, decimal Safety, decimal ReorderPoint,
    decimal Target, int LeadDays, decimal MinimumOrderQuantity, decimal PurchaseMultiple, Guid? PreferredSupplierId,
    string? PreferredSupplierName, bool IsActive, string Version);

public sealed record PlanningRow(Guid WarehouseId, string WarehouseName, Guid ProductId, string Sku, string ProductName,
    Guid CategoryId, string UnitName, decimal OnHand, decimal Reserved, decimal Available, decimal OutstandingDemand,
    decimal UnreservedDemand, decimal Incoming, decimal Proposed, decimal Projected, decimal MinimumStock,
    string Severity, decimal RecommendationQuantity, string? RecommendationIssue, DateOnly? ExpectedReceiptDate,
    PlanningPolicy? Policy);

public sealed record PlanningPage(PlanningRow[] Items, int PageNumber, int PageSize, int Total,
    DateTime AsOfUtc, DateOnly BusinessDate, DateOnly UntilDate);

public sealed record PlanningSource(int OrderId, string Number, string Kind, OrderStatus Status, decimal Quantity,
    decimal ReservedQuantity, DateOnly? ExpectedDate);

public sealed record PlanningDetail(PlanningRow Row, PlanningSource[] Sources, int SourceTotal, int SourcePageNumber,
    int SourcePageSize, DateTime AsOfUtc, DateOnly BusinessDate, DateOnly UntilDate);

public sealed record PlanningOption(Guid Id, string Name, bool IsActive);
public sealed record PlanningOptions(PlanningOption[] Warehouses, PlanningOption[] Categories, PlanningOption[] Suppliers);

public sealed record PlanningDraftInput(Guid RequestId, [property: JsonRequired] DateOnly UntilDate, PlanningDraftItem[] Items);
public sealed record PlanningDraftItem(Guid WarehouseId, Guid ProductId, string ExpectedPolicyVersion, decimal ExpectedRecommendationQuantity);
public sealed record PlanningDraftOrder(int Id, string Number);
public sealed record PlanningDraftResult(Guid RequestId, PlanningDraftOrder[] Orders);

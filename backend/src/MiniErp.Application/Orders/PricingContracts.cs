namespace MiniErp.Application.Orders;

/// <summary>A base-unit price tier, applicable from its minimum quantity.</summary>
public sealed record PriceTierInput(Guid ProductId, Guid UnitId, decimal MinimumQuantity, decimal UnitPrice, decimal? UnitFactor = null);

/// <summary>Price-list fields and complete set of up to 20 price tiers. Updates require the current version.</summary>
public sealed record PriceListInput(Guid RequestId, string Code, string Name, bool IsActive, DateOnly ValidFrom,
    DateOnly? ValidUntil, int Priority, Guid? CustomerId, Guid? CustomerGroupId, PriceTierInput[] Rows, byte[]? Version);

/// <summary>A price-list header and its applicability.</summary>
public sealed record PriceListRow(Guid Id, string Code, string Name, bool IsActive, DateOnly ValidFrom,
    DateOnly? ValidUntil, int Priority, Guid? CustomerId, Guid? CustomerGroupId, byte[] Version);

/// <summary>A price-list header with its base-unit tiers.</summary>
public sealed record PriceListDetail(PriceListRow PriceList, PriceTierInput[] Rows);

/// <summary>Customer-group fields and up to 30 customer IDs. Updates require the current version.</summary>
public sealed record CustomerGroupInput(Guid RequestId, string Code, string Name, bool IsActive, Guid[] CustomerIds, byte[]? Version);

/// <summary>A customer-group header.</summary>
public sealed record CustomerGroupRow(Guid Id, string Code, string Name, bool IsActive, byte[] Version);

/// <summary>A customer-group header and its customer IDs.</summary>
public sealed record CustomerGroupDetail(CustomerGroupRow Group, Guid[] CustomerIds);

/// <summary>A product and its requested quantity in the current base unit.</summary>
public sealed record PriceRequestLine(Guid ProductId, decimal Quantity, Guid? UnitId = null);

/// <summary>Reference-price preview for up to 50 distinct products and one customer on the given date.</summary>
public sealed record PriceResolveInput(Guid CustomerId, DateOnly Date, PriceRequestLine[] Lines);

/// <summary>The applicable base-unit sale price and its source.</summary>
public sealed record ResolvedPrice(Guid ProductId, Guid UnitId, string UnitName, decimal UnitFactor, decimal ReferencePrice,
    Guid? PriceListId, string? PriceListCode, string PriceSource);

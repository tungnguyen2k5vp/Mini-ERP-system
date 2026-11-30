using MiniErp.Domain.Catalog;

namespace MiniErp.Domain.Orders;

public sealed class PriceList
{
    public Guid Id { get; init; }
    public Guid CreatedBy { get; init; }
    public string CreatePayloadHash { get; init; } = "";
    public string Code { get; set; } = "";
    public string Name { get; set; } = "";
    public bool IsActive { get; set; }
    public DateOnly ValidFrom { get; set; }
    public DateOnly? ValidUntil { get; set; }
    public int Priority { get; set; }
    public PartnerKind CustomerKind { get; private set; } = PartnerKind.Customer;
    public Guid? CustomerId { get; set; }
    public Guid? CustomerGroupId { get; set; }
    public byte[] Version { get; private set; } = [];
    public List<PriceTier> Rows { get; } = [];
}

public sealed class PriceTier
{
    public decimal UnitFactor { get; init; } = 1;
    public Guid PriceListId { get; init; }
    public Guid ProductId { get; init; }
    public LookupKind UnitKind { get; private set; } = LookupKind.Unit;
    public Guid UnitId { get; init; }
    public decimal MinimumQuantity { get; init; }
    public decimal UnitPrice { get; init; }
}

public sealed class CustomerGroup
{
    public Guid Id { get; init; }
    public Guid CreatedBy { get; init; }
    public string CreatePayloadHash { get; init; } = "";
    public string Code { get; set; } = "";
    public string Name { get; set; } = "";
    public bool IsActive { get; set; }
    public byte[] Version { get; private set; } = [];
    public List<CustomerGroupMember> Members { get; } = [];
}

public sealed class CustomerGroupMember
{
    public Guid CustomerGroupId { get; init; }
    public PartnerKind CustomerKind { get; private set; } = PartnerKind.Customer;
    public Guid CustomerId { get; init; }
}

public static class PricingRules
{
    // ponytail: One audit record has 4,000 characters. Extend structured audit storage before increasing either cap.
    public const int MaximumTiers = 20;
    public const int MaximumGroupMembers = 30;
    public const int MaximumResolveLines = 50;

    public static string Name(string? value)
    {
        var name = value?.Trim() ?? "";
        if (name.Length is 0 or > 160)
            throw ErpException.Invalid("invalid_name", "Tên cần từ 1 đến 160 ký tự.");
        return name;
    }

    public static decimal Quantity(decimal value)
    {
        if (value <= 0)
            throw ErpException.Invalid("invalid_quantity", "Số lượng cần lớn hơn 0.");
        return CatalogRules.NonNegative(value);
    }
}

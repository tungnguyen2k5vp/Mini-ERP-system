namespace MiniErp.Domain.Catalog;

public sealed class ProductUnit
{
    public Guid ProductId { get; init; }
    public Guid UnitId { get; init; }
    public LookupKind UnitKind { get; private set; } = LookupKind.Unit;
    public decimal Factor { get; set; }
    public bool IsActive { get; set; }
    public byte[] Version { get; set; } = [];
}

public sealed record UnitSelection(Guid ProductId, Guid BaseUnitId, Guid UnitId, string UnitName, decimal Factor);

public static class UnitConversion
{
    public static decimal BaseQuantity(decimal entered, decimal factor)
    {
        if (entered < -999_999_999_999m) throw ErpException.Invalid("invalid_unit_quantity", "Số lượng ngoài phạm vi cho phép.");
        CatalogRules.NonNegative(Math.Abs(entered));
        if (CatalogRules.NonNegative(factor) == 0)
            throw ErpException.Invalid("invalid_unit_factor", "Hệ số quy đổi phải lớn hơn 0.");
        decimal result;
        try { result = entered * factor; }
        catch (OverflowException) { throw ErpException.Invalid("invalid_unit_quantity", "Số lượng sau quy đổi vượt giới hạn."); }
        CatalogRules.NonNegative(Math.Abs(result));
        return result;
    }

    public static decimal BasePrice(decimal entered, decimal factor)
    {
        CatalogRules.NonNegative(entered);
        if (factor <= 0) throw ErpException.Invalid("invalid_unit_factor", "Hệ số quy đổi phải lớn hơn 0.");
        var result = CatalogRules.NonNegative(decimal.Round(entered / factor, 4, MidpointRounding.AwayFromZero));
        if (entered > 0 && result == 0)
            throw ErpException.Invalid("unit_price_precision", "Giá sau quy đổi nhỏ hơn độ chính xác 0,0001 của đơn vị cơ sở. Điều chỉnh quy cách hoặc đơn giá.");
        return result;
    }

    public static decimal EnteredPrice(decimal basePrice, decimal factor) =>
        CatalogRules.NonNegative(decimal.Round(basePrice * factor, 4, MidpointRounding.AwayFromZero));
}

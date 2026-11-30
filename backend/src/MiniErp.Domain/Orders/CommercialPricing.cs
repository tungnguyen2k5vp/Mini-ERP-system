using MiniErp.Domain.Finance;
using MiniErp.Domain.Inventory;
using System.Numerics;

namespace MiniErp.Domain.Orders;

public sealed record CommercialLine(Guid ProductId, decimal Quantity, decimal UnitPrice,
    decimal DiscountPercent = 0, decimal DiscountAmount = 0);
public sealed record CommercialAmount(Guid ProductId, decimal GrossAmount, decimal LineDiscount,
    decimal DocumentDiscount, decimal NetAmount);
public sealed record CommercialTotal(decimal GrossAmount, decimal LineDiscount, decimal DocumentDiscount,
    decimal NetAmount, CommercialAmount[] Lines);

public static class CommercialPricing
{
    public static CommercialTotal Calculate(IReadOnlyList<CommercialLine> lines, decimal discountPercent = 0,
        decimal discountAmount = 0)
    {
        if (lines.Count is < 1 or > 50 || lines.Any(x => x is null || x.ProductId == Guid.Empty) ||
            lines.Select(x => x.ProductId).Distinct().Count() != lines.Count)
            throw ErpException.Invalid("invalid_pricing_lines", "Cần từ 1 đến 50 sản phẩm khác nhau.");
        Percent(discountPercent);
        Money.Validate(discountAmount, true);
        var amounts = new List<CommercialAmount>();
        foreach (var line in lines)
        {
            StockBalance.RequirePositive(line.Quantity);
            if (line.UnitPrice < 0 || line.UnitPrice > 999_999_999_999m || decimal.Round(line.UnitPrice, 4) != line.UnitPrice ||
                decimal.Round(line.Quantity, 4) != line.Quantity)
                throw ErpException.Invalid("invalid_price_precision", "Số lượng và đơn giá cần tối đa 4 chữ số thập phân.");
            Percent(line.DiscountPercent);
            Money.Validate(line.DiscountAmount, true);
            var gross = Money.Validate(Money.Round(line.Quantity * line.UnitPrice), true);
            var discount = Money.Round(gross * line.DiscountPercent / 100) + line.DiscountAmount;
            if (discount > gross) throw ErpException.Invalid("discount_exceeds_amount", "Chiết khấu dòng vượt giá trị hàng.");
            amounts.Add(new(line.ProductId, gross, discount, 0, gross - discount));
        }
        Money.Validate(amounts.Sum(x => x.GrossAmount), true);
        var subtotal = amounts.Sum(x => x.NetAmount);
        var documentDiscount = Money.Round(subtotal * discountPercent / 100) + discountAmount;
        if (documentDiscount > subtotal)
            throw ErpException.Invalid("discount_exceeds_amount", "Chiết khấu chứng từ vượt giá trị còn lại.");
        decimal cumulative = 0, allocated = 0;
        var byProduct = new Dictionary<Guid, CommercialAmount>();
        foreach (var line in amounts.OrderBy(x => x.ProductId))
        {
            cumulative += line.NetAmount;
            var next = subtotal == 0 ? 0 : Money.Round(documentDiscount * cumulative / subtotal);
            var share = next - allocated;
            allocated = next;
            byProduct.Add(line.ProductId, line with { DocumentDiscount = share, NetAmount = line.NetAmount - share });
        }
        return new(amounts.Sum(x => x.GrossAmount), amounts.Sum(x => x.LineDiscount), documentDiscount,
            subtotal - documentDiscount, lines.Select(x => byProduct[x.ProductId]).ToArray());
    }

    public static decimal Cumulative(decimal netAmount, decimal orderedQuantity, decimal quantity)
    {
        Money.Validate(netAmount, true);
        StockBalance.RequirePositive(orderedQuantity);
        if (quantity < 0 || quantity > orderedQuantity || decimal.Round(quantity, 4) != quantity || decimal.Round(orderedQuantity, 4) != orderedQuantity)
            throw ErpException.Invalid("invalid_priced_quantity", "Số lượng tính tiền vượt số lượng chứng từ.");
        var numerator = new BigInteger(netAmount * 100) * new BigInteger(quantity * 10_000);
        var denominator = new BigInteger(orderedQuantity * 10_000);
        var cents = BigInteger.DivRem(numerator, denominator, out var remainder);
        return (decimal)(cents + (remainder * 2 >= denominator ? BigInteger.One : BigInteger.Zero)) / 100;
    }

    private static void Percent(decimal value)
    {
        if (value is < 0 or > 100 || decimal.Round(value, 2) != value)
            throw ErpException.Invalid("invalid_discount_percent", "Tỷ lệ chiết khấu từ 0 đến 100, tối đa 2 chữ số thập phân.");
    }
}

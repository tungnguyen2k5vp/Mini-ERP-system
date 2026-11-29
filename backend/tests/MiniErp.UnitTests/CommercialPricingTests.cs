using MiniErp.Domain;
using MiniErp.Domain.Orders;

namespace MiniErp.UnitTests;

public sealed class CommercialPricingTests
{
    private static readonly Guid First = new("00000000-0000-0000-0000-000000000001");
    private static readonly Guid Second = new("00000000-0000-0000-0000-000000000002");
    private static readonly Guid Third = new("00000000-0000-0000-0000-000000000003");

    [Fact]
    public void Applies_line_percentage_then_fixed_amount_then_document_discount()
    {
        var total = CommercialPricing.Calculate([new(First, 3, 100, 10, 5), new(Second, 2, 50)], 10, 1);
        Assert.Equal(400, total.GrossAmount);
        Assert.Equal(35, total.LineDiscount);
        Assert.Equal(37.5m, total.DocumentDiscount);
        Assert.Equal(327.5m, total.NetAmount);
        Assert.Equal(total.NetAmount, total.Lines.Sum(x => x.NetAmount));
        Assert.Equal(total.DocumentDiscount, total.Lines.Sum(x => x.DocumentDiscount));
    }

    [Fact]
    public void Allocates_the_last_cent_deterministically_even_when_input_lines_are_reordered()
    {
        CommercialLine[] lines = [new(First, 1, .01m), new(Second, 1, .01m), new(Third, 1, .01m)];
        var total = CommercialPricing.Calculate(lines, discountAmount: .01m);
        var reversed = CommercialPricing.Calculate(lines.Reverse().ToArray(), discountAmount: .01m);
        Assert.Equal(.02m, total.NetAmount);
        Assert.All(total.Lines, line => Assert.Equal(line, reversed.Lines.Single(x => x.ProductId == line.ProductId)));
        Assert.All(total.Lines, line => Assert.InRange(line.NetAmount, 0, line.GrossAmount));
    }

    [Fact]
    public void Partial_delivery_and_full_return_release_the_exact_snapshot_amount()
    {
        var first = CommercialPricing.Cumulative(.01m, 3, 1);
        var second = CommercialPricing.Cumulative(.01m, 3, 2) - first;
        var last = CommercialPricing.Cumulative(.01m, 3, 3) - first - second;
        Assert.Equal(new[] { 0m, .01m, 0m }, new[] { first, second, last });
        Assert.Equal(.01m, first + second + last);
        Assert.Equal(0, first + second + last - CommercialPricing.Cumulative(.01m, 3, 3));
    }

    [Theory]
    [InlineData(101, 0, 1)]
    [InlineData(-1, 0, 1)]
    [InlineData(0, 2, 1)]
    [InlineData(0, 0, 0)]
    public void Rejects_invalid_discount_and_quantity(decimal percent, decimal fixedAmount, decimal quantity) =>
        Assert.Throws<ErpException>(() => CommercialPricing.Calculate([new(First, quantity, 1, percent, fixedAmount)]));

    [Fact]
    public void Rejects_excess_document_discount_duplicate_products_and_unstorable_precision()
    {
        Assert.Throws<ErpException>(() => CommercialPricing.Calculate([new(First, 1, 1)], discountAmount: 1.01m));
        Assert.Throws<ErpException>(() => CommercialPricing.Calculate([new(First, 1, 1), new(First, 1, 1)]));
        Assert.Throws<ErpException>(() => CommercialPricing.Calculate([new(First, 1, 1.00001m)]));
        Assert.Throws<ErpException>(() => CommercialPricing.Calculate([new(First, 1.00001m, 1)]));
        Assert.Throws<ErpException>(() => CommercialPricing.Cumulative(1, 2, 3));
    }

    [Fact]
    public void Full_discount_and_free_lines_are_valid_and_never_allocate_negative_cents()
    {
        var total = CommercialPricing.Calculate([new(First, 1, 0), new(Second, 1, 1)], 100);
        Assert.Equal(0, total.NetAmount);
        Assert.All(total.Lines, line => Assert.Equal(0, line.NetAmount));
    }
}

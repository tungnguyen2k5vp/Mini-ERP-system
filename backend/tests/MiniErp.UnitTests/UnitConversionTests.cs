using MiniErp.Domain;
using MiniErp.Domain.Catalog;

namespace MiniErp.UnitTests;

public sealed class UnitConversionTests
{
    [Fact]
    public void Conversions_keep_exact_base_quantities_and_explicit_cost_rounding()
    {
        Assert.Equal(48m, UnitConversion.BaseQuantity(2, 24));
        Assert.Equal(-.25m, UnitConversion.BaseQuantity(-.5m, .5m));
        Assert.Equal(.3333m, UnitConversion.BasePrice(1, 3));
        Assert.Throws<ErpException>(() => UnitConversion.BaseQuantity(.0001m, .0001m));
        Assert.Throws<ErpException>(() => UnitConversion.BaseQuantity(999_999_999_999m, 24));
        Assert.Throws<ErpException>(() => UnitConversion.BasePrice(1, 0));
        Assert.Throws<ErpException>(() => UnitConversion.BasePrice(.0001m, 100));
    }
}

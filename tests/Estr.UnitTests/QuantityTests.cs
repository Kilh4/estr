using Estr.Kernel;

namespace Estr.UnitTests;

/// <summary>BR-MNY02: a quantity keeps at most six decimals and refuses a seventh.</summary>
public sealed class QuantityTests
{
    [Fact]
    public void Six_decimals_are_kept() =>
        Assert.Equal(1.234567m, Quantity.Of(1.234567m).Value);

    [Fact]
    public void A_seventh_decimal_is_refused()
    {
        var ex = Assert.Throws<DomainException>(() => Quantity.Of(1.2345678m));
        Assert.Equal("quantity.precision", ex.Code);
        Assert.Contains("قرّبها", ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Negative_is_allowed_for_returns_and_adjustments() =>
        Assert.Equal(-2.5m, Quantity.Of(-2.5m).Value);

    [Fact]
    public void Default_is_zero_which_is_a_valid_quantity()
    {
        Assert.Equal(0m, default(Quantity).Value);
        Assert.Equal(Quantity.Zero, default);
    }

    [Fact]
    public void The_column_limit_is_kept_and_one_step_beyond_is_refused()
    {
        Assert.Equal(Quantity.MaxMagnitude, Quantity.Of(Quantity.MaxMagnitude).Value);
        Assert.Equal("quantity.range", Assert.Throws<DomainException>(() => Quantity.Of(Quantity.MaxMagnitude + 0.000001m)).Code);
        Assert.Equal("quantity.range", Assert.Throws<DomainException>(() => Quantity.Of(-Quantity.MaxMagnitude - 0.000001m)).Code);
    }

    [Fact]
    public void Equal_values_are_equal_whatever_the_trailing_zeros() =>
        Assert.Equal(Quantity.Of(1.5m), Quantity.Of(1.500000m));
}

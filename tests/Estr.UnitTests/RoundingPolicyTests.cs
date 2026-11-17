using System.Globalization;
using Estr.Kernel;

namespace Estr.UnitTests;

/// <summary>
/// The rounding rule against what ESTR 5.0 actually returns. Expected values were recorded on 2026-11-17 by running
/// legacy/calc.js: <c>fixed(times(qty, price))</c> and <c>fixed(cents(text))</c>. Negative ties round away from zero there too.
/// </summary>
public sealed class RoundingPolicyTests
{
    [Theory]
    [InlineData("1", "2.345", "2.35")]
    [InlineData("-1", "2.345", "-2.35")]
    [InlineData("1", "-2.345", "-2.35")]
    [InlineData("3", "0.835", "2.51")]
    [InlineData("-3", "0.835", "-2.51")]
    [InlineData("1", "2.355", "2.36")]
    [InlineData("-1", "2.355", "-2.36")]
    public void Line_total_matches_legacy_calc(string quantity, string unitPrice, string expected)
    {
        var total = RoundingPolicy.LineTotal(decimal.Parse(quantity, CultureInfo.InvariantCulture), Money.Parse(unitPrice, Currency.Sar));
        Assert.Equal(expected, total.ToAmountText());
    }

    [Theory]
    [InlineData("2.345", "2.35")]
    [InlineData("-2.345", "-2.35")]
    public void Amount_rounds_half_away_from_zero(string amount, string expected) =>
        Assert.Equal(expected, Money.Parse(amount, Currency.Sar).ToAmountText());

    [Fact]
    public void Header_is_the_sum_of_rounded_lines()
    {
        // 3 × 0.835 = 2.505 → 2.51 per line; two lines → 5.02 (not 5.01 from rounding the unrounded sum 5.010)
        var line = RoundingPolicy.LineTotal(3m, Money.Parse("0.835", Currency.Sar));
        Assert.Equal("5.02", (line + line).ToAmountText());
    }

    [Fact]
    public void Money_refuses_another_currency()
    {
        var ex = Assert.Throws<DomainException>(() => Currency.Of("USD"));
        Assert.Equal("currency.unsupported", ex.Code);
    }
}

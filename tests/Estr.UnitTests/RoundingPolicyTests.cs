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
    // Rows from the archive audit, each recomputed with tools/reference-calcs/estr_ref.py line_total (2026-11-25).
    [InlineData("2.5", "10.15", "25.38")]
    [InlineData("1", "13.375", "13.38")]
    [InlineData("0.5", "2.01", "1.01")]
    [InlineData("-0.5", "2.01", "-1.01")]
    public void Line_total_matches_legacy_calc(string quantity, string unitPrice, string expected)
    {
        var total = RoundingPolicy.LineTotal(Quantity.Of(decimal.Parse(quantity, CultureInfo.InvariantCulture)), decimal.Parse(unitPrice, CultureInfo.InvariantCulture), Currency.Sar);
        Assert.Equal(expected, total.ToAmountText());
    }

    [Theory]
    [InlineData("2.345", "2.35")]
    [InlineData("-2.345", "-2.35")]
    public void Amount_rounds_half_away_from_zero(string amount, string expected) =>
        Assert.Equal(expected, Money.Parse(amount, Currency.Sar).Rounded().ToAmountText());

    [Fact]
    public void Header_is_the_sum_of_rounded_lines()
    {
        // 3 × 0.835 = 2.505 → 2.51 per line; two lines → 5.02 (not 5.01 from rounding the unrounded sum 5.010)
        var line = RoundingPolicy.LineTotal(Quantity.Of(3m), 0.835m, Currency.Sar);
        Assert.Equal("5.02", (line + line).ToAmountText());
        Assert.Equal("5.02", RoundingPolicy.SumOfLines([line, line], Currency.Sar).ToAmountText());
    }

    [Fact]
    public void Header_of_two_half_riyal_lines_is_2_02_not_2_01()
    {
        // 0.5 × 2.01 = 1.005 → 1.01 per line; the header is 1.01 + 1.01 = 2.02, whereas rounding the unrounded sum 2.010 gives 2.01
        // (estr_ref.header_total vs q2 of the unrounded sum, 2026-11-25).
        var line = RoundingPolicy.LineTotal(Quantity.Of(0.5m), 2.01m, Currency.Sar);
        Assert.Equal("1.01", line.ToAmountText());
        Assert.Equal("2.02", RoundingPolicy.SumOfLines([line, line], Currency.Sar).ToAmountText());
        Assert.Equal("2.01", Money.Of(1.005m + 1.005m, Currency.Sar).Rounded().ToAmountText());
    }

    [Fact]
    public void Sum_of_lines_is_not_the_rounding_of_the_unrounded_sum()
    {
        // two lines of 1.004 × 1 round to 1.00 each = 2.00; rounding the unrounded 2.008 would give 2.01
        var line = RoundingPolicy.LineTotal(Quantity.Of(1m), 1.004m, Currency.Sar);
        Assert.Equal("2.00", RoundingPolicy.SumOfLines([line, line], Currency.Sar).ToAmountText());
    }

    [Fact]
    public void Sum_of_no_lines_is_zero() =>
        Assert.Equal("0.00", RoundingPolicy.SumOfLines([], Currency.Sar).ToAmountText());

    [Fact]
    public void A_unit_price_with_six_decimals_is_kept_and_the_line_rounds_to_the_currency() =>
        // 1000 × 0.123456 = 123.456 → 123.46
        Assert.Equal("123.46", RoundingPolicy.LineTotal(Quantity.Of(1000m), 0.123456m, Currency.Sar).ToAmountText());

    [Fact]
    public void A_unit_price_with_seven_decimals_is_refused()
    {
        var ex = Assert.Throws<DomainException>(() => RoundingPolicy.LineTotal(Quantity.Of(1m), 0.1234567m, Currency.Sar));
        Assert.Equal("unit_price.precision", ex.Code);
        Assert.Contains("قرّبه", ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void A_unit_price_beyond_the_column_is_refused()
    {
        var ex = Assert.Throws<DomainException>(() => RoundingPolicy.LineTotal(Quantity.Of(1m), 1_000_000_000_000m, Currency.Sar));
        Assert.Equal("unit_price.range", ex.Code);
    }

    [Fact]
    public void A_line_total_beyond_the_money_range_is_refused()
    {
        var ex = Assert.Throws<DomainException>(() => RoundingPolicy.LineTotal(Quantity.Of(999_999_999_999m), 999_999_999_999m, Currency.Sar));
        Assert.Equal("money.range", ex.Code);
    }

    [Fact]
    public void Currency_code_is_matched_exactly_so_upper_case_sar_is_the_riyal()
    {
        Assert.Same(Currency.Sar, Currency.Of("SAR"));
    }

    [Theory]
    [InlineData("sar")]
    [InlineData("Sar")]
    [InlineData(" SAR")]
    [InlineData("")]
    public void Currency_code_is_case_and_space_exact_so_other_spellings_are_refused(string code)
    {
        // Currency.Of compares with StringComparison.Ordinal on purpose: the wire value is the ISO code "SAR" exactly.
        // The archive accepted "sar"; HEAD refuses it, and this test records that rule.
        var ex = Assert.Throws<DomainException>(() => Currency.Of(code));
        Assert.Equal("currency.unsupported", ex.Code);
    }

    [Fact]
    public void Money_refuses_another_currency()
    {
        var ex = Assert.Throws<DomainException>(() => Currency.Of("USD"));
        Assert.Equal("currency.unsupported", ex.Code);
    }
}

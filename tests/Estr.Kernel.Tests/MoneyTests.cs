using Estr.Kernel;
using Estr.TestHarness;

namespace Estr.Kernel.Tests;

public sealed class MoneyTests
{
    [Test]
    public void Line_total_rounds_half_up_per_line_then_sums()
    {
        // Each line: 0.5 × 2.01 = 1.005 → 1.01 (half up). Header = 1.01 + 1.01 = 2.02,
        // which differs from rounding the unrounded sum (2.010 → 2.01). The per-line rule must win.
        var line = RoundingPolicy.LineTotal(Quantity.Of(0.5m), 2.01m, Currency.Sar);
        Check.Equal("1.01 SAR", line.ToString(), "0.5 × 2.01");
        Check.Equal(-1.01m, RoundingPolicy.ToCurrency(-1.005m, Currency.Sar), "-1.005 rounds away from zero");
        var header = RoundingPolicy.SumOfLines([line, line], Currency.Sar);
        Check.Equal("2.02 SAR", header.ToString(), "header is the sum of rounded lines");
    }

    [Test]
    public void Line_total_of_quantity_with_decimals()
    {
        var line = RoundingPolicy.LineTotal(Quantity.Of(2.5m), 10.15m, Currency.Sar);
        Check.Equal("25.38 SAR", line.ToString(), "2.5 × 10.15 = 25.375 → 25.38");
    }

    [Test]
    public void Money_keeps_four_decimals_and_refuses_a_fifth()
    {
        Check.Equal("13.3750 SAR", Money.Sar(13.375m).ToString(), "unrounded intermediate keeps its decimals");
        var ex = Check.Throws<KernelRuleException>(() => Money.Sar(1.00005m), "1.00005 SAR");
        Check.Equal("money.precision", ex.Code, "error code");
    }

    [Test]
    public void Unit_price_has_six_decimals()
    {
        var line = RoundingPolicy.LineTotal(Quantity.Of(1m), 13.375m, Currency.Sar);
        Check.Equal("13.38 SAR", line.ToString(), "1 × 13.375 rounds half up");
        var micro = RoundingPolicy.LineTotal(Quantity.Of(1000m), 0.123456m, Currency.Sar);
        Check.Equal("123.46 SAR", micro.ToString(), "1000 × 0.123456 = 123.456");
        var ex = Check.Throws<KernelRuleException>(() => RoundingPolicy.LineTotal(Quantity.Of(1m), 0.1234567m, Currency.Sar), "7 decimals");
        Check.Equal("unit_price.precision", ex.Code, "error code");
    }

    [Test]
    public void Default_money_fails_loudly()
    {
        Money nothing = default;
        Check.True(!nothing.IsInitialised, "default is not initialised");
        var ex = Check.Throws<KernelRuleException>(() => _ = nothing.Currency, "currency of default");
        Check.Equal("money.uninitialised", ex.Code, "error code");
        Check.Throws<KernelRuleException>(() => _ = nothing + Money.Sar(1m), "adding to default");
        Money other = default;
        Check.True(nothing.Equals(other), "default equals default (reflexive)");
        Check.True(!nothing.Equals(Money.Sar(0m)), "default is not zero riyal");
    }

    [Test]
    public void Only_riyal_is_supported()
    {
        var ex = Check.Throws<KernelRuleException>(() => Currency.FromCode("USD"), "USD");
        Check.Equal("currency.not_supported", ex.Code, "error code");
        Check.Equal(Currency.Sar, Currency.FromCode("sar"), "sar lower case");
    }

    [Test]
    public void Text_form_has_exactly_two_decimals()
    {
        Check.Equal("1250.50 SAR", Money.Sar(1250.5m).ToString(), "text");
        Check.Equal("0.00 SAR", Money.Zero(Currency.Sar).ToString(), "zero");
    }
}

using System.Globalization;
using System.Reflection;
using Estr.Kernel;

namespace Estr.UnitTests;

/// <summary>BR-MNY01: money keeps at most four decimals and refuses a fifth; nothing is rounded behind anyone's back.</summary>
public sealed class MoneyTests
{
    // Currency.Of supports only SAR, so a second currency object for the mismatch cases is built through the private constructor.
    private static readonly Currency Usd = (Currency)typeof(Currency)
        .GetConstructors(BindingFlags.Instance | BindingFlags.NonPublic)[0]
        .Invoke(["USD", 2]);

    private static DomainException Refusal(Action act) => Assert.Throws<DomainException>(act);

    [Fact]
    public void Four_decimals_are_kept()
    {
        var m = Money.Of(13.375m, Currency.Sar);
        Assert.Equal(13.375m, m.Amount);
        Assert.Equal("13.3750 SAR", m.ToString());
        Assert.Equal("1250.50 SAR", Money.Of(1250.5m, Currency.Sar).ToString());
    }

    [Fact]
    public void A_fifth_decimal_is_refused_and_not_rounded()
    {
        var ex = Refusal(() => Money.Of(1.00005m, Currency.Sar));
        Assert.Equal("money.precision", ex.Code);
        Assert.Contains("قرّب", ex.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("1.5000")]
    [InlineData("1.50")]
    [InlineData("1.5")]
    [InlineData("-0.0001")]
    public void Trailing_zeros_and_up_to_four_decimals_are_accepted(string text) =>
        Assert.Equal(decimal.Parse(text, CultureInfo.InvariantCulture), Money.Parse(text, Currency.Sar).Amount);

    [Fact]
    public void Parse_refuses_a_fifth_decimal_and_accepts_a_legal_intermediate()
    {
        Assert.Equal("money.precision", Refusal(() => Money.Parse("10.00005", Currency.Sar)).Code);
        Assert.Equal(10.005m, Money.Parse("10.005", Currency.Sar).Amount);
    }

    [Theory]
    [InlineData("1.00000000000000000000000000004")]
    [InlineData("1.00004999999999999999999999999")]
    [InlineData("0.00005")]
    public void Parse_refuses_extra_digits_even_far_beyond_what_decimal_can_hold(string text) =>
        Assert.Equal("money.precision", Refusal(() => Money.Parse(text, Currency.Sar)).Code);

    [Fact]
    public void Parse_accepts_trailing_zeros_beyond_the_scale() =>
        Assert.Equal(1.5m, Money.Parse("1.500000000", Currency.Sar).Amount);

    [Fact]
    public void The_currency_mismatch_message_says_what_to_do_next()
    {
        var ex = Refusal(() => Money.Parse("1.00", Currency.Sar).CompareTo(Money.Of(1m, Usd)));
        Assert.Contains("حوّل", ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void The_column_limit_is_kept_and_one_step_beyond_is_refused()
    {
        Assert.Equal(Money.MaxMagnitude, Money.Of(Money.MaxMagnitude, Currency.Sar).Amount);
        Assert.Equal(-Money.MaxMagnitude, Money.Of(-Money.MaxMagnitude, Currency.Sar).Amount);
        Assert.Equal("money.range", Refusal(() => Money.Of(Money.MaxMagnitude + 0.0001m, Currency.Sar)).Code);
        Assert.Equal("money.range", Refusal(() => Money.Of(-Money.MaxMagnitude - 0.0001m, Currency.Sar)).Code);
    }

    [Fact]
    public void Adding_past_the_range_is_refused() =>
        Assert.Equal("money.range", Refusal(() => _ = Money.Of(Money.MaxMagnitude, Currency.Sar) + Money.Parse("0.0001", Currency.Sar)).Code);

    [Fact]
    public void A_null_currency_is_refused() =>
        Assert.Throws<ArgumentNullException>(() => Money.Of(1m, null!));

    [Fact]
    public void ToAmountText_refuses_an_unrounded_amount_and_Rounded_fixes_it()
    {
        var m = Money.Parse("2.345", Currency.Sar);
        Assert.False(m.IsAtCurrencyPrecision);
        Assert.Equal("money.not_rounded", Refusal(() => m.ToAmountText()).Code);
        Assert.Equal("2.35", m.Rounded().ToAmountText());
    }

    [Theory]
    [InlineData("1500", "1500.00")]
    [InlineData("1500.5", "1500.50")]
    [InlineData("1500.0000", "1500.00")]
    [InlineData("0", "0.00")]
    public void ToAmountText_gives_the_fixed_currency_decimals(string input, string expected)
    {
        var m = Money.Parse(input, Currency.Sar);
        Assert.True(m.IsAtCurrencyPrecision);
        Assert.Equal(expected, m.ToAmountText());
    }

    [Theory]
    [InlineData("2.345", "2.35")]
    [InlineData("-2.345", "-2.35")]
    [InlineData("2.3449", "2.34")]
    [InlineData("-2.3449", "-2.34")]
    [InlineData("0.005", "0.01")]
    [InlineData("-0.005", "-0.01")]
    public void Rounded_goes_half_up_away_from_zero(string input, string expected) =>
        Assert.Equal(expected, Money.Parse(input, Currency.Sar).Rounded().ToAmountText());

    [Fact]
    public void Another_currency_is_refused_on_add_subtract_and_compare()
    {
        var sar = Money.Parse("1.00", Currency.Sar);
        var other = Money.Of(1m, Usd);
        Assert.Equal("money.currency_mismatch", Refusal(() => sar.Add(other)).Code);
        Assert.Equal("money.currency_mismatch", Refusal(() => sar.Subtract(other)).Code);
        Assert.Equal("money.currency_mismatch", Refusal(() => sar.CompareTo(other)).Code);
    }

    [Fact]
    public void Equality_ignores_trailing_zeros_and_hashes_the_same()
    {
        var a = Money.Parse("1.5", Currency.Sar);
        var b = Money.Parse("1.50", Currency.Sar);
        Assert.True(a == b);
        Assert.False(a != b);
        Assert.Equal(a.GetHashCode(), b.GetHashCode());
        Assert.False(a == Money.Parse("1.51", Currency.Sar));
    }

    [Fact]
    public void Null_is_equal_only_to_null()
    {
        Money? none = null;
        Assert.True(none == null);
        Assert.False(none == Money.Zero(Currency.Sar));
        Assert.False(Money.Zero(Currency.Sar) == none);
    }

    [Fact]
    public void Arithmetic_and_ordering_work_within_one_currency()
    {
        var a = Money.Parse("10.25", Currency.Sar);
        var b = Money.Parse("0.75", Currency.Sar);
        Assert.Equal("11.00", (a + b).ToAmountText());
        Assert.Equal("9.50", (a - b).ToAmountText());
        Assert.Equal("-10.25", a.Negate().ToAmountText());
        Assert.True(a > b);
        Assert.True(b <= a);
        Assert.True(Money.Zero(Currency.Sar).IsZero);
        Assert.True(a.Negate().IsNegative);
        Assert.Equal(1, a.CompareTo(null));
    }

    [Theory]
    [InlineData("1e5")]
    [InlineData("1E5")]
    [InlineData("1.5e-2")]
    [InlineData(" 1.50")]
    [InlineData("1.50 ")]
    [InlineData("\t1.50")]
    [InlineData("1.50\0")]
    [InlineData("\0")]
    [InlineData("")]
    [InlineData("-")]
    [InlineData("1.")]
    [InlineData(".5")]
    [InlineData("1,500.00")]
    [InlineData("1 500")]
    [InlineData("١٥٠٠")]
    [InlineData("0x10")]
    [InlineData("--1")]
    [InlineData("NaN")]
    [InlineData("Infinity")]
    public void Parse_refuses_every_non_plain_form_as_money_format_never_a_format_exception(string text)
    {
        var ex = Refusal(() => Money.Parse(text, Currency.Sar));
        Assert.Equal("money.format", ex.Code);
        Assert.Contains("أرقامًا إنجليزية", ex.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("\0", ex.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("1000000000000000")]
    [InlineData("-1000000000000000.00")]
    [InlineData("99999999999999999999999999999999")]
    [InlineData("79228162514264337593543950336")]
    public void Parse_refuses_overlong_digits_as_money_range_never_an_overflow_exception(string text) =>
        Assert.Equal("money.range", Refusal(() => Money.Parse(text, Currency.Sar)).Code);

    [Fact]
    public void Parse_refuses_text_longer_than_its_limit_before_reading_it() =>
        Assert.Equal("money.format", Refusal(() => Money.Parse("1." + new string('0', Money.MaxTextLength), Currency.Sar)).Code);

    [Theory]
    [InlineData("999999999999999.9999", "999999999999999.9999")]
    [InlineData("000000000000000000001.25", "1.25")]
    [InlineData("+7", "7")]
    [InlineData("-0.0001", "-0.0001")]
    public void Parse_accepts_the_plain_form_up_to_the_limits(string text, string expected) =>
        Assert.Equal(decimal.Parse(expected, CultureInfo.InvariantCulture), Money.Parse(text, Currency.Sar).Amount);

    [Fact]
    public void Every_ordering_operator_refuses_a_missing_amount_on_either_side_and_equality_stays_null_safe()
    {
        var one = Money.Parse("1.00", Currency.Sar);
        Money? none = null;
        Money? missing = null;
        var cases = new Func<bool>[]
        {
            () => one < none, () => one > none, () => one <= none, () => one >= none,
            () => none < one, () => none > one, () => none <= one, () => none >= one,
            () => none < missing, () => none >= missing,
        };
        foreach (var compare in cases)
        {
            Assert.Equal("money.missing", Refusal(() => compare()).Code);
        }

        Assert.False(one == none);
        Assert.True(one != none);
        Assert.Equal(1, one.CompareTo(null));
    }
}

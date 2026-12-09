using System.Globalization;

namespace Estr.Kernel;

/// <summary>
/// An amount with its currency (BR-MNY01). Immutable, a class so that <c>default</c> is <c>null</c>, never "zero of an unknown currency";
/// <c>default(Money)</c> is a build error (analyzer ESTR0001). Holds at most <see cref="Scale"/> decimals: a longer amount is refused, not rounded.
/// No implicit conversions to or from <see cref="decimal"/>; use <see cref="Of"/>.
/// </summary>
public sealed class Money : IEquatable<Money>, IComparable<Money>
{
    /// <summary>Decimals kept (numeric(19,4)).</summary>
    public const int Scale = 4;

    /// <summary>Largest magnitude: 15 integer digits and 4 decimals, which is exactly the numeric(19,4) column limit.</summary>
    public const decimal MaxMagnitude = 999_999_999_999_999.9999m;

    private const decimal ScaleUnit = 0.0001m;

    private Money(decimal amount, Currency currency)
    {
        Amount = amount;
        Currency = currency;
    }

    public decimal Amount { get; }

    public Currency Currency { get; }

    /// <summary>The amount has no more decimals than its currency, so it can be written on a wire or a statement as is.</summary>
    public bool IsAtCurrencyPrecision => Amount % CurrencyUnit(Currency) == 0m;

    public bool IsZero => Amount == 0m;

    public bool IsNegative => Amount < 0m;

    public static Money Of(decimal amount, Currency currency)
    {
        ArgumentNullException.ThrowIfNull(currency);
        if (amount % ScaleUnit != 0m)
        {
            throw new DomainException("money.precision", $"المبلغ {amount.ToString(CultureInfo.InvariantCulture)} فيه أكثر من {Scale} خانات عشرية. قرّبه بسياسة التقريب ثم أعد المحاولة.");
        }

        if (amount > MaxMagnitude || amount < -MaxMagnitude)
        {
            throw new DomainException("money.range", "المبلغ أكبر من الحد الذي يقبله النظام. راجع الرقم المدخل.");
        }

        return new Money(amount, currency);
    }

    public static Money Zero(Currency currency) => Of(0m, currency);

    /// <summary>Longest text <see cref="Parse"/> reads; anything longer is refused before it is looked at.</summary>
    public const int MaxTextLength = 64;

    /// <summary>
    /// Parses the text form used in contracts and golden cases ("1500.00"). Never a JSON number. The text is an optional sign,
    /// ASCII digits, and optionally a point followed by digits: no spaces, no exponent, no group separators, no other character.
    /// Every refusal is a <see cref="DomainException"/> (<c>money.format</c>, <c>money.range</c>, <c>money.precision</c>), never
    /// a <see cref="FormatException"/> or an <see cref="OverflowException"/>.
    /// </summary>
    public static Money Parse(string amount, Currency currency)
    {
        ArgumentNullException.ThrowIfNull(amount);
        ArgumentNullException.ThrowIfNull(currency);
        var (negative, whole, fraction) = SplitAmountText(amount);
        if (whole.Length > 15)
        {
            throw new DomainException("money.range", $"المبلغ «{Shown(amount)}» أكبر من الحد الذي يقبله النظام (15 خانة قبل الفاصلة). راجع الرقم المدخل.");
        }

        // Refused on the text itself: decimal.Parse would round digits beyond 28 decimals before any remainder test saw them.
        if (fraction.Length > Scale && fraction[Scale..].Any(c => c != '0'))
        {
            throw new DomainException("money.precision", $"المبلغ «{Shown(amount)}» فيه أكثر من {Scale} خانات عشرية. قرّبه بسياسة التقريب ثم أعد المحاولة.");
        }

        var kept = fraction.Length > Scale ? fraction[..Scale] : fraction;
        var text = (negative ? "-" : string.Empty) + whole + (kept.Length > 0 ? "." + kept : string.Empty);
        return Of(decimal.Parse(text, NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture), currency);
    }

    /// <summary>Half up, ties away from zero, to the decimals of the currency (constitution 2).</summary>
    public Money Rounded() => Of(RoundingPolicy.RoundAmount(Amount, Currency), Currency);

    public Money Add(Money other) => Of(Amount + SameCurrency(other).Amount, Currency);

    public Money Subtract(Money other) => Of(Amount - SameCurrency(other).Amount, Currency);

    public Money Negate() => Of(-Amount, Currency);

    /// <summary>
    /// The contract text form: fixed decimals of the currency, invariant culture. Strict: an amount with more decimals than
    /// the currency is refused (<c>money.not_rounded</c>); call <see cref="Rounded"/> first, on purpose.
    /// </summary>
    public string ToAmountText() =>
        IsAtCurrencyPrecision
            ? Amount.ToString("F" + Currency.MinorUnits.ToString(CultureInfo.InvariantCulture), CultureInfo.InvariantCulture)
            : throw new DomainException("money.not_rounded", $"المبلغ {Amount.ToString(CultureInfo.InvariantCulture)} فيه خانات أكثر من {Currency.Code}. قرّبه بسياسة التقريب قبل عرضه أو إرساله.");

    /// <summary>Diagnostic text that shows every kept decimal ("13.3750 SAR"). Not for wires; use <see cref="ToAmountText"/>.</summary>
    public override string ToString() =>
        Amount.ToString("F" + (IsAtCurrencyPrecision ? Currency.MinorUnits : Scale).ToString(CultureInfo.InvariantCulture), CultureInfo.InvariantCulture) + " " + Currency.Code;

    public bool Equals(Money? other) => other is not null && Amount == other.Amount && Currency == other.Currency;

    public override bool Equals(object? obj) => obj is Money m && Equals(m);

    public override int GetHashCode() => HashCode.Combine(Amount, Currency);

    public int CompareTo(Money? other) => other is null ? 1 : Amount.CompareTo(SameCurrency(other).Amount);

    public static Money operator +(Money left, Money right) => left.Add(right);

    public static Money operator -(Money left, Money right) => left.Subtract(right);

    public static bool operator ==(Money? left, Money? right) => left is null ? right is null : left.Equals(right);

    public static bool operator !=(Money? left, Money? right) => !(left == right);

    // Ordering with a missing amount has no answer: every ordering operator refuses null on either side (money.missing), so
    // "x < null" is never quietly false and "null < x" never a NullReferenceException. Equality stays null-safe (== above), and
    // CompareTo keeps the IComparable contract (anything is greater than null) for sorting.
    public static bool operator <(Money? left, Money? right) => Compare(left, right) < 0;

    public static bool operator >(Money? left, Money? right) => Compare(left, right) > 0;

    public static bool operator <=(Money? left, Money? right) => Compare(left, right) <= 0;

    public static bool operator >=(Money? left, Money? right) => Compare(left, right) >= 0;

    private static int Compare(Money? left, Money? right) =>
        left is null || right is null
            ? throw new DomainException("money.missing", "لا يُقارن مبلغ بمبلغ غير مذكور. أدخل المبلغين ثم أعد المحاولة.")
            : left.CompareTo(right);

    /// <summary>Splits "-1234.50" into its sign, whole digits without leading zeros, and fraction digits; anything else is money.format.</summary>
    private static (bool Negative, string Whole, string Fraction) SplitAmountText(string amount)
    {
        if (amount.Length is 0 or > MaxTextLength)
        {
            throw new DomainException("money.format", $"اكتب المبلغ أرقامًا إنجليزية بفاصلة عشرية نقطة (مثل 1500.00)، حتى {MaxTextLength} حرفًا.");
        }

        var sign = amount[0] is '-' or '+' ? 1 : 0;
        var point = amount.IndexOf('.', StringComparison.Ordinal);
        var whole = point < 0 ? amount[sign..] : amount[sign..point];
        var fraction = point < 0 ? string.Empty : amount[(point + 1)..];
        if (whole.Length == 0 || !whole.All(char.IsAsciiDigit) || (point >= 0 && (fraction.Length == 0 || !fraction.All(char.IsAsciiDigit))))
        {
            throw new DomainException("money.format", $"المبلغ «{Shown(amount)}» ليس رقمًا مقبولًا. اكتبه أرقامًا إنجليزية بلا مسافات ولا أس ولا فواصل آلاف، بفاصلة عشرية نقطة (مثل 1500.00).");
        }

        var trimmed = whole.TrimStart('0');
        return (amount[0] == '-', trimmed.Length == 0 ? "0" : trimmed, fraction);
    }

    /// <summary>The text as it may be echoed in a message: control characters (NUL included) shown as '?'.</summary>
    private static string Shown(string amount) => new(amount.Select(c => char.IsControl(c) ? '?' : c).ToArray());

    private static decimal CurrencyUnit(Currency currency) => new(1, 0, 0, false, (byte)currency.MinorUnits);

    private Money SameCurrency(Money other)
    {
        ArgumentNullException.ThrowIfNull(other);
        return other.Currency == Currency
            ? other
            : throw new DomainException("money.currency_mismatch", $"لا يمكن الجمع أو الطرح أو المقارنة بين {Currency.Code} و{other.Currency.Code}. حوّل المبلغين إلى عملة واحدة ثم أعد المحاولة.");
    }
}

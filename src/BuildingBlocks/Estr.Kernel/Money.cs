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

    /// <summary>Parses the text form used in contracts and golden cases ("1500.00"). Never a JSON number. More than <see cref="Scale"/> decimals is refused.</summary>
    public static Money Parse(string amount, Currency currency)
    {
        ArgumentNullException.ThrowIfNull(amount);
        // decimal.Parse rounds beyond 28 decimals before any remainder test could see them, so refuse on the text itself.
        var point = amount.IndexOf('.', StringComparison.Ordinal);
        if (point >= 0 && amount.Length - point - 1 > Scale && amount[(point + 1 + Scale)..].Any(c => c != '0'))
        {
            throw new DomainException("money.precision", $"المبلغ «{amount}» فيه أكثر من {Scale} خانات عشرية. قرّبه بسياسة التقريب ثم أعد المحاولة.");
        }

        return Of(decimal.Parse(amount, NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture), currency);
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

    public static bool operator <(Money left, Money right) => left.CompareTo(right) < 0;

    public static bool operator >(Money left, Money right) => left.CompareTo(right) > 0;

    public static bool operator <=(Money left, Money right) => left.CompareTo(right) <= 0;

    public static bool operator >=(Money left, Money right) => left.CompareTo(right) >= 0;

    private static decimal CurrencyUnit(Currency currency) => new(1, 0, 0, false, (byte)currency.MinorUnits);

    private Money SameCurrency(Money other)
    {
        ArgumentNullException.ThrowIfNull(other);
        return other.Currency == Currency
            ? other
            : throw new DomainException("money.currency_mismatch", $"لا يمكن الجمع أو الطرح أو المقارنة بين {Currency.Code} و{other.Currency.Code}. حوّل المبلغين إلى عملة واحدة ثم أعد المحاولة.");
    }
}

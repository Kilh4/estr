using System.Globalization;

namespace Estr.Kernel;

/// <summary>
/// An amount with its currency. Immutable, a class so that <c>default</c> cannot produce a currency-less value.
/// No implicit conversions to or from <see cref="decimal"/>; use <see cref="Of"/>.
/// </summary>
public sealed class Money : IEquatable<Money>, IComparable<Money>
{
    private Money(decimal amount, Currency currency)
    {
        Amount = amount;
        Currency = currency;
    }

    public decimal Amount { get; }

    public Currency Currency { get; }

    public static Money Of(decimal amount, Currency currency)
    {
        ArgumentNullException.ThrowIfNull(currency);
        return new Money(amount, currency);
    }

    public static Money Zero(Currency currency) => Of(0m, currency);

    /// <summary>Parses the text form used in contracts and golden cases ("1500.00"). Never a JSON number.</summary>
    public static Money Parse(string amount, Currency currency) =>
        Of(decimal.Parse(amount, NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture), currency);

    public Money Rounded() => Of(RoundingPolicy.RoundAmount(Amount, Currency), Currency);

    public Money Add(Money other) => Of(Amount + SameCurrency(other).Amount, Currency);

    public Money Subtract(Money other) => Of(Amount - SameCurrency(other).Amount, Currency);

    public Money Multiply(decimal factor) => Of(Amount * factor, Currency);

    public Money Negate() => Of(-Amount, Currency);

    public bool IsZero => Amount == 0m;

    public bool IsNegative => Amount < 0m;

    /// <summary>The contract text form: fixed decimals of the currency, invariant culture.</summary>
    public string ToAmountText() => Rounded().Amount.ToString("F" + Currency.MinorUnits.ToString(CultureInfo.InvariantCulture), CultureInfo.InvariantCulture);

    public override string ToString() => $"{ToAmountText()} {Currency.Code}";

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

    private Money SameCurrency(Money other)
    {
        ArgumentNullException.ThrowIfNull(other);
        return other.Currency == Currency
            ? other
            : throw new DomainException("money.currency_mismatch", $"لا يمكن جمع {Currency.Code} مع {other.Currency.Code}.");
    }
}

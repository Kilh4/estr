namespace Estr.Kernel;

/// <summary>
/// An amount with its currency, stored as numeric(19,4) (target-architecture §7). Immutable.
/// Totals are rounded to the currency's minor units by <see cref="RoundingPolicy"/>; intermediate
/// amounts may carry up to <see cref="Scale"/> decimals. Never built implicitly from <see cref="decimal"/>.
/// <c>default(Money)</c> has no currency and every operation on it throws, so a forgotten
/// initialisation fails loudly instead of meaning "zero of an unknown currency".
/// (The build-time analyzer that forbids <c>default(Money)</c> is TD-002.)
/// </summary>
public readonly struct Money : IEquatable<Money>, IComparable<Money>
{
    /// <summary>Storage precision of every amount: numeric(19,4).</summary>
    public const int Scale = 4;

    private readonly Currency? _currency;

    private Money(decimal amount, Currency currency)
    {
        Amount = amount;
        _currency = currency;
    }

    public decimal Amount { get; }

    public Currency Currency => _currency ?? throw Uninitialised();

    public bool IsInitialised => _currency is not null;

    public static Money Of(decimal amount, Currency currency)
    {
        ArgumentNullException.ThrowIfNull(currency);
        if (decimal.Round(amount, Scale) != amount)
        {
            throw new KernelRuleException(
                "money.precision",
                $"المبلغ {amount} فيه أكثر من {Scale} خانات عشرية. قرّبه بسياسة التقريب (RoundingPolicy) ثم أعد المحاولة.");
        }

        return new Money(amount, currency);
    }

    public static Money Sar(decimal amount) => Of(amount, Currency.Sar);

    public static Money Zero(Currency currency) => Of(0m, currency);

    public static Money operator +(Money left, Money right) => left.Add(right);

    public static Money operator -(Money left, Money right) => left.Subtract(right);

    public static bool operator ==(Money left, Money right) => left.Equals(right);

    public static bool operator !=(Money left, Money right) => !left.Equals(right);

    public static bool operator <(Money left, Money right) => left.CompareTo(right) < 0;

    public static bool operator >(Money left, Money right) => left.CompareTo(right) > 0;

    public static bool operator <=(Money left, Money right) => left.CompareTo(right) <= 0;

    public static bool operator >=(Money left, Money right) => left.CompareTo(right) >= 0;

    public Money Add(Money other)
    {
        EnsureSameCurrency(other);
        return new Money(Amount + other.Amount, Currency);
    }

    public Money Subtract(Money other)
    {
        EnsureSameCurrency(other);
        return new Money(Amount - other.Amount, Currency);
    }

    public Money Negate() => new(-Amount, Currency);

    public int CompareTo(Money other)
    {
        EnsureSameCurrency(other);
        return Amount.CompareTo(other.Amount);
    }

    /// <summary>Two uninitialised values are equal to each other (reflexive), and never equal to an initialised one.</summary>
    public bool Equals(Money other)
        => !IsInitialised || !other.IsInitialised
            ? IsInitialised == other.IsInitialised
            : Amount == other.Amount && Currency.Equals(other.Currency);

    public override bool Equals(object? obj) => obj is Money other && Equals(other);

    public override int GetHashCode() => HashCode.Combine(Amount, _currency);

    /// <summary>
    /// Invariant text with at least the currency's decimals, e.g. "1250.50 SAR"; an unrounded intermediate keeps
    /// its extra decimals ("13.3750 SAR" stays visible, never silently shortened). Golden cases compare amounts as text.
    /// </summary>
    public override string ToString()
    {
        if (!IsInitialised)
        {
            return "<uninitialised Money>";
        }

        var decimals = Math.Max(Currency.MinorUnits, decimal.Round(Amount, Currency.MinorUnits) == Amount ? 0 : Scale);
        return string.Create(System.Globalization.CultureInfo.InvariantCulture, $"{Amount.ToString("F" + decimals, System.Globalization.CultureInfo.InvariantCulture)} {Currency.Code}");
    }

    private static KernelRuleException Uninitialised()
        => new("money.uninitialised", "مبلغ بلا عملة (default(Money)). أنشئ المبلغ بـ Money.Of مع عملته.");

    private void EnsureSameCurrency(Money other)
    {
        if (!Currency.Equals(other.Currency))
        {
            throw new KernelRuleException(
                "money.currency_mismatch",
                $"لا يُجمع مبلغ بالعملة {Currency.Code} مع مبلغ بالعملة {other.Currency.Code}. حوّل أحدهما بسعر صرف مؤرخ أولًا.");
        }
    }
}

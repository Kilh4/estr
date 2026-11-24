namespace Estr.Kernel;

/// <summary>
/// The single rounding rule of ESTR (constitution 2, target-architecture §7):
/// half up (away from zero), per line, then the rounded lines are summed.
/// </summary>
public static class RoundingPolicy
{
    public static decimal ToCurrency(decimal value, Currency currency)
    {
        ArgumentNullException.ThrowIfNull(currency);
        return Math.Round(value, currency.MinorUnits, MidpointRounding.AwayFromZero);
    }

    /// <summary>Precision of a unit price: numeric(19,6) (target-architecture §7).</summary>
    public const int UnitPriceScale = 6;

    /// <summary>Line total = quantity × unit price (up to 6 decimals), rounded half up to the currency.</summary>
    public static Money LineTotal(Quantity quantity, decimal unitPrice, Currency currency)
    {
        ArgumentNullException.ThrowIfNull(currency);
        if (decimal.Round(unitPrice, UnitPriceScale) != unitPrice)
        {
            throw new KernelRuleException(
                "unit_price.precision",
                $"سعر الوحدة {unitPrice} فيه أكثر من {UnitPriceScale} خانات عشرية. قرّبه ثم أعد الإدخال.");
        }

        return Money.Of(ToCurrency(quantity.Value * unitPrice, currency), currency);
    }

    /// <summary>Header total = sum of already-rounded line totals.</summary>
    public static Money SumOfLines(IEnumerable<Money> roundedLines, Currency currency)
    {
        ArgumentNullException.ThrowIfNull(roundedLines);
        var total = Money.Zero(currency);
        foreach (var line in roundedLines)
        {
            total += line;
        }

        return total;
    }
}

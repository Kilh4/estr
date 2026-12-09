using System.Globalization;

namespace Estr.Kernel;

/// <summary>
/// The single rounding rule (constitution 2, BR-MNY04): half up, per line, then add the rounded lines.
/// "Half up" means ties go away from zero, as Python's ROUND_HALF_UP in tools/reference-calcs/estr_ref.py.
/// Legacy calc.js does the same for negative ties (recorded in tests/Estr.UnitTests/RoundingPolicyTests.cs).
/// </summary>
public static class RoundingPolicy
{
    /// <summary>Decimals a unit price may carry (BR-MNY03, numeric(19,6)). A rule, not a type: see docs/business-rules/money.md.</summary>
    public const int UnitPriceScale = 6;

    /// <summary>Largest unit price: 12 integer digits and 6 decimals (the column numeric(19,6) holds 13, so this is one digit stricter); also keeps quantity × price inside decimal.</summary>
    public const decimal UnitPriceMaxMagnitude = 999_999_999_999.999999m;

    private const decimal UnitPriceUnit = 0.000001m;

    public static decimal RoundAmount(decimal value, Currency currency) =>
        Math.Round(value, currency.MinorUnits, MidpointRounding.AwayFromZero);

    public static decimal Round(decimal value, int decimals) =>
        Math.Round(value, decimals, MidpointRounding.AwayFromZero);

    /// <summary>Line total = quantity × unit price, rounded half up to the currency, per line (BR-MNY04, target-architecture §7).</summary>
    public static Money LineTotal(Quantity quantity, decimal unitPrice, Currency currency)
    {
        ArgumentNullException.ThrowIfNull(currency);
        if (unitPrice % UnitPriceUnit != 0m)
        {
            throw new DomainException("unit_price.precision", $"سعر الوحدة {unitPrice.ToString(CultureInfo.InvariantCulture)} فيه أكثر من {UnitPriceScale} خانات عشرية. قرّبه ثم أعد المحاولة.");
        }

        if (unitPrice > UnitPriceMaxMagnitude || unitPrice < -UnitPriceMaxMagnitude)
        {
            throw new DomainException("unit_price.range", "سعر الوحدة أكبر من الحد الذي يقبله النظام. راجع الرقم المدخل.");
        }

        return Money.Of(RoundAmount(quantity.Value * unitPrice, currency), currency);
    }

    /// <summary>The header of a document is the sum of its rounded lines, never the rounding of the unrounded sum (constitution 2).</summary>
    public static Money SumOfLines(IEnumerable<Money> lines, Currency currency)
    {
        ArgumentNullException.ThrowIfNull(lines);
        var total = Money.Zero(currency);
        foreach (var line in lines)
        {
            ArgumentNullException.ThrowIfNull(line);
            total += line;
        }

        return total;
    }
}

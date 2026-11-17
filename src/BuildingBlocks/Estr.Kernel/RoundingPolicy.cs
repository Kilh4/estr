namespace Estr.Kernel;

/// <summary>
/// The single rounding rule (constitution 2): half up, per line, then add the rounded lines.
/// "Half up" means ties go away from zero, as Python's ROUND_HALF_UP in tools/reference-calcs/estr_ref.py.
/// Legacy calc.js does the same for negative ties (recorded in tests/Estr.UnitTests/RoundingPolicyTests.cs).
/// </summary>
public static class RoundingPolicy
{
    public static decimal RoundAmount(decimal value, Currency currency) =>
        Math.Round(value, currency.MinorUnits, MidpointRounding.AwayFromZero);

    public static decimal Round(decimal value, int decimals) =>
        Math.Round(value, decimals, MidpointRounding.AwayFromZero);

    /// <summary>Line total = quantity × unit price, rounded to the currency (target-architecture §7).</summary>
    public static Money LineTotal(decimal quantity, Money unitPrice) =>
        Money.Of(RoundAmount(quantity * unitPrice.Amount, unitPrice.Currency), unitPrice.Currency);
}

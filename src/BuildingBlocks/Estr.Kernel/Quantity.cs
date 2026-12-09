using System.Globalization;

namespace Estr.Kernel;

/// <summary>
/// A quantity with at most <see cref="Scale"/> decimals (BR-MNY02, numeric(19,6)). A longer quantity is refused, not rounded.
/// Negative is allowed (returns, adjustments). <c>default</c> is zero, which is a valid quantity, so a struct is safe here.
/// No unit of measure: that belongs to Inventory. No implicit conversions.
/// </summary>
public readonly record struct Quantity
{
    public const int Scale = 6;

    /// <summary>Largest magnitude: 12 integer digits and 6 decimals. The column numeric(19,6) holds 13 integer digits, so this is deliberately one digit stricter.</summary>
    public const decimal MaxMagnitude = 999_999_999_999.999999m;

    private const decimal ScaleUnit = 0.000001m;

    private Quantity(decimal value)
    {
        Value = value;
    }

    public static Quantity Zero => default;

    public decimal Value { get; }

    public static Quantity Of(decimal value)
    {
        if (value % ScaleUnit != 0m)
        {
            throw new DomainException("quantity.precision", $"الكمية {value.ToString(CultureInfo.InvariantCulture)} فيها أكثر من {Scale} خانات عشرية. قرّبها ثم أعد المحاولة.");
        }

        if (value > MaxMagnitude || value < -MaxMagnitude)
        {
            throw new DomainException("quantity.range", "الكمية أكبر من الحد الذي يقبله النظام. راجع الرقم المدخل.");
        }

        return new Quantity(value);
    }

    public override string ToString() => Value.ToString(CultureInfo.InvariantCulture);
}

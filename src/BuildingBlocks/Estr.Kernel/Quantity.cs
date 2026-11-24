namespace Estr.Kernel;

/// <summary>A quantity with up to 6 decimals (numeric(19,6), target-architecture §7).</summary>
public readonly record struct Quantity
{
    public const int Scale = 6;

    private Quantity(decimal value) => Value = value;

    public decimal Value { get; }

    public static Quantity Of(decimal value)
    {
        if (decimal.Round(value, Scale) != value)
        {
            throw new KernelRuleException("quantity.precision", $"الكمية {value} فيها أكثر من {Scale} خانات عشرية. قرّبها إلى {Scale} خانات ثم أعد الإدخال.");
        }

        return new Quantity(value);
    }
}

namespace Estr.Kernel;

/// <summary>
/// ISO 4217 currency. ESTR is decided to work in Saudi riyal only (MASTER-PROMPT decision 13),
/// but every amount still carries its currency so a second one can be added without a rewrite.
/// </summary>
public sealed class Currency : IEquatable<Currency>
{
    public static readonly Currency Sar = new("SAR", 2);

    private Currency(string code, int minorUnits)
    {
        Code = code;
        MinorUnits = minorUnits;
    }

    public string Code { get; }

    /// <summary>Number of decimal places of the currency (SAR: 2, halala).</summary>
    public int MinorUnits { get; }

    public static Currency FromCode(string code)
    {
        ArgumentNullException.ThrowIfNull(code);
        return code.ToUpperInvariant() switch
        {
            "SAR" => Sar,
            _ => throw new KernelRuleException("currency.not_supported", $"العملة {code} غير مدعومة. النظام يعمل بالريال السعودي (SAR) فقط."),
        };
    }

    public bool Equals(Currency? other) => other is not null && string.Equals(Code, other.Code, StringComparison.Ordinal);

    public override bool Equals(object? obj) => obj is Currency other && Equals(other);

    public override int GetHashCode() => StringComparer.Ordinal.GetHashCode(Code);

    public override string ToString() => Code;
}

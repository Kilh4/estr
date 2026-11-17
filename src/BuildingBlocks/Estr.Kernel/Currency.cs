namespace Estr.Kernel;

/// <summary>An ISO 4217 currency. ESTR works in Saudi riyals only (MASTER-PROMPT decision 13).</summary>
public sealed class Currency : IEquatable<Currency>
{
    public static readonly Currency Sar = new("SAR", 2);

    private Currency(string code, int minorUnits)
    {
        Code = code;
        MinorUnits = minorUnits;
    }

    public string Code { get; }

    /// <summary>Digits after the decimal point for an amount (halalas for SAR).</summary>
    public int MinorUnits { get; }

    public static Currency Of(string code) =>
        string.Equals(code, Sar.Code, StringComparison.Ordinal)
            ? Sar
            : throw new DomainException("currency.unsupported", $"العملة «{code}» غير مدعومة. النظام يعمل بالريال السعودي (SAR) فقط.");

    public bool Equals(Currency? other) => other is not null && string.Equals(Code, other.Code, StringComparison.Ordinal);

    public override bool Equals(object? obj) => obj is Currency c && Equals(c);

    public override int GetHashCode() => StringComparer.Ordinal.GetHashCode(Code);

    public override string ToString() => Code;

    public static bool operator ==(Currency? left, Currency? right) => left is null ? right is null : left.Equals(right);

    public static bool operator !=(Currency? left, Currency? right) => !(left == right);
}

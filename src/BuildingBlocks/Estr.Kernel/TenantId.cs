namespace Estr.Kernel;

/// <summary>A subscriber (tenant). Every query runs inside exactly one (constitution 9).</summary>
public readonly record struct TenantId(Guid Value)
{
    public bool IsEmpty => Value == Guid.Empty;

    public Guid Require() =>
        IsEmpty ? throw new InvalidOperationException("No tenant context: every query runs inside one tenant (constitution 9).") : Value;

    public override string ToString() => Value.ToString("D");
}

namespace Estr.Kernel;

/// <summary>A broken kernel invariant. <see cref="Code"/> is stable for clients; the message is Arabic and says what to do.</summary>
public sealed class KernelRuleException : Exception
{
    public KernelRuleException()
    {
        Code = "kernel.rule";
    }

    public KernelRuleException(string message)
        : base(message)
    {
        Code = "kernel.rule";
    }

    public KernelRuleException(string message, Exception innerException)
        : base(message, innerException)
    {
        Code = "kernel.rule";
    }

    public KernelRuleException(string code, string message)
        : base(message)
    {
        Code = code;
    }

    public string Code { get; }
}

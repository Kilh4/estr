namespace Estr.Kernel;

/// <summary>
/// A business rule refused the request. <see cref="Code"/> is stable for clients; the message is Arabic and says what to do next.
/// </summary>
public sealed class DomainException : Exception
{
    public DomainException(string code, string message)
        : base(message)
    {
        Code = code;
    }

    public DomainException()
        : this("domain.error", "تعذّر تنفيذ الطلب.")
    {
    }

    public DomainException(string message)
        : this("domain.error", message)
    {
    }

    public DomainException(string message, Exception innerException)
        : base(message, innerException)
    {
        Code = "domain.error";
    }

    public string Code { get; } = "domain.error";
}

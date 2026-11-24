using Estr.Kernel;

namespace Estr.Ping.Domain;

/// <summary>A trivial record that proves a command travels through every layer (walking skeleton).</summary>
public sealed class PingEntry
{
    public const int MaxMessageLength = 200;

    private PingEntry(Guid id, string message, string createdBy, DateTimeOffset createdAt)
    {
        Id = id;
        Message = message;
        CreatedBy = createdBy;
        CreatedAt = createdAt;
    }

    public Guid Id { get; }

    public string Message { get; }

    public string CreatedBy { get; }

    public DateTimeOffset CreatedAt { get; }

    public static PingEntry Create(Guid id, string message, string createdBy, DateTimeOffset createdAt)
    {
        if (string.IsNullOrWhiteSpace(message))
        {
            throw new KernelRuleException("ping.message_required", "اكتب نص الرسالة ثم أعد الإرسال.");
        }

        var trimmed = message.Trim();
        if (trimmed.Length > MaxMessageLength)
        {
            throw new KernelRuleException("ping.message_too_long", $"الرسالة أطول من {MaxMessageLength} حرف. اختصرها ثم أعد الإرسال.");
        }

        ArgumentException.ThrowIfNullOrWhiteSpace(createdBy);
        return new PingEntry(id, trimmed, createdBy, createdAt);
    }
}

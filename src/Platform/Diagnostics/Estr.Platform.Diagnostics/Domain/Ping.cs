using Estr.Kernel;

namespace Estr.Platform.Diagnostics.Domain;

/// <summary>A trivial record that proves the layers are connected. Immutable once created.</summary>
public sealed class Ping
{
    public const int MaxMessageLength = 200;

    private Ping(Guid id, string message, string createdBy, DateTime createdAt)
    {
        Id = id;
        Message = message;
        CreatedBy = createdBy;
        CreatedAt = createdAt;
    }

    public Guid Id { get; }

    public string Message { get; }

    public string CreatedBy { get; }

    public DateTime CreatedAt { get; }

    public static Ping Create(string? message, string createdBy, DateTime createdAtUtc)
    {
        var text = message?.Trim() ?? string.Empty;
        if (text.Length is 0 or > MaxMessageLength)
        {
            throw new DomainException("diagnostics.ping.message_invalid", $"نص الإشارة مطلوب، ولا يزيد عن {MaxMessageLength} حرف. اكتب نصًا قصيرًا وأعد الإرسال.");
        }

        return new Ping(Guid.CreateVersion7(new DateTimeOffset(createdAtUtc)), text, createdBy, createdAtUtc);
    }

    public static Ping Restore(Guid id, string message, string createdBy, DateTime createdAt) => new(id, message, createdBy, createdAt);
}

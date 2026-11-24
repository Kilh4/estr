namespace Estr.Application;

/// <summary>Client-chosen key, separate from business numbers (constitution 14).</summary>
public readonly record struct IdempotencyKey
{
    public const int MaxLength = 128;

    public IdempotencyKey(string value)
    {
        if (string.IsNullOrWhiteSpace(value) || value.Length > MaxLength)
        {
            throw new ArgumentException($"مفتاح منع التكرار مطلوب ولا يتجاوز {MaxLength} حرفًا.", nameof(value));
        }

        Value = value;
    }

    public string Value { get; }
}

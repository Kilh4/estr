namespace Estr.Testing;

/// <summary>A clock tests move forward, for idle sessions, lock expiry and other rules that depend on elapsed time.</summary>
public sealed class MutableTimeProvider(DateTimeOffset start) : TimeProvider
{
    private readonly object gate = new();
    private DateTimeOffset now = start;

    public override DateTimeOffset GetUtcNow()
    {
        lock (gate)
        {
            return now;
        }
    }

    public void Advance(TimeSpan by)
    {
        lock (gate)
        {
            now = now.Add(by);
        }
    }
}

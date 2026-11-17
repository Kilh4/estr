namespace Estr.Kernel;

/// <summary>
/// The business date: the calendar day in Saudi Arabia (UTC+3, no daylight saving). Dates people choose (an item in force
/// from, a document dated) are business dates; instants stay in UTC.
/// </summary>
public static class BusinessDate
{
    public static readonly TimeSpan SaudiOffset = TimeSpan.FromHours(3);

    public static DateOnly Today(TimeProvider clock)
    {
        ArgumentNullException.ThrowIfNull(clock);
        return DateOnly.FromDateTime(clock.GetUtcNow().ToOffset(SaudiOffset).DateTime);
    }
}

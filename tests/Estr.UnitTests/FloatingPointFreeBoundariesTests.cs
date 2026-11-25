using Estr.Platform.Audit;
using Estr.Platform.Identity.Domain;
using Microsoft.Extensions.Configuration;

namespace Estr.UnitTests;

/// <summary>The two src places that used binary floating point (ESTR0002) now use exact arithmetic; their behaviour is pinned at the boundaries.</summary>
public sealed class FloatingPointFreeBoundariesTests
{
    private static readonly DateTime T0 = new(2026, 11, 17, 6, 0, 0, DateTimeKind.Utc);

    [Theory]
    [InlineData(0, 0, 0)]
    [InlineData(0, 1, 1)]
    [InlineData(59, 0, 1)]
    [InlineData(60, 0, 1)]
    [InlineData(60, 1, 2)]
    [InlineData(61, 0, 2)]
    [InlineData(14 * 60 + 1, 0, 15)]
    [InlineData(15 * 60, 0, 15)]
    [InlineData(24 * 60 * 60, 0, 1440)]
    public void Minutes_left_round_up_at_exact_and_fractional_minutes(int seconds, int ticks, int expected)
    {
        var state = new ThrottleState(0, 1, T0.AddSeconds(seconds).AddTicks(ticks), T0);
        Assert.Equal(expected, state.MinutesLeft(T0));
    }

    [Fact]
    public void Minutes_left_is_zero_when_not_locked_or_already_expired()
    {
        Assert.Equal(0, ThrottleState.Clear.MinutesLeft(T0));
        Assert.Equal(0, new ThrottleState(0, 1, T0, T0).MinutesLeft(T0));
        Assert.Equal(0, new ThrottleState(0, 1, T0.AddMinutes(-3), T0).MinutesLeft(T0));
    }

    [Theory]
    [InlineData(null, 1440)]
    [InlineData("24", 1440)]
    [InlineData("1", 60)]
    [InlineData("0.5", 30)]
    [InlineData("6.25", 375)]
    public void Integrity_interval_is_exact_in_hours(string? configured, int expectedMinutes)
    {
        var values = new Dictionary<string, string?>();
        if (configured is not null)
        {
            values["Estr:Audit:IntegrityEveryHours"] = configured;
        }

        var config = new ConfigurationBuilder().AddInMemoryCollection(values).Build();
        Assert.Equal(TimeSpan.FromMinutes(expectedMinutes), AuditModule.IntegrityInterval(config));
    }

    [Theory]
    [InlineData("0")]
    [InlineData("0.0")]
    [InlineData("-1")]
    [InlineData("-0.5")]
    [InlineData("168.01")]
    [InlineData("169")]
    [InlineData("1000000")]
    [InlineData("0.01")]
    [InlineData("0.0001")]
    [InlineData("abc")]
    [InlineData("24h")]
    [InlineData("1e2")]
    [InlineData("NaN")]
    [InlineData("Infinity")]
    [InlineData("1,5")]
    [InlineData("--1")]
    [InlineData("99999999999999999999999999999")]
    public void Integrity_interval_outside_one_minute_to_one_week_or_not_a_number_stops_startup_naming_the_setting(string configured)
    {
        var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> { ["Estr:Audit:IntegrityEveryHours"] = configured }).Build();
        var error = Assert.Throws<InvalidOperationException>(() => AuditModule.IntegrityInterval(config));
        Assert.Contains("Estr:Audit:IntegrityEveryHours", error.Message, StringComparison.Ordinal);
        Assert.Contains(configured, error.Message, StringComparison.Ordinal);
        Assert.Contains("168", error.Message, StringComparison.Ordinal);
        Assert.Contains("0.017", error.Message, StringComparison.Ordinal);
        Assert.Contains("أعد تشغيل", error.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("168", 168 * 3600)]
    [InlineData("0.02", 72)]
    [InlineData("0.5", 1800)]
    [InlineData(" 12 ", 12 * 3600)]
    [InlineData("24", 24 * 3600)]
    public void Integrity_interval_accepts_the_edges_of_the_range(string configured, int expectedSeconds)
    {
        var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> { ["Estr:Audit:IntegrityEveryHours"] = configured }).Build();
        Assert.Equal(TimeSpan.FromSeconds(expectedSeconds), AuditModule.IntegrityInterval(config));
    }

    [Fact]
    public void Integrity_interval_blank_means_the_daily_default()
    {
        var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> { ["Estr:Audit:IntegrityEveryHours"] = "  " }).Build();
        Assert.Equal(TimeSpan.FromHours(24), AuditModule.IntegrityInterval(config));
    }
}

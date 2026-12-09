using System.Collections.Concurrent;
using System.Globalization;
using System.Text;
using Estr.Persistence;
using Microsoft.Extensions.Logging;

namespace Estr.Worker;

/// <summary>
/// Writes one file per loop (<c>&lt;directory&gt;/&lt;loop&gt;.pulse</c>) that the container health check reads (deploy/docker/worker-health.sh).
/// <c>healthy_until</c> (Unix seconds) is the last successful cycle plus the loop's period and grace, so a loop that stopped, or that runs
/// but serves no tenant, turns the container unhealthy; the failing tenants are listed so that `docker inspect` shows them.
/// </summary>
public sealed class FileWorkerPulse(string directory, TimeProvider clock, ILogger<FileWorkerPulse> logger) : IWorkerPulse
{
    /// <summary>At most one warning per loop in this period when the file cannot be written (the loop ticks every 2 s).</summary>
    public static readonly TimeSpan WarningEvery = TimeSpan.FromMinutes(5);

    private readonly ConcurrentDictionary<string, State> states = new(StringComparer.Ordinal);

    public string Directory { get; } = directory;

    public string PathOf(string loop) => System.IO.Path.Combine(Directory, loop + ".pulse");

    public void Started(string loop, TimeSpan firstCycleBudget)
    {
        var state = states.GetOrAdd(loop, _ => new State());
        state.HealthyUntil = clock.GetUtcNow() + firstCycleBudget;
        Write(loop, state, "starting", null);
    }

    public void Report(LoopCycle cycle)
    {
        ArgumentNullException.ThrowIfNull(cycle);
        var state = states.GetOrAdd(cycle.Loop, _ => new State());
        if (cycle.Succeeded)
        {
            state.LastSuccess = cycle.At;
            state.HealthyUntil = cycle.At + cycle.HealthyFor;
        }

        Write(cycle.Loop, state, cycle.Succeeded ? (cycle.Failures.Count == 0 ? "ok" : "degraded") : "failing", cycle);
    }

    /// <summary>The file body: key=value lines, so a shell health check reads it without a JSON parser.</summary>
    public static string Format(string loop, DateTimeOffset healthyUntil, DateTimeOffset? lastSuccess, string status, LoopCycle? cycle)
    {
        var text = new StringBuilder();
        text.Append(CultureInfo.InvariantCulture, $"loop={loop}\n");
        text.Append(CultureInfo.InvariantCulture, $"status={status}\n");
        text.Append(CultureInfo.InvariantCulture, $"healthy_until={healthyUntil.ToUnixTimeSeconds()}\n");
        text.Append(CultureInfo.InvariantCulture, $"last_success={(lastSuccess is { } s ? s.ToString("O", CultureInfo.InvariantCulture) : "never")}\n");
        text.Append(CultureInfo.InvariantCulture, $"last_cycle={(cycle is null ? "none" : cycle.At.ToString("O", CultureInfo.InvariantCulture))}\n");
        text.Append(CultureInfo.InvariantCulture, $"tenants={cycle?.Tenants ?? 0}\n");
        text.Append(CultureInfo.InvariantCulture, $"failed={string.Join(' ', (cycle?.Failures ?? []).Select(f => $"{f.Tenant}({f.Reason})"))}\n");
        text.Append(CultureInfo.InvariantCulture, $"notes={string.Join("; ", cycle?.Notes ?? [])}\n");
        return text.ToString();
    }

    private void Write(string loop, State state, string status, LoopCycle? cycle)
    {
        var path = PathOf(loop);
        try
        {
            var temp = path + ".tmp";
            File.WriteAllText(temp, Format(loop, state.HealthyUntil, state.LastSuccess, status, cycle));
            File.Move(temp, path, overwrite: true);   // atomic: the health check never reads half a file
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Not fatal for the work itself; the health check reports the stale pulse. Warn once per period, not every 2 s.
            var now = clock.GetUtcNow();
            if (now - state.LastWarning >= WarningEvery)
            {
                state.LastWarning = now;
                logger.LogWarning(ex, "Worker pulse file {Path} cannot be written (next warning in {Every} at the earliest)", path, WarningEvery);
            }
        }
    }

    private sealed class State
    {
        public DateTimeOffset HealthyUntil { get; set; }

        public DateTimeOffset? LastSuccess { get; set; }

        public DateTimeOffset LastWarning { get; set; } = DateTimeOffset.MinValue;
    }
}

using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Estr.Persistence;

/// <summary>One tenant that a loop could not serve in a cycle; <see cref="Reason"/> is an exception type name, never a message (messages can carry secrets).</summary>
public sealed record TenantFailure(string Tenant, string Reason);

/// <summary>
/// The result of one cycle of a background loop. <see cref="Succeeded"/> is false when the loop did no useful work: the tenant list was
/// unavailable, or every tenant failed. <see cref="HealthyFor"/> is how long after a successful cycle the loop still counts as alive
/// (its period plus a grace); <see cref="Notes"/> are tenants with a data alarm that is not a liveness failure (audit findings).
/// </summary>
public sealed record LoopCycle(string Loop, DateTimeOffset At, bool Succeeded, int Tenants, IReadOnlyList<TenantFailure> Failures, TimeSpan HealthyFor)
{
    public IReadOnlyList<string> Notes { get; init; } = [];

    /// <summary>A cycle succeeds when the list was read and at least one tenant was served (or there is none to serve).</summary>
    public static bool AnyServed(int tenants, int failed) => tenants == 0 || failed < tenants;
}

/// <summary>
/// Told by each background loop when it starts and after every cycle. A host that needs a liveness signal (the Worker container's health
/// check) registers an implementation that records it per loop; every other host keeps <see cref="NullWorkerPulse"/>.
/// </summary>
public interface IWorkerPulse
{
    /// <summary>The loop started; it counts as alive for <paramref name="firstCycleBudget"/> while its first cycle runs.</summary>
    void Started(string loop, TimeSpan firstCycleBudget);

    void Report(LoopCycle cycle);
}

public sealed class NullWorkerPulse : IWorkerPulse
{
    public void Started(string loop, TimeSpan firstCycleBudget)
    {
    }

    public void Report(LoopCycle cycle)
    {
    }
}

/// <summary>Which hosts run the background loops (outbox dispatch, audit integrity). Production runs them in Estr.Worker only (docs/target-architecture.md).</summary>
public static class WorkerSettings
{
    /// <summary>Master switch for loops inside the API process. Default true so a developer's single process keeps working; the Compose stack sets it to false.</summary>
    public const string InProcessSetting = "Estr:Workers:InProcess";

    public const string OutboxSetting = "Estr:Outbox:Worker";

    public static bool InProcess(IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(configuration);
        return configuration.GetValue(InProcessSetting, defaultValue: true);
    }

    /// <summary>The outbox loop runs in this process only when the master switch and the per-loop switch are both on.</summary>
    public static bool OutboxEnabledInProcess(IConfiguration configuration) =>
        InProcess(configuration) && configuration.GetValue(OutboxSetting, defaultValue: true);

    /// <summary>Registers the outbox dispatch loop. The caller decides whether this process should run it.</summary>
    public static IServiceCollection AddOutboxWorker(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);
        services.AddHostedService<OutboxWorker>();
        return services;
    }
}

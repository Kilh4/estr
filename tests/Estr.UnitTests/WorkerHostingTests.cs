using System.Globalization;
using Estr.Persistence;
using Estr.Platform.Audit;
using Estr.Platform.Audit.Infrastructure;
using Estr.Worker;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Estr.UnitTests;

/// <summary>Where the background loops run: inside the API only when asked, always in Estr.Worker (P0-2); their pulse, schedule and secrets.</summary>
public sealed class WorkerHostingTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 25, 8, 30, 0, TimeSpan.Zero);

    private static IConfiguration Config(params (string Key, string Value)[] values) =>
        new ConfigurationBuilder().AddInMemoryCollection(values.ToDictionary(v => v.Key, v => (string?)v.Value)).Build();

    private static string Unix(DateTimeOffset at) => at.ToUnixTimeSeconds().ToString(CultureInfo.InvariantCulture);

    [Fact]
    public void Default_keeps_both_loops_in_the_api_process_so_one_process_development_still_works()
    {
        var config = Config();
        Assert.True(WorkerSettings.OutboxEnabledInProcess(config));
        Assert.True(AuditModule.EnabledInProcess(config));
    }

    [Theory]
    [InlineData("Estr:Workers:InProcess", "false", "Estr:Outbox:Worker", "true")]
    [InlineData("Estr:Workers:InProcess", "false", "Estr:Audit:Worker", "true")]
    public void Master_switch_off_beats_a_per_loop_switch_that_is_on(string master, string masterValue, string loop, string loopValue)
    {
        var config = Config((master, masterValue), (loop, loopValue));
        Assert.False(WorkerSettings.OutboxEnabledInProcess(config));
        Assert.False(AuditModule.EnabledInProcess(config));
    }

    [Fact]
    public void Per_loop_switches_still_turn_one_loop_off_when_the_master_is_on()
    {
        var config = Config(("Estr:Outbox:Worker", "false"));
        Assert.False(WorkerSettings.OutboxEnabledInProcess(config));
        Assert.True(AuditModule.EnabledInProcess(config));
        Assert.False(AuditModule.EnabledInProcess(Config(("Estr:Audit:Worker", "false"))));
    }

    [Fact]
    public void Registering_the_audit_module_no_longer_starts_a_loop_by_itself()
    {
        var services = new ServiceCollection();
        services.AddAuditModule(Config());
        Assert.DoesNotContain(services, d => d.ServiceType == typeof(IHostedService));
    }

    [Fact]
    public void The_loops_are_registered_only_by_their_own_extensions()
    {
        var services = new ServiceCollection();
        services.AddOutboxWorker();
        services.AddAuditIntegrityWorker(Config());
        Assert.Equal(2, services.Count(d => d.ServiceType == typeof(IHostedService)));
    }

    [Fact]
    public void A_bad_integrity_period_stops_the_worker_at_registration()
    {
        var error = Assert.Throws<InvalidOperationException>(() => new ServiceCollection().AddAuditIntegrityWorker(Config(("Estr:Audit:IntegrityEveryHours", "0"))));
        Assert.Contains("Estr:Audit:IntegrityEveryHours", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Each_loop_has_its_own_pulse_file_and_a_successful_cycle_moves_healthy_until_to_period_plus_grace()
    {
        using var dir = new TempDir();
        var pulse = new FileWorkerPulse(dir.Path, new FixedClock(Now), NullLogger<FileWorkerPulse>.Instance);
        pulse.Started("outbox", TimeSpan.FromMinutes(1));
        pulse.Started("audit-integrity", TimeSpan.FromMinutes(30));
        pulse.Report(new LoopCycle("outbox", Now.AddSeconds(4), true, 2, [], TimeSpan.FromMinutes(1)));

        var outbox = Read(pulse, "outbox");
        Assert.Equal("ok", outbox["status"]);
        Assert.Equal(Unix(Now.AddSeconds(64)), outbox["healthy_until"]);
        var audit = Read(pulse, "audit-integrity");
        Assert.Equal("starting", audit["status"]);
        Assert.Equal("never", audit["last_success"]);
        Assert.Equal(Unix(Now.AddMinutes(30)), audit["healthy_until"]);
    }

    [Fact]
    public void A_cycle_where_every_tenant_failed_does_not_beat_and_names_the_tenants()
    {
        using var dir = new TempDir();
        var pulse = new FileWorkerPulse(dir.Path, new FixedClock(Now), NullLogger<FileWorkerPulse>.Instance);
        pulse.Report(new LoopCycle("outbox", Now, true, 2, [], TimeSpan.FromMinutes(1)));
        var failures = new[] { new TenantFailure("acme", "NpgsqlException"), new TenantFailure("beta", "PostgresException") };
        Assert.False(LoopCycle.AnyServed(2, 2));
        pulse.Report(new LoopCycle("outbox", Now.AddMinutes(5), LoopCycle.AnyServed(2, 2), 2, failures, TimeSpan.FromMinutes(1)));

        var outbox = Read(pulse, "outbox");
        Assert.Equal("failing", outbox["status"]);
        Assert.Equal(Unix(Now.AddMinutes(1)), outbox["healthy_until"]);   // unchanged since the last success: it goes stale
        Assert.Equal("acme(NpgsqlException) beta(PostgresException)", outbox["failed"]);
        Assert.Equal(Now.ToString("O", CultureInfo.InvariantCulture), outbox["last_success"]);
    }

    [Fact]
    public void A_cycle_that_served_some_tenants_beats_as_degraded_and_still_lists_the_failures()
    {
        Assert.True(LoopCycle.AnyServed(3, 2));
        Assert.True(LoopCycle.AnyServed(0, 0));
        var cycle = new LoopCycle("outbox", Now, true, 3, [new TenantFailure("acme", "TimeoutException")], TimeSpan.FromMinutes(1)) { Notes = ["beta: 2 finding(s)"] };
        var text = FileWorkerPulse.Format("outbox", Now, Now, "degraded", cycle);
        Assert.Contains("status=degraded\n", text, StringComparison.Ordinal);
        Assert.Contains("failed=acme(TimeoutException)\n", text, StringComparison.Ordinal);
        Assert.Contains("notes=beta: 2 finding(s)\n", text, StringComparison.Ordinal);
    }

    [Fact]
    public void Pulse_file_that_cannot_be_written_does_not_crash_the_loop_and_warns_once_per_period()
    {
        var missing = Path.Combine(Path.GetTempPath(), $"estr-missing-{Guid.NewGuid():N}");
        var clock = new MovableClock(Now);
        var logger = new CountingLogger();
        var pulse = new FileWorkerPulse(missing, clock, logger);
        for (var i = 0; i < 100; i++)
        {
            pulse.Report(new LoopCycle("outbox", clock.GetUtcNow(), true, 1, [], TimeSpan.FromMinutes(1)));
            clock.Advance(TimeSpan.FromSeconds(2));
        }

        Assert.False(Directory.Exists(missing));
        Assert.Equal(1, logger.Warnings);   // 200 s of failing writes: one warning, not 100
        clock.Advance(FileWorkerPulse.WarningEvery);
        pulse.Report(new LoopCycle("outbox", clock.GetUtcNow(), true, 1, [], TimeSpan.FromMinutes(1)));
        Assert.Equal(2, logger.Warnings);
    }

    [Fact]
    public void Audit_schedule_retries_soon_after_a_failure_and_never_skips_a_day()
    {
        var schedule = new AuditSchedule(TimeSpan.FromHours(24), TimeSpan.FromMinutes(5), TimeSpan.FromMinutes(30));
        Assert.Equal(Now.AddHours(24), schedule.Next(Now, Now.AddMinutes(3), failed: false));
        Assert.Equal(Now.AddMinutes(8), schedule.Next(Now, Now.AddMinutes(3), failed: true));
        Assert.Equal(Now.AddHours(24), schedule.Next(Now, Now.AddHours(23).AddMinutes(58), failed: true));   // a retry never goes past the next full run
        Assert.Equal(Now.AddHours(25), schedule.Next(Now, Now.AddHours(25), failed: false));                 // an overdue run starts at once
        Assert.Equal(TimeSpan.FromMinutes(1470), schedule.HealthyFor);
    }

    [Fact]
    public void Audit_schedule_from_configuration_caps_the_retry_at_the_period()
    {
        var daily = AuditModule.Schedule(Config());
        Assert.Equal(TimeSpan.FromHours(24), daily.Every);
        Assert.Equal(TimeSpan.FromMinutes(5), daily.RetryAfter);
        var fast = AuditModule.Schedule(Config(("Estr:Audit:IntegrityEveryHours", "0.02")));
        Assert.Equal(TimeSpan.FromSeconds(72), fast.Every);
        Assert.Equal(TimeSpan.FromSeconds(72), fast.RetryAfter);
    }

    [Fact]
    public void Database_password_comes_from_the_secret_file_before_any_environment_variable()
    {
        using var dir = new TempDir();
        var file = Path.Combine(dir.Path, "app.password");
        File.WriteAllText(file, "s3cret-from-file\n");
        var config = Config(("Estr:Database:PasswordFile", file), ("Estr:Database:PasswordEnv", "PATH"));
        Assert.Equal("s3cret-from-file", PersistenceServices.ResolvePassword(config));
    }

    [Fact]
    public void A_missing_empty_or_multi_line_secret_file_stops_the_host_with_a_message_naming_the_setting()
    {
        using var dir = new TempDir();
        var missing = Assert.Throws<InvalidOperationException>(() => SecretFile.Read(Path.Combine(dir.Path, "nope"), "Estr:Database:PasswordFile"));
        Assert.Contains("Estr:Database:PasswordFile", missing.Message, StringComparison.Ordinal);
        var file = Path.Combine(dir.Path, "bad");
        File.WriteAllText(file, "line1\nline2\n");
        Assert.Throws<InvalidOperationException>(() => SecretFile.Read(file, "x"));
        File.WriteAllText(file, "\n");
        Assert.Throws<InvalidOperationException>(() => SecretFile.Read(file, "x"));
    }

    [Fact]
    public void Persistence_defaults_to_a_pulse_that_does_nothing_and_a_host_can_replace_it()
    {
        var services = new ServiceCollection();
        services.AddSingleton<IWorkerPulse>(new FileWorkerPulse(Path.GetTempPath(), TimeProvider.System, NullLogger<FileWorkerPulse>.Instance));
        services.AddEstrPersistence();
        Assert.IsType<FileWorkerPulse>(services.BuildServiceProvider().GetRequiredService<IWorkerPulse>());

        var plain = new ServiceCollection();
        plain.AddEstrPersistence();
        Assert.IsType<NullWorkerPulse>(plain.BuildServiceProvider().GetRequiredService<IWorkerPulse>());
    }

    private static Dictionary<string, string> Read(FileWorkerPulse pulse, string loop) =>
        File.ReadAllLines(pulse.PathOf(loop)).Select(l => l.Split('=', 2)).ToDictionary(p => p[0], p => p[1], StringComparer.Ordinal);

    private sealed class TempDir : IDisposable
    {
        public string Path { get; } = Directory.CreateDirectory(System.IO.Path.Combine(System.IO.Path.GetTempPath(), $"estr-pulse-{Guid.NewGuid():N}")).FullName;

        public void Dispose() => Directory.Delete(Path, recursive: true);
    }

    private sealed class FixedClock(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }

    private sealed class MovableClock(DateTimeOffset start) : TimeProvider
    {
        private DateTimeOffset now = start;

        public void Advance(TimeSpan by) => now += by;

        public override DateTimeOffset GetUtcNow() => now;
    }

    private sealed class CountingLogger : ILogger<FileWorkerPulse>
    {
        public int Warnings { get; private set; }

        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            if (logLevel == LogLevel.Warning)
            {
                Warnings++;
            }
        }
    }
}

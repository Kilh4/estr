using Estr.Contracts.Abstractions;
using Estr.Application;
using Estr.Kernel;
using Estr.Web;
using Microsoft.Extensions.DependencyInjection;

namespace Estr.IntegrationTests;

/// <summary>Constitution 14 and FF-06 (first form): the outbox event and the audit line live and die with the transaction of the change.</summary>
public sealed class OutboxSameTransactionTests(DatabaseFixture fx)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private sealed record Probe(string Marker) : IIntegrationEvent
    {
        public string EventType => "test.probe";

        public int SchemaVersion => 1;
    }

    [Fact]
    public async Task Rolled_back_unit_leaves_no_outbox_event_and_no_audit_line()
    {
        var marker = Guid.NewGuid().ToString();
        var units = fx.Api.Services.GetRequiredService<IUnitOfWorkFactory>();
        var context = new HttpCommandContext(fx.Pg.Shabeel.Id, "test", null, "corr-rollback");

        await using (var unit = await units.BeginAsync(context, Ct))
        {
            await unit.EnqueueAsync(new Probe(marker), "probe:" + marker, Ct);
            await unit.AuditAsync(new AuditEntry("test.probe", "probe", marker, new { marker }), Ct);
            // no commit: the command failed after writing its effects
        }

        await using (var outbox = fx.Pg.Admin.CreateCommand("SELECT count(*) FROM t_shabeel.outbox WHERE deduplication_key = @k"))
        {
            outbox.Parameters.AddWithValue("k", "probe:" + marker);
            Assert.Equal(0L, await outbox.ExecuteScalarAsync(Ct));
        }

        await using (var audit = fx.Pg.Admin.CreateCommand("SELECT count(*) FROM t_shabeel.audit_log WHERE entity_id = @m"))
        {
            audit.Parameters.AddWithValue("m", marker);
            Assert.Equal(0L, await audit.ExecuteScalarAsync(Ct));
        }

        Assert.Empty(await fx.Pg.Migrator.VerifyAuditChainAsync("t_shabeel", Ct));
    }

    [Fact]
    public async Task Committed_unit_writes_both_and_the_dedup_key_refuses_a_second_event()
    {
        var marker = Guid.NewGuid().ToString();
        var units = fx.Api.Services.GetRequiredService<IUnitOfWorkFactory>();
        var context = new HttpCommandContext(fx.Pg.Shabeel.Id, "test", "manager-1", "corr-commit");
        await using (var unit = await units.BeginAsync(context, Ct))
        {
            await unit.EnqueueAsync(new Probe(marker), "probe:" + marker, Ct);
            await unit.AuditAsync(new AuditEntry("test.probe", "probe", marker, new { marker }), Ct);
            await unit.CommitAsync(Ct);
        }

        await using (var audit = fx.Pg.Admin.CreateCommand("SELECT actor, on_behalf_of FROM t_shabeel.audit_log WHERE entity_id = @m"))
        {
            audit.Parameters.AddWithValue("m", marker);
            await using var r = await audit.ExecuteReaderAsync(Ct);
            Assert.True(await r.ReadAsync(Ct));
            Assert.Equal("test", r.GetString(0));
            Assert.Equal("manager-1", r.GetString(1));
        }

        await using var again = await units.BeginAsync(context, Ct);
        var ex = await Assert.ThrowsAsync<Npgsql.PostgresException>(() => again.EnqueueAsync(new Probe(marker), "probe:" + marker, Ct));
        Assert.Equal(Npgsql.PostgresErrorCodes.UniqueViolation, ex.SqlState);
    }
}

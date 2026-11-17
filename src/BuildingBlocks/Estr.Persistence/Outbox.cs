using Estr.Kernel;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Npgsql;

namespace Estr.Persistence;

public sealed record OutboxMessage(Guid Id, TenantId Tenant, string EventType, int SchemaVersion, string Payload, DateTime OccurredAt);

/// <summary>Where dispatched events go (notifications, integrations, AI worker). Must be idempotent on <see cref="OutboxMessage.Id"/>.</summary>
public interface IOutboxSink
{
    Task DeliverAsync(OutboxMessage message, CancellationToken cancellationToken);
}

public sealed class LoggingOutboxSink(ILogger<LoggingOutboxSink> logger) : IOutboxSink
{
    public Task DeliverAsync(OutboxMessage message, CancellationToken cancellationToken)
    {
        logger.LogInformation("Outbox {EventType} v{Version} {Id} for tenant {Tenant}", message.EventType, message.SchemaVersion, message.Id, message.Tenant);
        return Task.CompletedTask;
    }
}

/// <summary>Reads pending outbox rows of one tenant with FOR UPDATE SKIP LOCKED, delivers them, marks them dispatched. A failure is kept with its reason, never dropped.</summary>
public sealed class OutboxDispatcher(NpgsqlDataSource dataSource, IOutboxSink sink, TimeProvider clock)
{
    /// <summary>
    /// After this many failed deliveries a message stops being retried, so it cannot starve newer ones. It stays in the table
    /// with its reason; raising it as an exception item with owner and deadline arrives with the exceptions list (TD-009).
    /// </summary>
    public const int MaxAttempts = 10;

    public async Task<int> DispatchOnceAsync(TenantInfo tenant, int batchSize, CancellationToken cancellationToken)
    {
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        await using var tx = await connection.BeginTransactionAsync(cancellationToken);
        await using (var ctx = new NpgsqlCommand("SELECT set_config('search_path', @s, true), set_config('app.tenant_id', @t, true)", connection, tx))
        {
            ctx.Parameters.AddWithValue("s", Identifiers.Quote(tenant.Schema));
            ctx.Parameters.AddWithValue("t", tenant.Id.ToString());
            await ctx.ExecuteNonQueryAsync(cancellationToken);
        }

        var pending = new List<OutboxMessage>();
        await using (var select = new NpgsqlCommand(
            "SELECT id, event_type, schema_version, payload::text, occurred_at FROM outbox WHERE dispatched_at IS NULL AND attempts < @max ORDER BY occurred_at, id LIMIT @n FOR UPDATE SKIP LOCKED",
            connection, tx))
        {
            select.Parameters.AddWithValue("n", batchSize);
            select.Parameters.AddWithValue("max", MaxAttempts);
            await using var reader = await select.ExecuteReaderAsync(cancellationToken);
            while (await reader.ReadAsync(cancellationToken))
            {
                pending.Add(new OutboxMessage(reader.GetGuid(0), tenant.Id, reader.GetString(1), reader.GetInt32(2), reader.GetString(3), reader.GetDateTime(4)));
            }
        }

        var delivered = 0;
        foreach (var message in pending)
        {
            string? error = null;
            try
            {
                await sink.DeliverAsync(message, cancellationToken);
                delivered++;
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                // The type and a bounded message only: sink errors can carry URLs or tokens.
                var text = ex.GetType().Name + ": " + ex.Message;
                error = text.Length > 300 ? text[..300] : text;
            }

            await using var mark = new NpgsqlCommand(
                error is null
                    ? "UPDATE outbox SET dispatched_at = @at, attempts = attempts + 1, last_error = NULL WHERE id = @id"
                    : "UPDATE outbox SET attempts = attempts + 1, last_error = @err WHERE id = @id",
                connection, tx);
            mark.Parameters.AddWithValue("id", message.Id);
            if (error is null)
            {
                mark.Parameters.AddWithValue("at", AuditChain.TruncateToMicroseconds(clock.GetUtcNow()));
            }
            else
            {
                mark.Parameters.AddWithValue("err", error);
            }

            await mark.ExecuteNonQueryAsync(cancellationToken);
        }

        await tx.CommitAsync(cancellationToken);
        return delivered;
    }
}

public sealed class OutboxWorker(OutboxDispatcher dispatcher, TenantDirectory tenants, ILogger<OutboxWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(2));
        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            IReadOnlyList<TenantInfo> list;
            try
            {
                list = await tenants.ListAsync(stoppingToken);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                logger.LogError(ex, "Outbox: tenant list unavailable; will retry");
                continue;
            }

            foreach (var tenant in list)
            {
                // One broken tenant must not stop dispatch for the others.
                try
                {
                    await dispatcher.DispatchOnceAsync(tenant, 100, stoppingToken);
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    logger.LogError(ex, "Outbox dispatch failed for tenant {Tenant}; will retry", tenant.Code);
                }
            }
        }
    }
}

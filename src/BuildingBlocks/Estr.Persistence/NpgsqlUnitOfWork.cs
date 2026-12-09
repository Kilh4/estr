using Estr.Contracts.Abstractions;
using System.Data;
using System.Text.Json;
using Estr.Application;
using Estr.Kernel;
using Npgsql;
using NpgsqlTypes;

namespace Estr.Persistence;

/// <summary>Gives a module's infrastructure the open connection and transaction of the current unit of work.</summary>
public interface INpgsqlTransactionScope
{
    NpgsqlConnection Connection { get; }

    NpgsqlTransaction Transaction { get; }

    TenantInfo Tenant { get; }

    NpgsqlCommand Command(string sql);
}

/// <summary>
/// One PostgreSQL transaction bound to one tenant: search_path is the tenant schema and app.tenant_id feeds the RLS policies,
/// both set with SET LOCAL semantics so they end with the transaction.
/// </summary>
public sealed class NpgsqlUnitOfWork : IUnitOfWork, INpgsqlTransactionScope
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    private readonly TimeProvider clock;
    private bool committed;

    private NpgsqlUnitOfWork(NpgsqlConnection connection, NpgsqlTransaction transaction, TenantInfo tenant, ICommandContext context, TimeProvider clock, IsolationLevel isolation)
    {
        Isolation = isolation;
        Connection = connection;
        Transaction = transaction;
        Tenant = tenant;
        Context = context;
        this.clock = clock;
    }

    public ICommandContext Context { get; }

    public NpgsqlConnection Connection { get; }

    public NpgsqlTransaction Transaction { get; }

    public TenantInfo Tenant { get; }

    public IsolationLevel Isolation { get; }

    public static async Task<NpgsqlUnitOfWork> BeginAsync(
        NpgsqlDataSource dataSource, TenantInfo tenant, ICommandContext context, TimeProvider clock,
        IsolationLevel isolation, CancellationToken cancellationToken, bool readOnly = false)
    {
        if (tenant.Id != context.Tenant)
        {
            throw new InvalidOperationException("Command context tenant does not match the resolved tenant.");
        }

        var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        try
        {
            var transaction = await connection.BeginTransactionAsync(isolation, cancellationToken);
            if (readOnly)
            {
                // Must be the transaction's first statement.
                await using var ro = new NpgsqlCommand("SET TRANSACTION READ ONLY", connection, transaction);
                await ro.ExecuteNonQueryAsync(cancellationToken);
            }

            // app.user_id feeds the unit-scope RLS policies (slice 10): a user id, 'system' for a server process, or empty
            // (an actor that is neither, which those policies treat as seeing nothing).
            var userSetting = Actors.UserId(context.Actor)?.ToString() ?? (Actors.IsSystem(context.Actor) ? "system" : string.Empty);
            await using (var cmd = new NpgsqlCommand("SELECT set_config('search_path', @schema, true), set_config('app.tenant_id', @tenant, true), set_config('app.user_id', @user, true)", connection, transaction))
            {
                cmd.Parameters.AddWithValue("schema", Identifiers.Quote(tenant.Schema));
                cmd.Parameters.AddWithValue("tenant", tenant.Id.ToString());
                cmd.Parameters.AddWithValue("user", userSetting);
                await cmd.ExecuteNonQueryAsync(cancellationToken);
            }

            return new NpgsqlUnitOfWork(connection, transaction, tenant, context, clock, isolation);
        }
        catch
        {
            await connection.DisposeAsync();
            throw;
        }
    }

    public NpgsqlCommand Command(string sql) => new(sql, Connection, Transaction);

    public async Task<StoredResponse?> ClaimIdempotencyKeyAsync(string key, string operation, string fingerprint, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(key) || key.Length is < 8 or > 200)
        {
            throw new DomainException("idempotency.key_invalid", "مفتاح منع التكرار (Idempotency-Key) يجب أن يكون بين 8 و200 حرف. استخدم معرّفًا عشوائيًا مثل UUID.");
        }

        // The second request with the same key waits on the lock and must then see the first one's committed row. Only
        // READ COMMITTED takes a fresh snapshot per statement; under REPEATABLE READ/SERIALIZABLE the snapshot predates the
        // wait and the replay would turn into a 500. Commands that need a stricter level claim the key in an RC unit first.
        if (Isolation != IsolationLevel.ReadCommitted)
        {
            throw new InvalidOperationException("Idempotency keys are claimed in a READ COMMITTED unit of work only (see ADR-016).");
        }

        // Same key from two requests at once: the second waits here until the first commits, then sees its answer.
        await using (var lockCmd = Command("SELECT pg_advisory_xact_lock(hashtextextended(@k, 0))"))
        {
            // "idem|" keeps a client's key from naming a module's lock ("lock|…"): review finding 12.
            lockCmd.Parameters.AddWithValue("k", "idem|" + Tenant.Id + "|" + key);
            await lockCmd.ExecuteNonQueryAsync(cancellationToken);
        }

        await using var cmd = Command("SELECT operation, fingerprint, status_code, response FROM idempotency_keys WHERE tenant_id = @t AND key = @k");
        cmd.Parameters.AddWithValue("t", Tenant.Id.Value);
        cmd.Parameters.AddWithValue("k", key);
        await using var reader = await cmd.ExecuteReaderAsync(cancellationToken);
        if (!await reader.ReadAsync(cancellationToken))
        {
            return null;
        }

        if (!string.Equals(reader.GetString(0), operation, StringComparison.Ordinal) || !string.Equals(reader.GetString(1), fingerprint, StringComparison.Ordinal))
        {
            throw new DomainException("idempotency.key_reused", "مفتاح منع التكرار هذا استُخدم من قبل لطلب مختلف. أنشئ مفتاحًا جديدًا لكل طلب جديد، وأعد استخدام المفتاح نفسه فقط عند إعادة إرسال الطلب نفسه.");
        }

        return new StoredResponse(reader.GetInt32(2), reader.GetString(3));
    }

    public async Task RememberResponseAsync(string key, string operation, string fingerprint, StoredResponse response, CancellationToken cancellationToken)
    {
        await using var cmd = Command("INSERT INTO idempotency_keys (tenant_id, key, operation, fingerprint, status_code, response) VALUES (@t, @k, @o, @f, @s, @r)");
        cmd.Parameters.AddWithValue("t", Tenant.Id.Value);
        cmd.Parameters.AddWithValue("k", key);
        cmd.Parameters.AddWithValue("o", operation);
        cmd.Parameters.AddWithValue("f", fingerprint);
        cmd.Parameters.AddWithValue("s", response.StatusCode);
        cmd.Parameters.AddWithValue("r", response.Body);
        await cmd.ExecuteNonQueryAsync(cancellationToken);
    }

    public async Task EnqueueAsync(IIntegrationEvent integrationEvent, string deduplicationKey, CancellationToken cancellationToken)
    {
        var now = AuditChain.TruncateToMicroseconds(clock.GetUtcNow());
        await using var cmd = Command(
            "INSERT INTO outbox (id, tenant_id, event_type, schema_version, deduplication_key, payload, occurred_at) VALUES (@id, @t, @type, @v, @d, @p, @at)");
        cmd.Parameters.AddWithValue("id", Guid.CreateVersion7(new DateTimeOffset(now)));
        cmd.Parameters.AddWithValue("t", Tenant.Id.Value);
        cmd.Parameters.AddWithValue("type", integrationEvent.EventType);
        cmd.Parameters.AddWithValue("v", integrationEvent.SchemaVersion);
        cmd.Parameters.AddWithValue("d", deduplicationKey);
        cmd.Parameters.Add(new NpgsqlParameter("p", NpgsqlDbType.Jsonb) { Value = JsonSerializer.Serialize(integrationEvent, integrationEvent.GetType(), Json) });
        cmd.Parameters.AddWithValue("at", now);
        await cmd.ExecuteNonQueryAsync(cancellationToken);
    }

    public async Task<long> AuditAsync(AuditEntry entry, CancellationToken cancellationToken)
    {
        long lastSeq;
        string lastHash;
        await using (var head = Command("SELECT last_seq, last_hash FROM audit_chain_head WHERE tenant_id = @t FOR UPDATE"))
        {
            head.Parameters.AddWithValue("t", Tenant.Id.Value);
            await using var reader = await head.ExecuteReaderAsync(cancellationToken);
            if (!await reader.ReadAsync(cancellationToken))
            {
                throw new InvalidOperationException($"Tenant '{Tenant.Code}' has no audit chain head; run Estr.Migrator create-tenant.");
            }

            lastSeq = reader.GetInt64(0);
            lastHash = reader.GetString(1);
        }

        var seq = lastSeq + 1;
        var at = AuditChain.TruncateToMicroseconds(clock.GetUtcNow());
        var data = JsonSerializer.Serialize(entry.Data, entry.Data.GetType(), Json);
        var line = new AuditLine(Tenant.Id.Value, seq, at, Context.Actor, Context.OnBehalfOf, Context.CorrelationId, entry.Action, entry.Entity, entry.EntityId, data,
            lastHash, string.Empty, AuditChain.CurrentVersion, Context.SessionId);
        var hash = AuditChain.Hash(line);

        await using (var insert = Command(
            """
            INSERT INTO audit_log (tenant_id, seq, occurred_at, actor, on_behalf_of, correlation_id, action, entity, entity_id, data, prev_hash, hash, hash_version, session_id)
            VALUES (@t, @seq, @at, @actor, @obo, @corr, @action, @entity, @eid, @data, @prev, @hash, @v, @session)
            """))
        {
            insert.Parameters.AddWithValue("t", Tenant.Id.Value);
            insert.Parameters.AddWithValue("seq", seq);
            insert.Parameters.AddWithValue("at", at);
            insert.Parameters.AddWithValue("actor", Context.Actor);
            insert.Parameters.Add(new NpgsqlParameter("obo", NpgsqlDbType.Text) { Value = (object?)Context.OnBehalfOf ?? DBNull.Value });
            insert.Parameters.AddWithValue("corr", Context.CorrelationId);
            insert.Parameters.AddWithValue("action", entry.Action);
            insert.Parameters.AddWithValue("entity", entry.Entity);
            insert.Parameters.AddWithValue("eid", entry.EntityId);
            insert.Parameters.AddWithValue("data", data);
            insert.Parameters.AddWithValue("prev", lastHash);
            insert.Parameters.AddWithValue("hash", hash);
            insert.Parameters.AddWithValue("v", AuditChain.CurrentVersion);
            insert.Parameters.Add(new NpgsqlParameter("session", NpgsqlDbType.Uuid) { Value = Context.SessionId is { } sid ? sid : DBNull.Value });
            await insert.ExecuteNonQueryAsync(cancellationToken);
        }

        await using (var move = Command("UPDATE audit_chain_head SET last_seq = @seq, last_hash = @hash WHERE tenant_id = @t"))
        {
            move.Parameters.AddWithValue("t", Tenant.Id.Value);
            move.Parameters.AddWithValue("seq", seq);
            move.Parameters.AddWithValue("hash", hash);
            await move.ExecuteNonQueryAsync(cancellationToken);
        }

        return seq;
    }

    public async Task CommitAsync(CancellationToken cancellationToken)
    {
        await Transaction.CommitAsync(cancellationToken);
        committed = true;
    }

    public async ValueTask DisposeAsync()
    {
        try
        {
            if (!committed && Transaction.Connection is not null)
            {
                await Transaction.RollbackAsync(CancellationToken.None);
            }
        }
        finally
        {
            await Transaction.DisposeAsync();
            await Connection.DisposeAsync();
        }
    }
}

public sealed class NpgsqlUnitOfWorkFactory(NpgsqlDataSource dataSource, TenantDirectory tenants, TimeProvider clock) : IUnitOfWorkFactory
{
    public async Task<IUnitOfWork> BeginAsync(ICommandContext context, CancellationToken cancellationToken)
    {
        var tenant = await tenants.FindByIdAsync(context.Tenant, cancellationToken)
            ?? throw new InvalidOperationException($"Unknown tenant {context.Tenant}.");
        return await NpgsqlUnitOfWork.BeginAsync(dataSource, tenant, context, clock, IsolationLevel.ReadCommitted, cancellationToken);
    }

    public async Task<IUnitOfWork> BeginSnapshotAsync(ICommandContext context, CancellationToken cancellationToken)
    {
        var tenant = await tenants.FindByIdAsync(context.Tenant, cancellationToken)
            ?? throw new InvalidOperationException($"Unknown tenant {context.Tenant}.");
        return await NpgsqlUnitOfWork.BeginAsync(dataSource, tenant, context, clock, IsolationLevel.RepeatableRead, cancellationToken, readOnly: true);
    }
}

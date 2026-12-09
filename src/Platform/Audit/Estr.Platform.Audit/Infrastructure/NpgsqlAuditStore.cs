using Estr.Contracts.Abstractions;
using System.Globalization;
using System.Text;
using System.Text.Json;
using Estr.Persistence;
using Estr.Platform.Audit.Application;
using Npgsql;
using NpgsqlTypes;

namespace Estr.Platform.Audit.Infrastructure;

/// <summary>The audit log (written by every unit of work, read here) and integrity_runs. Every query also filters on tenant_id.</summary>
public sealed class NpgsqlAuditStore : IAuditStore
{
    private const string Columns = "seq, occurred_at, actor, on_behalf_of, action, entity, entity_id, data, session_id";

    public async Task<IReadOnlyList<StoredLine>> LinesAsync(IUnitOfWork unit, LineFilter filter, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(filter);
        var s = Scope(unit);
        var where = new StringBuilder("tenant_id = @t");
        await using var cmd = s.Command(string.Empty);
        cmd.Parameters.AddWithValue("t", s.Tenant.Id.Value);
        void Text(string column, string name, string? value)
        {
            if (!string.IsNullOrWhiteSpace(value))
            {
                where.Append(CultureInfo.InvariantCulture, $" AND {column} = @{name}");
                cmd.Parameters.AddWithValue(name, value.Trim());
            }
        }

        Text("entity", "entity", filter.Entity);
        Text("entity_id", "eid", filter.EntityId);
        Text("actor", "actor", filter.Actor);
        if (!string.IsNullOrWhiteSpace(filter.ActionPrefix))
        {
            // starts_with, not LIKE: the prefix is data, its % and _ mean nothing.
            where.Append(" AND starts_with(action, @action)");
            cmd.Parameters.AddWithValue("action", filter.ActionPrefix.Trim());
        }

        if (filter.From is { } from)
        {
            where.Append(" AND occurred_at >= @from");
            cmd.Parameters.AddWithValue("from", from.UtcDateTime);
        }

        if (filter.To is { } to)
        {
            where.Append(" AND occurred_at < @to");
            cmd.Parameters.AddWithValue("to", to.UtcDateTime);
        }

        if (filter.BeforeSeq is { } before)
        {
            where.Append(" AND seq < @before");
            cmd.Parameters.AddWithValue("before", before);
        }

        cmd.Parameters.AddWithValue("limit", filter.Limit);
        cmd.CommandText = $"SELECT {Columns} FROM audit_log WHERE {where} ORDER BY seq DESC LIMIT @limit";
        return await ReadAsync(cmd, cancellationToken);
    }

    public async Task<IReadOnlyList<StoredLine>> AboutUserAsync(IUnitOfWork unit, string actor, string usernameKey, DateTime since, int limit, CancellationToken cancellationToken)
    {
        var s = Scope(unit);
        await using var cmd = s.Command(
            $"""
            SELECT {Columns} FROM audit_log
            WHERE tenant_id = @t AND occurred_at >= @since
              AND (actor = @actor OR on_behalf_of = @actor OR (entity = 'username' AND entity_id = @key))
            ORDER BY seq DESC LIMIT @limit
            """);
        cmd.Parameters.AddWithValue("t", s.Tenant.Id.Value);
        cmd.Parameters.AddWithValue("since", since);
        cmd.Parameters.AddWithValue("actor", actor);
        cmd.Parameters.AddWithValue("key", usernameKey);
        cmd.Parameters.AddWithValue("limit", limit);
        return await ReadAsync(cmd, cancellationToken);
    }

    public async Task<IReadOnlyList<SessionOrigin>> SessionOriginsAsync(IUnitOfWork unit, IReadOnlyCollection<Guid> sessions, CancellationToken cancellationToken)
    {
        if (sessions.Count == 0)
        {
            return [];
        }

        var s = Scope(unit);
        await using var cmd = s.Command(
            """
            SELECT entity_id, occurred_at, data FROM audit_log
            WHERE tenant_id = @t AND action = 'identity.login.succeeded' AND entity = 'session' AND entity_id = ANY(@ids)
            """);
        cmd.Parameters.AddWithValue("t", s.Tenant.Id.Value);
        cmd.Parameters.Add(new NpgsqlParameter("ids", NpgsqlDbType.Array | NpgsqlDbType.Text) { Value = sessions.Select(g => g.ToString()).ToArray() });
        await using var r = await cmd.ExecuteReaderAsync(cancellationToken);
        var list = new List<SessionOrigin>();
        while (await r.ReadAsync(cancellationToken))
        {
            using var doc = JsonDocument.Parse(r.GetString(2));
            string? Field(string name) => doc.RootElement.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;
            list.Add(new SessionOrigin(Guid.Parse(r.GetString(0)), r.GetDateTime(1), Field("kind"), Field("ip"), Field("agent")));
        }

        return list;
    }

    public async Task InsertRunAsync(IUnitOfWork unit, IntegrityRun run, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(run);
        var s = Scope(unit);
        await using var cmd = s.Command(
            """
            INSERT INTO integrity_runs (id, tenant_id, ran_at, ran_by, ok, lines_checked, head_seq, anchoring, anchors_checked, anchored_seq, findings)
            VALUES (@id, @t, @at, @by, @ok, @lines, @head, @anchoring, @anchors, @anchored, @findings::jsonb)
            """);
        cmd.Parameters.AddWithValue("id", run.Id);
        cmd.Parameters.AddWithValue("t", s.Tenant.Id.Value);
        cmd.Parameters.AddWithValue("at", run.RanAt);
        cmd.Parameters.AddWithValue("by", run.RanBy);
        cmd.Parameters.AddWithValue("ok", run.Ok);
        cmd.Parameters.AddWithValue("lines", run.LinesChecked);
        cmd.Parameters.AddWithValue("head", run.HeadSeq);
        cmd.Parameters.AddWithValue("anchoring", run.Anchoring);
        cmd.Parameters.AddWithValue("anchors", run.AnchorsChecked);
        cmd.Parameters.Add(new NpgsqlParameter("anchored", NpgsqlDbType.Bigint) { Value = run.AnchoredSeq is { } a ? a : DBNull.Value });
        cmd.Parameters.AddWithValue("findings", run.Findings);
        await cmd.ExecuteNonQueryAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<(long Seq, DateTime RanAt)>> AnchoredSeqsAsync(IUnitOfWork unit, CancellationToken cancellationToken)
    {
        var s = Scope(unit);
        await using var cmd = s.Command("SELECT anchored_seq, ran_at FROM integrity_runs WHERE tenant_id = @t AND anchored_seq IS NOT NULL ORDER BY anchored_seq");
        cmd.Parameters.AddWithValue("t", s.Tenant.Id.Value);
        await using var r = await cmd.ExecuteReaderAsync(cancellationToken);
        var list = new List<(long, DateTime)>();
        while (await r.ReadAsync(cancellationToken))
        {
            list.Add((r.GetInt64(0), r.GetDateTime(1)));
        }

        return list;
    }

    public async Task<ActivityCounts> ActivityCountsAsync(IUnitOfWork unit, string actor, string usernameKey, DateTime since, CancellationToken cancellationToken)
    {
        var s = Scope(unit);
        await using var cmd = s.Command(
            """
            SELECT
                count(*) FILTER (WHERE actor = @actor AND action = 'identity.login.succeeded'),
                count(*) FILTER (WHERE action IN ('identity.login.failed', 'identity.login.refused_locked', 'identity.password.wrong_current')),
                count(*) FILTER (WHERE action = 'identity.login.locked'),
                count(*) FILTER (WHERE (actor = @actor OR on_behalf_of = @actor) AND NOT starts_with(action, 'identity.'))
            FROM audit_log
            WHERE tenant_id = @t AND occurred_at >= @since
              AND (actor = @actor OR on_behalf_of = @actor OR (entity = 'username' AND entity_id = @key))
            """);
        cmd.Parameters.AddWithValue("t", s.Tenant.Id.Value);
        cmd.Parameters.AddWithValue("since", since);
        cmd.Parameters.AddWithValue("actor", actor);
        cmd.Parameters.AddWithValue("key", usernameKey);
        await using var r = await cmd.ExecuteReaderAsync(cancellationToken);
        await r.ReadAsync(cancellationToken);
        return new ActivityCounts((int)r.GetInt64(0), (int)r.GetInt64(1), (int)r.GetInt64(2), (int)r.GetInt64(3));
    }

    public async Task<IReadOnlyList<StoredLine>> SignInsAsync(IUnitOfWork unit, string actor, DateTime since, int limit, CancellationToken cancellationToken)
    {
        var s = Scope(unit);
        await using var cmd = s.Command(
            $"""
            SELECT {Columns} FROM audit_log
            WHERE tenant_id = @t AND occurred_at >= @since AND actor = @actor AND action = 'identity.login.succeeded'
            ORDER BY seq DESC LIMIT @limit
            """);
        cmd.Parameters.AddWithValue("t", s.Tenant.Id.Value);
        cmd.Parameters.AddWithValue("since", since);
        cmd.Parameters.AddWithValue("actor", actor);
        cmd.Parameters.AddWithValue("limit", limit);
        return await ReadAsync(cmd, cancellationToken);
    }

    public async Task<IReadOnlyList<IntegrityRun>> RunsAsync(IUnitOfWork unit, int limit, CancellationToken cancellationToken)
    {
        var s = Scope(unit);
        await using var cmd = s.Command(
            """
            SELECT id, ran_at, ran_by, ok, lines_checked, head_seq, anchoring, anchors_checked, anchored_seq, findings::text
            FROM integrity_runs WHERE tenant_id = @t ORDER BY ran_at DESC, id DESC LIMIT @limit
            """);
        cmd.Parameters.AddWithValue("t", s.Tenant.Id.Value);
        cmd.Parameters.AddWithValue("limit", limit);
        await using var r = await cmd.ExecuteReaderAsync(cancellationToken);
        var list = new List<IntegrityRun>();
        while (await r.ReadAsync(cancellationToken))
        {
            list.Add(new IntegrityRun(r.GetGuid(0), r.GetDateTime(1), r.GetString(2), r.GetBoolean(3), r.GetInt64(4), r.GetInt64(5), r.GetBoolean(6), r.GetInt32(7),
                r.IsDBNull(8) ? null : r.GetInt64(8), r.GetString(9)));
        }

        return list;
    }

    private static async Task<IReadOnlyList<StoredLine>> ReadAsync(NpgsqlCommand cmd, CancellationToken cancellationToken)
    {
        await using var r = await cmd.ExecuteReaderAsync(cancellationToken);
        var list = new List<StoredLine>();
        while (await r.ReadAsync(cancellationToken))
        {
            list.Add(new StoredLine(r.GetInt64(0), r.GetDateTime(1), r.GetString(2), r.IsDBNull(3) ? null : r.GetString(3), r.GetString(4), r.GetString(5),
                r.GetString(6), r.GetString(7), r.IsDBNull(8) ? null : r.GetGuid(8)));
        }

        return list;
    }

    private static INpgsqlTransactionScope Scope(IUnitOfWork unit) => (INpgsqlTransactionScope)unit;
}

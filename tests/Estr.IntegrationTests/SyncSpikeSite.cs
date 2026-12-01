using System.Data;
using System.Globalization;
using System.Text.Json;
using Npgsql;
using NpgsqlTypes;

namespace Estr.IntegrationTests;

/// <summary>
/// A site server: its own PostgreSQL, an outbox written in the same transaction as the local change, and a local document state
/// (tentative, then committed / rejected(reason) / compensated(link)) that only the centre's results move.
/// </summary>
public sealed class SyncSite(string siteId, NpgsqlDataSource db)
{
    public string SiteId => siteId;

    public NpgsqlDataSource Db => db;

    public async Task SetLocalStockAsync(string item, decimal qty, CancellationToken ct)
    {
        await using var cmd = db.CreateCommand("INSERT INTO local_stock VALUES (@i, @q) ON CONFLICT (item) DO UPDATE SET qty = @q");
        cmd.Parameters.AddWithValue("i", item);
        cmd.Parameters.AddWithValue("q", qty);
        await cmd.ExecuteNonQueryAsync(ct);
    }

    public async Task<decimal> LocalStockAsync(string item, CancellationToken ct)
    {
        await using var cmd = db.CreateCommand("SELECT qty FROM local_stock WHERE item = @i");
        cmd.Parameters.AddWithValue("i", item);
        return (decimal)(await cmd.ExecuteScalarAsync(ct))!;
    }

    /// <summary>Records one operation offline: counter, outbox row, tentative document and local effect, in one transaction.</summary>
    public async Task<SyncOperation> RecordAsync(string kind, Guid recordId, object payload, DateTimeOffset createdAt, CancellationToken ct,
        Guid[]? dependsOn = null, int schemaVersion = SyncSpikeRegistry.CurrentSchemaVersion)
    {
        var reg = SyncSpikeRegistry.Get(kind);
        await using var conn = await db.OpenConnectionAsync(ct);
        await using var tx = await conn.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct);
        var seq = await NextSeqAsync(conn, tx, ct);
        var op = new SyncOperation(Guid.CreateVersion7(), siteId, seq, kind, recordId, JsonSerializer.Serialize(payload), dependsOn ?? [],
            reg.DependencyCheck, reg.MergePolicy, schemaVersion, createdAt);
        await InsertOutboxAsync(conn, tx, op, ct);
        await InsertLocalDocAsync(conn, tx, op, ct);
        await tx.CommitAsync(ct);
        return op with { PayloadJson = await NormalisedPayloadAsync(op.OperationId, ct) };
    }

    public async Task<IReadOnlyList<SyncOperation>> PendingAsync(int limit, CancellationToken ct)
    {
        const string sql = "SELECT operation_id, site_id, seq, kind, record_id, payload::text, depends_on, dependency_check, merge_policy, schema_version, created_at " +
                           "FROM outbox WHERE status = 'pending' ORDER BY seq LIMIT @n";
        await using var cmd = db.CreateCommand(sql);
        cmd.Parameters.AddWithValue("n", limit);
        await using var r = await cmd.ExecuteReaderAsync(ct);
        var list = new List<SyncOperation>();
        while (await r.ReadAsync(ct))
        {
            list.Add(new SyncOperation(r.GetGuid(0), r.GetString(1), r.GetInt64(2), r.GetString(3), r.GetGuid(4), r.GetString(5), r.GetFieldValue<Guid[]>(6),
                r.GetString(7), r.GetString(8), r.GetInt32(9), r.GetFieldValue<DateTimeOffset>(10)));
        }

        return list;
    }

    public Task MarkAckedAsync(IEnumerable<Guid> operationIds, CancellationToken ct) => MarkStatusAsync(operationIds, "acked", ct);

    /// <summary>Outbox status after a push: acked when the centre stored the operation, refused when it refused the delivery (never resent).</summary>
    public async Task MarkStatusAsync(IEnumerable<Guid> operationIds, string status, CancellationToken ct)
    {
        await using var cmd = db.CreateCommand("UPDATE outbox SET status = @st WHERE operation_id = ANY(@ids)");
        cmd.Parameters.AddWithValue("st", status);
        cmd.Parameters.AddWithValue("ids", operationIds.ToArray());
        await cmd.ExecuteNonQueryAsync(ct);
    }

    /// <summary>
    /// Applies a centre verdict to the local document. Idempotent on message_id, so a re-delivered verdict changes nothing.
    /// A delivery refusal (scope delivery) is logged in site_rejection and moves the document only if it is not final yet, so a refused copy can
    /// never overwrite the verdict on the stored operation; seq_reused also moves the site counter to the centre's next free seq.
    /// A compensated stock issue reconciles local_stock to the centre's corrected balance less this site's later issues still in flight.
    /// </summary>
    public async Task<bool> ApplyResultAsync(CentreResult result, CancellationToken ct)
    {
        await using var conn = await db.OpenConnectionAsync(ct);
        await using var tx = await conn.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct);
        if (await ExecAsync(new LocalTx(conn, tx, ct), "INSERT INTO site_inbox VALUES (@m) ON CONFLICT DO NOTHING", ("m", result.MessageId)) == 0)
        {
            return false;
        }

        if (result.Scope == CentreResult.DeliveryScope)
        {
            await ApplyRefusalAsync(conn, tx, result, ct);
        }
        else
        {
            await ExecAsync(new LocalTx(conn, tx, ct), "UPDATE local_doc SET state = @s, reason = @r, link = @l WHERE operation_id = @o",
                ("s", result.Outcome), ("r", result.Reason), ("l", result.Link), ("o", result.OperationId));
            if (result.Outcome == CentreResult.Compensated && result.CorrectionJson is not null)
            {
                await ReconcileStockAsync(conn, tx, result, ct);
            }
        }

        await tx.CommitAsync(ct);
        return true;
    }

    private static async Task ApplyRefusalAsync(NpgsqlConnection conn, NpgsqlTransaction tx, CentreResult result, CancellationToken ct)
    {
        await ExecAsync(new LocalTx(conn, tx, ct), "INSERT INTO site_rejection VALUES (@m, @o, @c, @r, @l)",
            ("m", result.MessageId), ("o", result.OperationId), ("c", result.ReasonCode), ("r", result.Reason), ("l", result.Link));
        await ExecAsync(new LocalTx(conn, tx, ct), "UPDATE local_doc SET state = 'rejected', reason = @r, link = @l WHERE operation_id = @o AND state IN ('tentative','parked')",
            ("r", result.Reason), ("l", result.Link), ("o", result.OperationId));
        if (result.ReasonCode == "seq_reused" && result.Link is { } link && link.StartsWith("next_seq/", StringComparison.Ordinal))
        {
            var next = long.Parse(link["next_seq/".Length..], CultureInfo.InvariantCulture);
            await ExecAsync(new LocalTx(conn, tx, ct), "UPDATE site_counter SET last_seq = GREATEST(last_seq, @n - 1) WHERE site_id = (SELECT site_id FROM outbox WHERE operation_id = @o)",
                ("n", next), ("o", result.OperationId));
        }
    }

    private static async Task ReconcileStockAsync(NpgsqlConnection conn, NpgsqlTransaction tx, CentreResult result, CancellationToken ct)
    {
        using var json = JsonDocument.Parse(result.CorrectionJson!);
        var item = json.RootElement.GetProperty("item").GetString()!;
        var balance = json.RootElement.GetProperty("balance").GetDecimal();
        const string sql = """
            UPDATE local_stock SET qty = @b - (
              SELECT COALESCE(sum((o.payload->>'qty')::numeric), 0) FROM outbox o JOIN local_doc d USING (operation_id)
              WHERE o.kind = 'stock.issue' AND o.payload->>'item' = @i AND d.state IN ('tentative','parked')
                AND o.seq > (SELECT seq FROM outbox WHERE operation_id = @o))
            WHERE item = @i RETURNING qty
            """;
        await using var cmd = new NpgsqlCommand(sql, conn, tx);
        cmd.Parameters.AddWithValue("b", balance);
        cmd.Parameters.AddWithValue("i", item);
        cmd.Parameters.AddWithValue("o", result.OperationId);
        var after = (decimal)(await cmd.ExecuteScalarAsync(ct))!;
        await ExecAsync(new LocalTx(conn, tx, ct), "INSERT INTO local_correction VALUES (@m, @o, @i, @b, @a)",
            ("m", result.MessageId), ("o", result.OperationId), ("i", item), ("b", balance), ("a", after));
    }

    private sealed record LocalTx(NpgsqlConnection Conn, NpgsqlTransaction Tx, CancellationToken Ct);

    private static async Task<int> ExecAsync(LocalTx local, string sql, params (string Name, object? Value)[] args)
    {
        await using var cmd = new NpgsqlCommand(sql, local.Conn, local.Tx);
        foreach (var (name, value) in args)
        {
            cmd.Parameters.AddWithValue(name, value ?? DBNull.Value);
        }

        return await cmd.ExecuteNonQueryAsync(local.Ct);
    }

    public async Task<(string State, string? Reason, string? Link)> DocAsync(Guid operationId, CancellationToken ct)
    {
        await using var cmd = db.CreateCommand("SELECT state, reason, link FROM local_doc WHERE operation_id = @o");
        cmd.Parameters.AddWithValue("o", operationId);
        await using var r = await cmd.ExecuteReaderAsync(ct);
        await r.ReadAsync(ct);
        return (r.GetString(0), r.IsDBNull(1) ? null : r.GetString(1), r.IsDBNull(2) ? null : r.GetString(2));
    }

    /// <summary>Count and order-sensitive hash of the outbox, computed by PostgreSQL, comparable with <see cref="SyncCentre.InboxDigestAsync"/>.</summary>
    public async Task<(long Count, string Hash)> OutboxDigestAsync(CancellationToken ct)
    {
        await using var cmd = db.CreateCommand(
            "SELECT count(*), COALESCE(encode(sha256(convert_to(string_agg(operation_id::text || ':' || seq::text, ',' ORDER BY seq), 'UTF8')), 'hex'), '') FROM outbox");
        await using var r = await cmd.ExecuteReaderAsync(ct);
        await r.ReadAsync(ct);
        return (r.GetInt64(0), r.GetString(1));
    }

    private async Task<string> NormalisedPayloadAsync(Guid operationId, CancellationToken ct)
    {
        await using var cmd = db.CreateCommand("SELECT payload::text FROM outbox WHERE operation_id = @o");
        cmd.Parameters.AddWithValue("o", operationId);
        return (string)(await cmd.ExecuteScalarAsync(ct))!;
    }

    private async Task<long> NextSeqAsync(NpgsqlConnection conn, NpgsqlTransaction tx, CancellationToken ct)
    {
        // gapless per-site counter; a table identity would not survive a site that creates its tables offline (skill, "ما لا تفعله")
        await using var cmd = new NpgsqlCommand(
            "INSERT INTO site_counter VALUES (@s, 1) ON CONFLICT (site_id) DO UPDATE SET last_seq = site_counter.last_seq + 1 RETURNING last_seq", conn, tx);
        cmd.Parameters.AddWithValue("s", siteId);
        return (long)(await cmd.ExecuteScalarAsync(ct))!;
    }

    private static async Task InsertOutboxAsync(NpgsqlConnection conn, NpgsqlTransaction tx, SyncOperation op, CancellationToken ct)
    {
        await using var cmd = new NpgsqlCommand(
            "INSERT INTO outbox (operation_id, site_id, seq, kind, record_id, payload, depends_on, dependency_check, merge_policy, schema_version, created_at) " +
            "VALUES (@o, @s, @q, @k, @r, @p, @d, @c, @m, @v, @t)", conn, tx);
        cmd.Parameters.AddWithValue("o", op.OperationId);
        cmd.Parameters.AddWithValue("s", op.SiteId);
        cmd.Parameters.AddWithValue("q", op.Seq);
        cmd.Parameters.AddWithValue("k", op.Kind);
        cmd.Parameters.AddWithValue("r", op.RecordId);
        cmd.Parameters.Add(new NpgsqlParameter("p", NpgsqlDbType.Jsonb) { Value = op.PayloadJson });
        cmd.Parameters.AddWithValue("d", op.DependsOn);
        cmd.Parameters.AddWithValue("c", op.DependencyCheck);
        cmd.Parameters.AddWithValue("m", op.MergePolicy);
        cmd.Parameters.AddWithValue("v", op.SchemaVersion);
        cmd.Parameters.AddWithValue("t", op.CreatedAt);
        await cmd.ExecuteNonQueryAsync(ct);
    }

    private static async Task InsertLocalDocAsync(NpgsqlConnection conn, NpgsqlTransaction tx, SyncOperation op, CancellationToken ct)
    {
        using var json = JsonDocument.Parse(op.PayloadJson);
        decimal? amount = json.RootElement.TryGetProperty("amount", out var a) ? a.GetDecimal() : null;
        await using (var cmd = new NpgsqlCommand("INSERT INTO local_doc VALUES (@o, @k, @a, 'tentative', NULL, NULL)", conn, tx))
        {
            cmd.Parameters.AddWithValue("o", op.OperationId);
            cmd.Parameters.AddWithValue("k", op.Kind);
            cmd.Parameters.AddWithValue("a", (object?)amount ?? DBNull.Value);
            await cmd.ExecuteNonQueryAsync(ct);
        }

        if (op.Kind == "stock.issue")
        {
            await using var stock = new NpgsqlCommand("UPDATE local_stock SET qty = qty - @q WHERE item = @i", conn, tx);
            stock.Parameters.AddWithValue("q", json.RootElement.GetProperty("qty").GetDecimal());
            stock.Parameters.AddWithValue("i", json.RootElement.GetProperty("item").GetString()!);
            await stock.ExecuteNonQueryAsync(ct);
        }
    }

    public override string ToString() => string.Create(CultureInfo.InvariantCulture, $"site {siteId}");
}

using Npgsql;

namespace Estr.Persistence;

/// <summary>Reads a tenant's audit chain (every line and the head) inside the caller's transaction, which should be one snapshot.</summary>
public static class AuditLog
{
    /// <summary>
    /// <paramref name="prefix"/> is empty when search_path is the tenant schema (a unit of work), or the quoted schema and a
    /// dot (the owner's connection).
    /// </summary>
    public static async Task<(List<AuditLine> Lines, AuditHead? Head)> ReadChainAsync(
        NpgsqlConnection connection, NpgsqlTransaction transaction, string prefix, Guid tenantId, CancellationToken cancellationToken)
    {
        var lines = new List<AuditLine>();
        await using (var cmd = new NpgsqlCommand(
            $"SELECT tenant_id, seq, occurred_at, actor, on_behalf_of, correlation_id, action, entity, entity_id, data, prev_hash, hash, hash_version, session_id FROM {prefix}audit_log ORDER BY seq, tenant_id",
            connection, transaction))
        await using (var r = await cmd.ExecuteReaderAsync(cancellationToken))
        {
            while (await r.ReadAsync(cancellationToken))
            {
                lines.Add(new AuditLine(
                    r.GetGuid(0), r.GetInt64(1), r.GetDateTime(2), r.GetString(3), r.IsDBNull(4) ? null : r.GetString(4), r.GetString(5), r.GetString(6),
                    r.GetString(7), r.GetString(8), r.GetString(9), r.GetString(10), r.GetString(11), r.GetInt16(12), r.IsDBNull(13) ? null : r.GetGuid(13)));
            }
        }

        await using var head = new NpgsqlCommand($"SELECT last_seq, last_hash FROM {prefix}audit_chain_head WHERE tenant_id = @t", connection, transaction);
        head.Parameters.AddWithValue("t", tenantId);
        await using var h = await head.ExecuteReaderAsync(cancellationToken);
        return (lines, await h.ReadAsync(cancellationToken) ? new AuditHead(h.GetInt64(0), h.GetString(1)) : null);
    }
}

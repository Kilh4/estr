using Estr.Contracts.Abstractions;
using Estr.Persistence;
using Estr.Platform.Diagnostics.Application;
using Estr.Platform.Diagnostics.Domain;

namespace Estr.Platform.Diagnostics.Infrastructure;

public sealed class NpgsqlPingStore : IPingStore
{
    public async Task InsertAsync(IUnitOfWork unitOfWork, Ping ping, CancellationToken cancellationToken)
    {
        var scope = (INpgsqlTransactionScope)unitOfWork;
        await using var cmd = scope.Command("INSERT INTO ping (id, tenant_id, message, created_by, created_at) VALUES (@id, @t, @m, @by, @at)");
        cmd.Parameters.AddWithValue("id", ping.Id);
        cmd.Parameters.AddWithValue("t", scope.Tenant.Id.Value);
        cmd.Parameters.AddWithValue("m", ping.Message);
        cmd.Parameters.AddWithValue("by", ping.CreatedBy);
        cmd.Parameters.AddWithValue("at", ping.CreatedAt);
        await cmd.ExecuteNonQueryAsync(cancellationToken);
    }

    public async Task<(Ping Ping, long AuditSeq)?> FindAsync(IUnitOfWork unitOfWork, Guid id, CancellationToken cancellationToken)
    {
        var scope = (INpgsqlTransactionScope)unitOfWork;
        await using var cmd = scope.Command(
            """
            SELECT p.id, p.message, p.created_by, p.created_at,
                   COALESCE((SELECT max(a.seq) FROM audit_log a WHERE a.entity = 'ping' AND a.entity_id = p.id::text), 0)
            FROM ping p WHERE p.id = @id
            """);
        cmd.Parameters.AddWithValue("id", id);
        await using var reader = await cmd.ExecuteReaderAsync(cancellationToken);
        if (!await reader.ReadAsync(cancellationToken))
        {
            return null;
        }

        return (Ping.Restore(reader.GetGuid(0), reader.GetString(1), reader.GetString(2), reader.GetDateTime(3)), reader.GetInt64(4));
    }
}

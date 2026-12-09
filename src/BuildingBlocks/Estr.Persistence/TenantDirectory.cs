using System.Collections.Concurrent;
using Estr.Kernel;
using Npgsql;

namespace Estr.Persistence;

public sealed record TenantInfo(TenantId Id, string Code, string Host, string Schema, string DisplayName);

/// <summary>Resolves a tenant from its host or id (platform.tenants). Cached; a miss goes to the database.</summary>
public sealed class TenantDirectory(NpgsqlDataSource dataSource)
{
    private readonly ConcurrentDictionary<string, TenantInfo> byHost = new(StringComparer.Ordinal);
    private readonly ConcurrentDictionary<Guid, TenantInfo> byId = new();

    public async Task<TenantInfo?> FindByHostAsync(string host, CancellationToken cancellationToken)
    {
        var key = host.ToLowerInvariant();
        if (byHost.TryGetValue(key, out var cached))
        {
            return cached;
        }

        return await LoadAsync("host = @v", key, cancellationToken);
    }

    public async Task<TenantInfo?> FindByIdAsync(TenantId id, CancellationToken cancellationToken)
    {
        if (byId.TryGetValue(id.Require(), out var cached))
        {
            return cached;
        }

        return await LoadAsync("id = @v", id.Value, cancellationToken);
    }

    public async Task<IReadOnlyList<TenantInfo>> ListAsync(CancellationToken cancellationToken)
    {
        await using var cmd = dataSource.CreateCommand("SELECT id, code, host, schema_name, display_name FROM platform.tenants ORDER BY code");
        await using var reader = await cmd.ExecuteReaderAsync(cancellationToken);
        var list = new List<TenantInfo>();
        while (await reader.ReadAsync(cancellationToken))
        {
            list.Add(Remember(Read(reader)));
        }

        return list;
    }

    private async Task<TenantInfo?> LoadAsync(string where, object value, CancellationToken cancellationToken)
    {
        await using var cmd = dataSource.CreateCommand($"SELECT id, code, host, schema_name, display_name FROM platform.tenants WHERE {where}");
        cmd.Parameters.AddWithValue("v", value);
        await using var reader = await cmd.ExecuteReaderAsync(cancellationToken);
        return await reader.ReadAsync(cancellationToken) ? Remember(Read(reader)) : null;
    }

    private static TenantInfo Read(NpgsqlDataReader r) =>
        new(new TenantId(r.GetGuid(0)), r.GetString(1), r.GetString(2), r.GetString(3), r.GetString(4));

    private TenantInfo Remember(TenantInfo t)
    {
        byHost[t.Host] = t;
        byId[t.Id.Value] = t;
        return t;
    }
}

using Estr.Contracts.Abstractions;
using Estr.Persistence;
using Estr.Platform.Identity.Contracts;
using Estr.Platform.Identity.Domain;

namespace Estr.Platform.Identity.Infrastructure;

public sealed class NpgsqlUserDirectory : IUserDirectory
{
    public async Task<UserRef?> FindByUsernameAsync(IUnitOfWork unit, string username, CancellationToken cancellationToken)
    {
        var key = UsernameKey.Of(username);
        if (key is null)
        {
            return null;
        }

        return await FindAsync(unit, "username_key = @v", key, cancellationToken);
    }

    public Task<UserRef?> FindByIdAsync(IUnitOfWork unit, Guid id, CancellationToken cancellationToken) =>
        FindAsync(unit, "id = @v", id, cancellationToken);

    private static async Task<UserRef?> FindAsync(IUnitOfWork unit, string where, object value, CancellationToken cancellationToken)
    {
        var s = (INpgsqlTransactionScope)unit;
        await using var cmd = s.Command($"SELECT id, username, username_key, display_name, status FROM users WHERE tenant_id = @t AND {where}");
        cmd.Parameters.AddWithValue("t", s.Tenant.Id.Value);
        cmd.Parameters.AddWithValue("v", value);
        await using var r = await cmd.ExecuteReaderAsync(cancellationToken);
        return await r.ReadAsync(cancellationToken) ? new UserRef(r.GetGuid(0), r.GetString(1), r.GetString(2), r.GetString(3), r.GetString(4) == "active") : null;
    }
}

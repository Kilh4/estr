using Estr.Contracts.Abstractions;
using Estr.Persistence;
using Estr.Platform.Identity.Application;
using Estr.Platform.Identity.Domain;
using Npgsql;
using NpgsqlTypes;

namespace Estr.Platform.Identity.Infrastructure;

public sealed class NpgsqlIdentityStore : IIdentityStore
{
    public async Task<SecurityPolicy> PolicyAsync(IUnitOfWork unit, CancellationToken cancellationToken)
    {
        var s = Scope(unit);
        await using var cmd = s.Command(
            "SELECT min_length, classes, history, lock_after, lock_minutes, lock_max_minutes, failure_window_hours, lock_memory_days, idle_minutes, absolute_hours FROM security_policy WHERE tenant_id = @t");
        cmd.Parameters.AddWithValue("t", s.Tenant.Id.Value);
        await using var r = await cmd.ExecuteReaderAsync(cancellationToken);
        if (!await r.ReadAsync(cancellationToken))
        {
            throw new InvalidOperationException($"Tenant '{s.Tenant.Code}' has no security policy row; apply migration 0002_identity.");
        }

        return new SecurityPolicy(r.GetInt32(0), r.GetInt32(1), r.GetInt32(2), r.GetInt32(3), r.GetInt32(4), r.GetInt32(5), r.GetInt32(6), r.GetInt32(7), r.GetInt32(8), r.GetInt32(9));
    }

    public async Task<ThrottleState> LockThrottleAsync(IUnitOfWork unit, string usernameKey, CancellationToken cancellationToken)
    {
        var s = Scope(unit);
        await using (var ensure = s.Command("INSERT INTO login_throttle (tenant_id, username_key) VALUES (@t, @k) ON CONFLICT DO NOTHING"))
        {
            ensure.Parameters.AddWithValue("t", s.Tenant.Id.Value);
            ensure.Parameters.AddWithValue("k", usernameKey);
            await ensure.ExecuteNonQueryAsync(cancellationToken);
        }

        await using var cmd = s.Command("SELECT failed, locks, locked_until, last_failure_at FROM login_throttle WHERE tenant_id = @t AND username_key = @k FOR UPDATE");
        cmd.Parameters.AddWithValue("t", s.Tenant.Id.Value);
        cmd.Parameters.AddWithValue("k", usernameKey);
        await using var r = await cmd.ExecuteReaderAsync(cancellationToken);
        await r.ReadAsync(cancellationToken);
        return new ThrottleState(r.GetInt32(0), r.GetInt32(1), r.IsDBNull(2) ? null : r.GetDateTime(2), r.IsDBNull(3) ? null : r.GetDateTime(3));
    }

    public async Task SaveThrottleAsync(IUnitOfWork unit, string usernameKey, ThrottleState state, CancellationToken cancellationToken)
    {
        var s = Scope(unit);
        await using var cmd = s.Command("UPDATE login_throttle SET failed = @f, locks = @l, locked_until = @u, last_failure_at = @a WHERE tenant_id = @t AND username_key = @k");
        cmd.Parameters.AddWithValue("t", s.Tenant.Id.Value);
        cmd.Parameters.AddWithValue("k", usernameKey);
        cmd.Parameters.AddWithValue("f", state.Failed);
        cmd.Parameters.AddWithValue("l", state.Locks);
        cmd.Parameters.Add(Nullable("u", state.LockedUntil));
        cmd.Parameters.Add(Nullable("a", state.LastFailureAt));
        await cmd.ExecuteNonQueryAsync(cancellationToken);
    }

    public Task<UserRecord?> FindUserByKeyAsync(IUnitOfWork unit, string usernameKey, CancellationToken cancellationToken) =>
        FindUserAsync(unit, "username_key = @v", usernameKey, forUpdate: false, cancellationToken);

    public Task<UserRecord?> FindUserByIdForUpdateAsync(IUnitOfWork unit, Guid userId, CancellationToken cancellationToken) =>
        FindUserAsync(unit, "id = @v", userId, forUpdate: true, cancellationToken);

    public async Task InsertUserAsync(IUnitOfWork unit, UserRecord user, DateTime at, string createdBy, CancellationToken cancellationToken)
    {
        var s = Scope(unit);
        await using var cmd = s.Command(
            """
            INSERT INTO users (id, tenant_id, username, username_key, display_name, password_hash, password_changed_at, status, created_at, created_by)
            VALUES (@id, @t, @u, @k, @d, @h, @at, @st, @at, @by)
            """);
        cmd.Parameters.AddWithValue("id", user.Id);
        cmd.Parameters.AddWithValue("t", s.Tenant.Id.Value);
        cmd.Parameters.AddWithValue("u", user.Username);
        cmd.Parameters.AddWithValue("k", user.UsernameKey);
        cmd.Parameters.AddWithValue("d", user.DisplayName);
        cmd.Parameters.AddWithValue("h", user.PasswordHash);
        cmd.Parameters.AddWithValue("st", user.Status);
        cmd.Parameters.AddWithValue("at", at);
        cmd.Parameters.AddWithValue("by", createdBy);
        await cmd.ExecuteNonQueryAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<string>> PreviousHashesAsync(IUnitOfWork unit, Guid userId, int count, CancellationToken cancellationToken)
    {
        if (count <= 0)
        {
            return [];
        }

        var s = Scope(unit);
        await using var cmd = s.Command("SELECT password_hash FROM password_history WHERE tenant_id = @t AND user_id = @u ORDER BY replaced_at DESC LIMIT @n -- estr-allow:order-unique replaced_at is unique per user (primary key tenant, user, replaced_at)");
        cmd.Parameters.AddWithValue("t", s.Tenant.Id.Value);
        cmd.Parameters.AddWithValue("u", userId);
        cmd.Parameters.AddWithValue("n", count);
        await using var r = await cmd.ExecuteReaderAsync(cancellationToken);
        var list = new List<string>();
        while (await r.ReadAsync(cancellationToken))
        {
            list.Add(r.GetString(0));
        }

        return list;
    }

    public async Task ReplacePasswordAsync(IUnitOfWork unit, Guid userId, string oldHash, string newHash, DateTime at, CancellationToken cancellationToken)
    {
        var s = Scope(unit);
        await using (var history = s.Command("INSERT INTO password_history (tenant_id, user_id, replaced_at, password_hash) VALUES (@t, @u, @at, @h)"))
        {
            history.Parameters.AddWithValue("t", s.Tenant.Id.Value);
            history.Parameters.AddWithValue("u", userId);
            history.Parameters.AddWithValue("at", at);
            history.Parameters.AddWithValue("h", oldHash);
            await history.ExecuteNonQueryAsync(cancellationToken);
        }

        await using var update = s.Command("UPDATE users SET password_hash = @h, password_changed_at = @at WHERE tenant_id = @t AND id = @u");
        update.Parameters.AddWithValue("t", s.Tenant.Id.Value);
        update.Parameters.AddWithValue("u", userId);
        update.Parameters.AddWithValue("h", newHash);
        update.Parameters.AddWithValue("at", at);
        await update.ExecuteNonQueryAsync(cancellationToken);
    }

    public async Task UpgradeHashAsync(IUnitOfWork unit, Guid userId, string newHash, CancellationToken cancellationToken)
    {
        var s = Scope(unit);
        await using var cmd = s.Command("UPDATE users SET password_hash = @h WHERE tenant_id = @t AND id = @u");
        cmd.Parameters.AddWithValue("t", s.Tenant.Id.Value);
        cmd.Parameters.AddWithValue("u", userId);
        cmd.Parameters.AddWithValue("h", newHash);
        await cmd.ExecuteNonQueryAsync(cancellationToken);
    }

    public async Task InsertSessionAsync(IUnitOfWork unit, NewSession session, CancellationToken cancellationToken)
    {
        var s = Scope(unit);
        await using var cmd = s.Command(
            """
            INSERT INTO sessions (id, tenant_id, user_id, token_hash, csrf_hash, kind, user_agent, ip, created_at, last_seen_at)
            VALUES (@id, @t, @u, @th, @ch, @k, @ua, @ip, @at, @at)
            """);
        cmd.Parameters.AddWithValue("id", session.Id);
        cmd.Parameters.AddWithValue("t", s.Tenant.Id.Value);
        cmd.Parameters.AddWithValue("u", session.UserId);
        cmd.Parameters.AddWithValue("th", session.TokenHash);
        cmd.Parameters.AddWithValue("ch", session.CsrfHash);
        cmd.Parameters.AddWithValue("k", session.Kind);
        cmd.Parameters.Add(new NpgsqlParameter("ua", NpgsqlDbType.Text) { Value = (object?)session.UserAgent ?? DBNull.Value });
        cmd.Parameters.Add(new NpgsqlParameter("ip", NpgsqlDbType.Text) { Value = (object?)session.Ip ?? DBNull.Value });
        cmd.Parameters.AddWithValue("at", session.At);
        await cmd.ExecuteNonQueryAsync(cancellationToken);
    }

    public async Task<SessionRecord?> FindSessionByTokenHashAsync(IUnitOfWork unit, string tokenHash, CancellationToken cancellationToken)
    {
        var s = Scope(unit);
        await using var cmd = s.Command(SessionSelect + " WHERE s.tenant_id = @t AND s.token_hash = @h");
        cmd.Parameters.AddWithValue("t", s.Tenant.Id.Value);
        cmd.Parameters.AddWithValue("h", tokenHash);
        await using var r = await cmd.ExecuteReaderAsync(cancellationToken);
        return await r.ReadAsync(cancellationToken) ? ReadSession(r) : null;
    }

    public async Task<bool> ReplaceCsrfAsync(IUnitOfWork unit, Guid userId, Guid sessionId, string csrfHash, CancellationToken cancellationToken)
    {
        var s = Scope(unit);
        await using var cmd = s.Command(
            "UPDATE sessions SET csrf_hash = @h WHERE tenant_id = @t AND id = @id AND user_id = @u AND kind = 'browser' AND revoked_at IS NULL");
        cmd.Parameters.AddWithValue("t", s.Tenant.Id.Value);
        cmd.Parameters.AddWithValue("id", sessionId);
        cmd.Parameters.AddWithValue("u", userId);
        cmd.Parameters.AddWithValue("h", csrfHash);
        return await cmd.ExecuteNonQueryAsync(cancellationToken) == 1;
    }

    public async Task TouchSessionAsync(IUnitOfWork unit, Guid sessionId, DateTime at, CancellationToken cancellationToken)
    {
        var s = Scope(unit);
        await using var cmd = s.Command("UPDATE sessions SET last_seen_at = @at WHERE tenant_id = @t AND id = @id AND revoked_at IS NULL");
        cmd.Parameters.AddWithValue("t", s.Tenant.Id.Value);
        cmd.Parameters.AddWithValue("id", sessionId);
        cmd.Parameters.AddWithValue("at", at);
        await cmd.ExecuteNonQueryAsync(cancellationToken);
    }

    public async Task<bool> RevokeSessionAsync(IUnitOfWork unit, Guid userId, Guid sessionId, string reason, DateTime at, CancellationToken cancellationToken)
    {
        var s = Scope(unit);
        await using var cmd = s.Command("UPDATE sessions SET revoked_at = @at, revoked_reason = @r WHERE tenant_id = @t AND id = @id AND user_id = @u AND revoked_at IS NULL");
        cmd.Parameters.AddWithValue("t", s.Tenant.Id.Value);
        cmd.Parameters.AddWithValue("id", sessionId);
        cmd.Parameters.AddWithValue("u", userId);
        cmd.Parameters.AddWithValue("r", reason);
        cmd.Parameters.AddWithValue("at", at);
        return await cmd.ExecuteNonQueryAsync(cancellationToken) == 1;
    }

    public async Task<int> RevokeOtherSessionsAsync(IUnitOfWork unit, Guid userId, Guid keepSessionId, string reason, DateTime at, CancellationToken cancellationToken)
    {
        var s = Scope(unit);
        await using var cmd = s.Command("UPDATE sessions SET revoked_at = @at, revoked_reason = @r WHERE tenant_id = @t AND user_id = @u AND id <> @keep AND revoked_at IS NULL");
        cmd.Parameters.AddWithValue("t", s.Tenant.Id.Value);
        cmd.Parameters.AddWithValue("u", userId);
        cmd.Parameters.AddWithValue("keep", keepSessionId);
        cmd.Parameters.AddWithValue("r", reason);
        cmd.Parameters.AddWithValue("at", at);
        return await cmd.ExecuteNonQueryAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<SessionRecord>> ActiveSessionsAsync(IUnitOfWork unit, Guid userId, CancellationToken cancellationToken)
    {
        var s = Scope(unit);
        await using var cmd = s.Command(SessionSelect + " WHERE s.tenant_id = @t AND s.user_id = @u AND s.revoked_at IS NULL ORDER BY s.created_at");
        cmd.Parameters.AddWithValue("t", s.Tenant.Id.Value);
        cmd.Parameters.AddWithValue("u", userId);
        await using var r = await cmd.ExecuteReaderAsync(cancellationToken);
        var list = new List<SessionRecord>();
        while (await r.ReadAsync(cancellationToken))
        {
            list.Add(ReadSession(r));
        }

        return list;
    }

    private const string SessionSelect =
        """
        SELECT s.id, s.user_id, s.csrf_hash, s.kind, s.created_at, s.last_seen_at, s.revoked_at, u.username, u.display_name, u.status, s.user_agent, s.ip
        FROM sessions s JOIN users u ON u.id = s.user_id AND u.tenant_id = s.tenant_id
        """;

    private static SessionRecord ReadSession(NpgsqlDataReader r) => new(
        r.GetGuid(0), r.GetGuid(1), r.GetString(2), r.GetString(3), r.GetDateTime(4), r.GetDateTime(5), r.IsDBNull(6) ? null : r.GetDateTime(6),
        r.GetString(7), r.GetString(8), r.GetString(9), r.IsDBNull(10) ? null : r.GetString(10), r.IsDBNull(11) ? null : r.GetString(11));

    private static async Task<UserRecord?> FindUserAsync(IUnitOfWork unit, string where, object value, bool forUpdate, CancellationToken cancellationToken)
    {
        var s = Scope(unit);
        await using var cmd = s.Command(
            $"SELECT id, username, username_key, display_name, password_hash, status FROM users WHERE tenant_id = @t AND {where}" + (forUpdate ? " FOR UPDATE" : string.Empty));
        cmd.Parameters.AddWithValue("t", s.Tenant.Id.Value);
        cmd.Parameters.AddWithValue("v", value);
        await using var r = await cmd.ExecuteReaderAsync(cancellationToken);
        return await r.ReadAsync(cancellationToken)
            ? new UserRecord(r.GetGuid(0), r.GetString(1), r.GetString(2), r.GetString(3), r.GetString(4), r.GetString(5))
            : null;
    }

    private static NpgsqlParameter Nullable(string name, DateTime? value) =>
        new(name, NpgsqlDbType.TimestampTz) { Value = value is { } v ? DateTime.SpecifyKind(v, DateTimeKind.Utc) : DBNull.Value };

    private static INpgsqlTransactionScope Scope(IUnitOfWork unit) => (INpgsqlTransactionScope)unit;
}

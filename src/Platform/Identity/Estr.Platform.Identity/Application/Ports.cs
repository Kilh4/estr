using Estr.Contracts.Abstractions;
using Estr.Kernel;
using Estr.Platform.Identity.Domain;

namespace Estr.Platform.Identity.Application;

public interface IPasswordHasher
{
    string Hash(string password);

    bool Verify(string password, string storedHash);

    /// <summary>True when the stored hash was made with weaker parameters than the current ones (upgraded at the next sign-in).</summary>
    bool NeedsRehash(string storedHash);

    /// <summary>A hash of nothing in particular, verified against when the user does not exist, so both paths cost the same time.</summary>
    string DummyHash { get; }
}

public sealed record UserRecord(Guid Id, string Username, string UsernameKey, string DisplayName, string PasswordHash, string Status);

public sealed record SessionRecord(
    Guid Id, Guid UserId, string CsrfHash, string Kind, DateTime CreatedAt, DateTime LastSeenAt, DateTime? RevokedAt,
    string Username, string DisplayName, string UserStatus, string? UserAgent, string? Ip);

public sealed record NewSession(Guid Id, Guid UserId, string TokenHash, string CsrfHash, string Kind, string? UserAgent, string? Ip, DateTime At);

/// <summary>Identity tables of the current tenant, inside the caller's unit of work.</summary>
public interface IIdentityStore
{
    Task<SecurityPolicy> PolicyAsync(IUnitOfWork unit, CancellationToken cancellationToken);

    /// <summary>Creates the row if missing and locks it, so concurrent attempts on one name are counted one after another.</summary>
    Task<ThrottleState> LockThrottleAsync(IUnitOfWork unit, string usernameKey, CancellationToken cancellationToken);

    Task SaveThrottleAsync(IUnitOfWork unit, string usernameKey, ThrottleState state, CancellationToken cancellationToken);

    Task<UserRecord?> FindUserByKeyAsync(IUnitOfWork unit, string usernameKey, CancellationToken cancellationToken);

    Task<UserRecord?> FindUserByIdForUpdateAsync(IUnitOfWork unit, Guid userId, CancellationToken cancellationToken);

    Task InsertUserAsync(IUnitOfWork unit, UserRecord user, DateTime at, string createdBy, CancellationToken cancellationToken);

    Task<IReadOnlyList<string>> PreviousHashesAsync(IUnitOfWork unit, Guid userId, int count, CancellationToken cancellationToken);

    Task ReplacePasswordAsync(IUnitOfWork unit, Guid userId, string oldHash, string newHash, DateTime at, CancellationToken cancellationToken);

    Task UpgradeHashAsync(IUnitOfWork unit, Guid userId, string newHash, CancellationToken cancellationToken);

    Task InsertSessionAsync(IUnitOfWork unit, NewSession session, CancellationToken cancellationToken);

    Task<SessionRecord?> FindSessionByTokenHashAsync(IUnitOfWork unit, string tokenHash, CancellationToken cancellationToken);

    Task TouchSessionAsync(IUnitOfWork unit, Guid sessionId, DateTime at, CancellationToken cancellationToken);

    /// <summary>Revokes one session of the user; false when it is not theirs, not found, or already ended.</summary>
    Task<bool> RevokeSessionAsync(IUnitOfWork unit, Guid userId, Guid sessionId, string reason, DateTime at, CancellationToken cancellationToken);

    Task<int> RevokeOtherSessionsAsync(IUnitOfWork unit, Guid userId, Guid keepSessionId, string reason, DateTime at, CancellationToken cancellationToken);

    Task<IReadOnlyList<SessionRecord>> ActiveSessionsAsync(IUnitOfWork unit, Guid userId, CancellationToken cancellationToken);

    /// <summary>Replaces the CSRF hash of a live browser session of the user; false when it is not theirs, not a browser session, or ended.</summary>
    Task<bool> ReplaceCsrfAsync(IUnitOfWork unit, Guid userId, Guid sessionId, string csrfHash, CancellationToken cancellationToken);
}

/// <summary>A command context whose actor becomes known during the command (sign-in learns who the user is).</summary>
public sealed class IdentityContext(TenantId tenant, string actor, string correlationId) : ICommandContext
{
    public TenantId Tenant { get; } = tenant;

    public string Actor { get; set; } = actor;

    public string? OnBehalfOf => null;

    public string CorrelationId { get; } = correlationId;

    /// <summary>Set by sign-in once the session exists, so the sign-in line names it.</summary>
    public Guid? SessionId { get; set; }
}

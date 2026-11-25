using Estr.Contracts.Abstractions;
using Estr.Kernel;

namespace Estr.Application;

/// <summary>Refused for lack of permission: answered 403 with a stable code and an Arabic sentence that says what to ask for.</summary>
public sealed class AccessDeniedException(string code, string message) : Exception(message)
{
    public string Code { get; } = code;
}

/// <summary>
/// A record the caller may not know exists: missing, in another tenant, or outside the caller's place. Answered 404, so
/// "not yours" and "not there" look the same (AGENTS.md: out of place is 404).
/// </summary>
public sealed class NotFoundException(string code, string message) : Exception(message)
{
    public string Code { get; } = code;
}

/// <summary>Who an actor string names (constitution 9: the audit records the real actor).</summary>
public static class Actors
{
    public const string UserPrefix = "user:";
    public const string SystemPrefix = "system:";

    /// <summary>The user's id when the actor is a signed-in user; otherwise null.</summary>
    public static Guid? UserId(string? actor) =>
        actor is not null && actor.StartsWith(UserPrefix, StringComparison.Ordinal) && Guid.TryParse(actor.AsSpan(UserPrefix.Length), out var id) ? id : null;

    /// <summary>A server process (migrator, worker, import). It acts on code paths the server chose, never on a request.</summary>
    public static bool IsSystem(string? actor) => actor is not null && actor.StartsWith(SystemPrefix, StringComparison.Ordinal);
}

/// <summary>
/// Access by job and by place (slice 10, docs/business-rules/access.md). A permission held over an organization unit covers
/// that unit and everything under it. Modules call this inside their unit of work, so the check and the change see the
/// same assignments. A system actor passes: it runs only on server-chosen paths and is audited as itself.
/// </summary>
public interface IAccessGuard
{
    /// <summary>Throws <see cref="AccessDeniedException"/> unless the actor holds the permission over the unit.</summary>
    Task DemandAsync(IUnitOfWork unit, ICommandContext context, string permission, Guid orgUnitId, CancellationToken cancellationToken);

    /// <summary>Throws unless the actor holds the permission over the whole company (the head office).</summary>
    Task DemandCompanyAsync(IUnitOfWork unit, ICommandContext context, string permission, CancellationToken cancellationToken);

    /// <summary>Whether the actor holds the permission over at least one unit (the endpoint's first, coarse gate).</summary>
    Task<bool> HoldsAnywhereAsync(ICommandContext context, string permission, CancellationToken cancellationToken);
}

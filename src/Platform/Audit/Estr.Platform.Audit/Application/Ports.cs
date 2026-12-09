using Estr.Contracts.Abstractions;

namespace Estr.Platform.Audit.Application;

/// <summary>One stored line as people read it (no hashes: those are for the checker).</summary>
public sealed record StoredLine(long Seq, DateTime At, string Actor, string? OnBehalfOf, string Action, string Entity, string EntityId, string Data, Guid? SessionId);

/// <summary>What narrows a search of the log. Every field is optional; lines come newest first, before <see cref="BeforeSeq"/>.</summary>
public sealed record LineFilter(string? Entity, string? EntityId, string? Actor, string? ActionPrefix, DateTimeOffset? From, DateTimeOffset? To, long? BeforeSeq, int Limit);

/// <summary>A sign-in as its own audit line recorded it: which kind of client, from which address, with which browser or program.</summary>
public sealed record SessionOrigin(Guid SessionId, DateTime SignedInAt, string? Kind, string? Ip, string? Agent);

public sealed record ActivityCounts(int SignIns, int FailedSignIns, int Lockouts, int Changes);

public sealed record IntegrityRun(
    Guid Id, DateTime RanAt, string RanBy, bool Ok, long LinesChecked, long HeadSeq, bool Anchoring, int AnchorsChecked, long? AnchoredSeq, string Findings);

/// <summary>Audit tables of the current tenant, inside the caller's unit of work.</summary>
public interface IAuditStore
{
    Task<IReadOnlyList<StoredLine>> LinesAsync(IUnitOfWork unit, LineFilter filter, CancellationToken cancellationToken);

    /// <summary>Lines done by the user, on their behalf, or naming their sign-in name (failed sign-ins), since <paramref name="since"/>.</summary>
    Task<IReadOnlyList<StoredLine>> AboutUserAsync(IUnitOfWork unit, string actor, string usernameKey, DateTime since, int limit, CancellationToken cancellationToken);

    /// <summary>Where each session came from, read from its sign-in line.</summary>
    Task<IReadOnlyList<SessionOrigin>> SessionOriginsAsync(IUnitOfWork unit, IReadOnlyCollection<Guid> sessions, CancellationToken cancellationToken);

    Task InsertRunAsync(IUnitOfWork unit, IntegrityRun run, CancellationToken cancellationToken);

    /// <summary>Every line an earlier run says it anchored, and when.</summary>
    Task<IReadOnlyList<(long Seq, DateTime RanAt)>> AnchoredSeqsAsync(IUnitOfWork unit, CancellationToken cancellationToken);

    /// <summary>Counts over the whole period, so a flood of lines cannot hide a sign-in from the view (finding 7).</summary>
    Task<ActivityCounts> ActivityCountsAsync(IUnitOfWork unit, string actor, string usernameKey, DateTime since, CancellationToken cancellationToken);

    /// <summary>The user's own successful sign-ins in the period, newest first, always listed apart from the other lines.</summary>
    Task<IReadOnlyList<StoredLine>> SignInsAsync(IUnitOfWork unit, string actor, DateTime since, int limit, CancellationToken cancellationToken);

    Task<IReadOnlyList<IntegrityRun>> RunsAsync(IUnitOfWork unit, int limit, CancellationToken cancellationToken);
}

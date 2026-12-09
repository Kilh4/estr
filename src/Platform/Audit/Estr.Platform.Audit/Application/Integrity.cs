using Estr.Kernel;

namespace Estr.Platform.Audit.Application;

public sealed record FindingView(string Area, string Subject, string Problem);

public sealed record IntegrityReport(
    Guid RunId, DateTime RanAt, bool Ok, long LinesChecked, long HeadSeq, bool Anchoring, int AnchorsChecked, long? LastAnchoredSeq, long? AnchoredSeq,
    IReadOnlyList<FindingView> Findings);

/// <summary>
/// What a person may ask of the audit integrity check (the endpoints use this; Infrastructure.AuditIntegrity implements it and also runs the
/// daily anchoring for the worker). Keeps Api off Infrastructure (FF-23).
/// </summary>
public interface IAuditIntegrityChecks
{
    /// <summary>A person's check: needs «audit.integrity.verify» over the company. Never writes an anchor.</summary>
    Task<IntegrityReport> CheckAsync(ICommandContext context, CancellationToken cancellationToken);

    /// <summary>The recorded runs, newest first, at most <paramref name="limit"/> (1..100).</summary>
    Task<IReadOnlyList<IntegrityRun>> RunsAsync(ICommandContext context, int limit, CancellationToken cancellationToken);
}

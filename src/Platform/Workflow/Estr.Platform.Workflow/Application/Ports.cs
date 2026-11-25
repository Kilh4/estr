using Estr.Contracts.Abstractions;
using Estr.Kernel;
using Estr.Platform.Access.Contracts;
using Estr.Platform.Workflow.Domain;

namespace Estr.Platform.Workflow.Application;

public sealed record RouteRow(Guid Id, string DocumentType, Guid ScopeUnitId, string Name, DateTimeOffset CreatedAt, string CreatedBy, Guid? OwnerUserId, string ScopeUnitName = "");

/// <summary>An item of the exceptions list (constitution 17): work that cannot finish on its own, with an owner and a due time.</summary>
public sealed record ExceptionRow(
    Guid Id, string Kind, string SubjectType, Guid SubjectId, int? StepNo, string Title, string Detail, Guid? OwnerUserId, DateTimeOffset DueAt,
    string Status, DateTimeOffset RaisedAt, DateTimeOffset? ResolvedAt, string? ResolvedBy, string? Resolution);

public sealed record RouteVersionRow(Guid RouteId, int Version, DateTimeOffset EffectiveFrom, string Note, DateTimeOffset CreatedAt, string CreatedBy, IReadOnlyList<RouteStep> Steps);

/// <summary>The route and version that apply to a request: the nearest route up the tree, its latest version in force.</summary>
public sealed record AppliedRoute(Guid RouteId, string Name, int Version, IReadOnlyList<RouteStep> Steps, Guid? OwnerUserId);

public sealed record RequestRow(
    Guid Id, string DocumentType, Guid DocumentId, string DocumentRef, Guid UnitId, Money Amount, Guid RequestedBy,
    DateTimeOffset RequestedAt, Guid RouteId, int RouteVersion, string Status, DateTimeOffset? DecidedAt, Money? ApprovedAmount)
{
    // No optional Money parameter (ESTR0001): a request that is not decided yet has no approved amount.
    public RequestRow(Guid id, string documentType, Guid documentId, string documentRef, Guid unitId, Money amount, Guid requestedBy,
        DateTimeOffset requestedAt, Guid routeId, int routeVersion, string status, DateTimeOffset? decidedAt)
        : this(id, documentType, documentId, documentRef, unitId, amount, requestedBy, requestedAt, routeId, routeVersion, status, decidedAt, null)
    {
    }
}

/// <summary>A return or a response in a request's conversation.</summary>
public sealed record NoteRow(int Seq, int StepNo, string Kind, Guid Actor, DateTimeOffset At, string Text);

public sealed record GeneralRequestRow(Guid Id, Guid UnitId, string Subject, string Details, Money Amount, Guid CreatedBy, DateTimeOffset CreatedAt);

public interface IWorkflowStore
{
    Task<string?> DocumentTypeNameAsync(IUnitOfWork unit, string code, CancellationToken cancellationToken);

    Task<IReadOnlyList<(string Code, string Name)>> DocumentTypesAsync(IUnitOfWork unit, CancellationToken cancellationToken);

    /// <summary>Serialises changes to one document type's routes ("lock|tenant|workflow.routes|type").</summary>
    Task LockRoutesAsync(IUnitOfWork unit, string documentType, CancellationToken cancellationToken);

    Task<RouteRow?> RouteAsync(IUnitOfWork unit, Guid routeId, CancellationToken cancellationToken);

    Task<RouteRow?> RouteAtAsync(IUnitOfWork unit, string documentType, Guid scopeUnitId, CancellationToken cancellationToken);

    Task<IReadOnlyList<RouteRow>> RoutesAsync(IUnitOfWork unit, CancellationToken cancellationToken);

    /// <summary>Every version of the route, oldest first, with its steps.</summary>
    Task<IReadOnlyList<RouteVersionRow>> VersionsAsync(IUnitOfWork unit, Guid routeId, CancellationToken cancellationToken);

    Task InsertRouteAsync(IUnitOfWork unit, RouteRow route, CancellationToken cancellationToken);

    Task InsertVersionAsync(IUnitOfWork unit, RouteVersionRow version, CancellationToken cancellationToken);

    Task<AppliedRoute?> ApplicableRouteAsync(IUnitOfWork unit, string documentType, Guid unitId, DateTimeOffset now, CancellationToken cancellationToken);

    Task<bool> HasOpenRequestAsync(IUnitOfWork unit, string documentType, Guid documentId, CancellationToken cancellationToken);

    Task InsertRequestAsync(IUnitOfWork unit, RequestRow request, IReadOnlyList<PlannedStep> plan, CancellationToken cancellationToken);

    /// <summary>The request locked for a decision (FOR UPDATE), or null when the caller cannot see it.</summary>
    Task<RequestRow?> RequestForUpdateAsync(IUnitOfWork unit, Guid requestId, CancellationToken cancellationToken);

    Task<RequestRow?> RequestAsync(IUnitOfWork unit, Guid requestId, CancellationToken cancellationToken);

    Task<IReadOnlyList<PlannedStep>> PlanAsync(IUnitOfWork unit, Guid requestId, CancellationToken cancellationToken);

    Task UpdateStepAsync(IUnitOfWork unit, Guid requestId, int stepNo, StepStatus status, Guid? actedBy, DateTimeOffset? actedAt, string comment, Money? approvedAmount, CancellationToken cancellationToken);

    Task UpdateStepAsync(IUnitOfWork unit, Guid requestId, int stepNo, StepStatus status, Guid? actedBy, DateTimeOffset? actedAt, string comment, CancellationToken cancellationToken) =>
        UpdateStepAsync(unit, requestId, stepNo, status, actedBy, actedAt, comment, null, cancellationToken);

    Task CloseRequestAsync(IUnitOfWork unit, Guid requestId, string status, DateTimeOffset decidedAt, Money? approvedAmount, CancellationToken cancellationToken);

    Task CloseRequestAsync(IUnitOfWork unit, Guid requestId, string status, DateTimeOffset decidedAt, CancellationToken cancellationToken) =>
        CloseRequestAsync(unit, requestId, status, decidedAt, null, cancellationToken);

    /// <summary>Moves an open request between pending and returned.</summary>
    Task SetOpenStatusAsync(IUnitOfWork unit, Guid requestId, string status, CancellationToken cancellationToken);

    Task AddNoteAsync(IUnitOfWork unit, Guid requestId, int stepNo, string kind, Guid actor, DateTimeOffset at, string text, CancellationToken cancellationToken);

    Task<IReadOnlyList<NoteRow>> NotesAsync(IUnitOfWork unit, Guid requestId, CancellationToken cancellationToken);

    /// <summary>
    /// Open requests the caller can see (RLS) and may decide now, with their pending step, oldest first. The role and place test is in
    /// the query: the pending step's role must be one of <paramref name="grants"/>, held at the request's unit or above it.
    /// </summary>
    Task<IReadOnlyList<(RequestRow Request, PlannedStep Pending)>> OpenRequestsAsync(IUnitOfWork unit, Guid actor, IReadOnlyList<RoleGrant> grants, RequestRow? after, int limit, CancellationToken cancellationToken);

    Task<IReadOnlyList<RequestRow>> RequestsByAsync(IUnitOfWork unit, Guid requestedBy, int limit, CancellationToken cancellationToken);

    Task InsertGeneralRequestAsync(IUnitOfWork unit, GeneralRequestRow request, CancellationToken cancellationToken);

    Task<GeneralRequestRow?> GeneralRequestAsync(IUnitOfWork unit, Guid id, CancellationToken cancellationToken);

    /// <summary>The open request of a document, locked, or null.</summary>
    Task<RequestRow?> OpenRequestForUpdateAsync(IUnitOfWork unit, string documentType, Guid documentId, CancellationToken cancellationToken);

    /// <summary>The latest request of a document, whatever its status.</summary>
    Task<RequestRow?> LatestRequestAsync(IUnitOfWork unit, string documentType, Guid documentId, CancellationToken cancellationToken);

    Task<bool> HasOpenExceptionAsync(IUnitOfWork unit, string kind, Guid subjectId, int? stepNo, CancellationToken cancellationToken);

    Task InsertExceptionAsync(IUnitOfWork unit, ExceptionRow item, CancellationToken cancellationToken);

    /// <summary>Open items, oldest due first; of one owner when given.</summary>
    Task<IReadOnlyList<ExceptionRow>> OpenExceptionsAsync(IUnitOfWork unit, Guid? owner, CancellationToken cancellationToken);

    Task<IReadOnlyList<ExceptionRow>> OpenExceptionsForAsync(IUnitOfWork unit, Guid subjectId, CancellationToken cancellationToken);

    Task<ExceptionRow?> ExceptionAsync(IUnitOfWork unit, Guid id, CancellationToken cancellationToken);

    Task ResolveExceptionAsync(IUnitOfWork unit, Guid id, DateTimeOffset at, string by, string resolution, CancellationToken cancellationToken);

    /// <summary>Whether the unit exists and is open (Organization's published read model, TD-036).</summary>
    Task<bool> ActiveUnitAsync(IUnitOfWork unit, Guid unitId, CancellationToken cancellationToken);
}

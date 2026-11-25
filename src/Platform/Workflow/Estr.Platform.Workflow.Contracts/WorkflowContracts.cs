using Estr.Contracts.Abstractions;
using Estr.Kernel;

namespace Estr.Platform.Workflow.Contracts;

/// <summary>Workflow's permission codes (catalog rows seeded by migration 0008).</summary>
public static class WorkflowPermissions
{
    /// <summary>Define routes and their versions, over the company.</summary>
    public const string RoutesManage = "workflow.routes.manage";

    /// <summary>Send a general approval request in a unit.</summary>
    public const string RequestsCreate = "workflow.requests.create";

    /// <summary>See the approval requests of a unit.</summary>
    public const string RequestsView = "workflow.requests.view";

    /// <summary>Decide a step in a unit. The step's role is required as well.</summary>
    public const string TasksDecide = "workflow.tasks.decide";
}

/// <summary>A document sent for approval. <c>Amount</c> is SAR text with at most two decimals ("1500.00").</summary>
public sealed record ApprovalSubmission(string DocumentType, Guid DocumentId, string DocumentRef, Guid UnitId, string Amount);

/// <summary>What sending started: the request, and the step now waiting, or none when the request is already decided.</summary>
public sealed record ApprovalStarted(Guid RequestId, string Status, int? PendingStep, string? PendingStepName);

/// <summary>
/// The engine every module sends its documents through (target-architecture §11.9: one process manager). The owning module
/// reacts to <see cref="ApprovalDecidedV2"/>; it never decides in its own code.
/// </summary>
public interface IApprovals
{
    /// <summary>
    /// Sends the document within the caller's unit of work. Throws a DomainException when no route applies, when no step of
    /// the route applies to the amount, or when the document already waits for approval. Nothing is ever approved silently.
    /// </summary>
    Task<ApprovalStarted> SubmitAsync(IUnitOfWork unit, ICommandContext context, ApprovalSubmission submission, CancellationToken cancellationToken);

    /// <summary>The requester answers a return of the document's open request (BR-WF15); it comes back to the same step.</summary>
    Task RespondAsync(IUnitOfWork unit, ICommandContext context, string documentType, Guid documentId, string? text, CancellationToken cancellationToken);
}

/// <summary>A document was sent for approval. Schema version 1.</summary>
public sealed record ApprovalRequestedV1(Guid RequestId, string DocumentType, Guid DocumentId, Guid UnitId, string Amount) : IIntegrationEvent
{
    public string EventType => "workflow.request.submitted";

    public int SchemaVersion => 1;
}

/// <summary>
/// A request reached its end: approved, partially_approved, rejected or cancelled. <c>ApprovedAmount</c> (SAR text) is set
/// for the first two; for a partial approval the owning module splits the document and reverses only the rejected part.
/// Schema version 2 (version 1 had no approved amount and no partial outcome).
/// </summary>
public sealed record ApprovalDecidedV2(Guid RequestId, string DocumentType, Guid DocumentId, string Outcome, string? ApprovedAmount) : IIntegrationEvent
{
    public string EventType => "workflow.request.decided";

    public int SchemaVersion => 2;
}

/// <summary>A decider returned a request to its requester with a reason. Schema version 1.</summary>
public sealed record ApprovalReturnedV1(Guid RequestId, int Step, Guid RequestedBy) : IIntegrationEvent
{
    public string EventType => "workflow.request.returned";

    public int SchemaVersion => 1;
}

/// <summary>The requester answered a return; the request waits at the same step again. Schema version 1.</summary>
public sealed record ApprovalRespondedV1(Guid RequestId, int Step) : IIntegrationEvent
{
    public string EventType => "workflow.request.responded";

    public int SchemaVersion => 1;
}

/// <summary>An item joined the exceptions list (constitution 17). Schema version 1.</summary>
public sealed record ExceptionRaisedV1(Guid ExceptionId, string Kind, Guid SubjectId, Guid? OwnerUserId, DateTimeOffset DueAt) : IIntegrationEvent
{
    public string EventType => "workflow.exception.raised";

    public int SchemaVersion => 1;
}

/// <summary>A step was decided ("approve" or "reject"). Schema version 1.</summary>
public sealed record ApprovalStepDecidedV1(Guid RequestId, int Step, string Decision) : IIntegrationEvent
{
    public string EventType => "workflow.step.decided";

    public int SchemaVersion => 1;
}

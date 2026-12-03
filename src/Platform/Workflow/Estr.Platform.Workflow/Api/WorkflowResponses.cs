using Estr.Platform.Workflow.Application;

namespace Estr.Platform.Workflow.Api;

public sealed record WorkflowRoutesResponse(IReadOnlyList<DocumentTypeView> DocumentTypes, IReadOnlyList<RouteSummaryView> Routes);

public sealed record WorkflowInboxResponse(IReadOnlyList<RequestSummaryView> Requests, string? NextCursor);

public sealed record WorkflowMyRequestsResponse(IReadOnlyList<RequestSummaryView> Requests);

public sealed record WorkflowExceptionsResponse(IReadOnlyList<ExceptionView> Exceptions);

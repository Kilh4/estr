using Estr.Platform.Workflow.Domain;

namespace Estr.Platform.Workflow.Application;

public sealed record RouteStepView(int No, string Name, string RoleCode, string RoleName, string MinAmount, string? MaxAmount, string Range);

public sealed record RouteVersionView(int Version, DateTime EffectiveFrom, string Note, string CreatedBy, DateTime CreatedAt, bool InForce, IReadOnlyList<RouteStepView> Steps, IReadOnlyList<string> Changes);

public sealed record RouteSummaryView(Guid Id, string DocumentType, string DocumentTypeName, Guid ScopeUnitId, string ScopeUnitName, string Name, int Versions, int? VersionInForce);

public sealed record RouteDetailView(RouteSummaryView Route, IReadOnlyList<RouteVersionView> Versions);

public sealed record RequestStepView(int No, string Name, string RoleCode, string RoleName, string Range, string Status, string StatusName, string? ActedBy, DateTime? ActedAt, string Comment);

public sealed record RequestSummaryView(
    Guid Id, string DocumentType, string DocumentTypeName, Guid DocumentId, string DocumentRef, Guid UnitId, string Amount, string Status,
    string StatusName, DateTime RequestedAt, int? PendingStep, string? PendingStepName);

/// <summary>A request with its frozen plan. <c>CanDecideNow</c>: who may decide the pending step (not the requester, not an earlier approver).</summary>
public sealed record RequestDetailView(RequestSummaryView Request, string RequestedBy, int RouteVersion, IReadOnlyList<RequestStepView> Steps, IReadOnlyList<string> CanDecideNow, bool YouCanDecide);

public sealed record GeneralRequestView(Guid Id, Guid UnitId, string Subject, string Details, string Amount, DateTime CreatedAt, RequestDetailView Approval);

public static class WorkflowNames
{
    public static string RequestStatus(string status) => status switch
    {
        "pending" => "بانتظار الاعتماد",
        "approved" => "معتمد",
        "rejected" => "مرفوض",
        "cancelled" => "مسحوب",
        _ => status,
    };

    public static string StepStatus(StepStatus status) => status switch
    {
        Domain.StepStatus.Skipped => "لا تنطبق على المبلغ",
        Domain.StepStatus.Waiting => "لم يحن دورها",
        Domain.StepStatus.Pending => "بانتظار القرار",
        Domain.StepStatus.Approved => "اعتُمدت",
        Domain.StepStatus.Rejected => "رُفضت",
        Domain.StepStatus.NotReached => "لم تُبلغ",
        _ => status.ToString(),
    };
}

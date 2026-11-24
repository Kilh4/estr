using Estr.Platform.Workflow.Domain;

namespace Estr.Platform.Workflow.Application;

public sealed record RouteStepView(int No, string Name, string RoleCode, string RoleName, string MinAmount, string? MaxAmount, string Range, string Currency, string CurrencyName);

public sealed record RouteVersionView(int Version, DateTimeOffset EffectiveFrom, string Note, string CreatedBy, DateTimeOffset CreatedAt, bool InForce, IReadOnlyList<RouteStepView> Steps, IReadOnlyList<string> Changes);

public sealed record RouteSummaryView(Guid Id, string DocumentType, string DocumentTypeName, Guid ScopeUnitId, string ScopeUnitName, string Name, int Versions, int? VersionInForce);

public sealed record RouteDetailView(RouteSummaryView Route, IReadOnlyList<RouteVersionView> Versions);

public sealed record RequestStepView(int No, string Name, string RoleCode, string RoleName, string Range, string Status, string StatusName, string? ActedBy, DateTimeOffset? ActedAt, string Comment, string? ApprovedAmount);

/// <summary>A return ("return") or an answer ("response") in the request's conversation.</summary>
public sealed record RequestNoteView(int Seq, int StepNo, string Kind, string KindName, string Actor, DateTimeOffset At, string Text);

/// <summary><c>Currency</c>: the ISO code of <c>Amount</c>; <c>CurrencyName</c>: how to show it in Arabic (one place, ApprovalRules.CurrencyName).</summary>
public sealed record RequestSummaryView(
    Guid Id, string DocumentType, string DocumentTypeName, Guid DocumentId, string DocumentRef, Guid UnitId, string Amount, string Status,
    string StatusName, DateTimeOffset RequestedAt, int? PendingStep, string? PendingStepName, string Currency, string CurrencyName);

/// <summary>A request with its frozen plan. <c>CanDecideNow</c>: who may decide the pending step (not the requester, not an earlier approver).</summary>
public sealed record RequestDetailView(
    RequestSummaryView Request, string RequestedBy, int RouteVersion, IReadOnlyList<RequestStepView> Steps, IReadOnlyList<string> CanDecideNow, bool YouCanDecide,
    string? ApprovedAmount, IReadOnlyList<RequestNoteView> Notes, bool YouMustRespond);

public sealed record GeneralRequestView(Guid Id, Guid UnitId, string Subject, string Details, string Amount, DateTimeOffset CreatedAt, RequestDetailView Approval, string Currency, string CurrencyName);

public sealed record ExceptionView(
    Guid Id, string Kind, string Title, string Detail, string? Owner, DateTimeOffset DueAt, bool Overdue, string Status, string SubjectType, Guid SubjectId,
    int? StepNo, DateTimeOffset RaisedAt, string? Resolution);

public sealed record PreviewStepView(int No, string Name, string RoleName, string Range, bool Applies, IReadOnlyList<string> Approvers);

public sealed record PreviewProblemView(string Code, string Message);

/// <summary>What sending would do, before sending (target-architecture §17.1.6: the checker shows the path and its names).</summary>
public sealed record PreviewView(bool CanSend, string? RouteName, int? Version, IReadOnlyList<PreviewStepView> Steps, IReadOnlyList<PreviewProblemView> Problems);

public static class WorkflowNames
{
    public static string RequestStatus(string status) => status switch
    {
        "pending" => "بانتظار الاعتماد",
        "returned" => "مُرجَع لصاحبه للرد",
        "partially_approved" => "معتمد جزئيًا",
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

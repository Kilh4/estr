using System.Net.Http.Json;
using System.Text.Json;

namespace Estr.ApiClient;

public sealed record PingResult(Guid Id, string Message, string CreatedBy, string CreatedAt, long AuditSeq, bool Replayed);

public sealed record SignedInUser(Guid Id, string Username, string DisplayName, Guid SessionId);

public sealed record OrgLegalEntityRef(Guid Id, string Code, string Name);

/// <summary>One unit of the company tree. <c>LegalEntityInherited</c>: the entity comes from an ancestor.</summary>
public sealed record OrgTreeNode(
    Guid Id, string Code, string Name, string Kind, string KindName, string Status, string? FunctionCode, string? FunctionName,
    OrgLegalEntityRef? LegalEntity, bool LegalEntityInherited, IReadOnlyList<OrgTreeNode> Children);

public sealed record OrgTree(OrgTreeNode Root, int Units, IReadOnlyList<string> Warnings);

/// <summary>One live role of the signed-in user, over a unit and everything under it.</summary>
public sealed record MyAssignment(string RoleCode, string RoleName, string UnitCode, string UnitName, DateTime? ValidTo);

public sealed record MyAccess(IReadOnlyList<MyAssignment> Assignments, IReadOnlyList<string> Permissions);

/// <summary>What was done in the signed-in user's name over the last days (counts only; the lines stay on the server).</summary>
public sealed record MyActivity(int Days, int SignIns, int FailedSignIns, int Lockouts, int Changes);

/// <summary>A choice list: system (the program acts on its items), extensible, or the tenant's own (slice 12).</summary>
public sealed record ChoiceListInfo(
    string Code, string Name, string Description, string Level, string LevelName, string Module, bool IsProduct,
    bool BehaviorRequired, int MaxItems, bool CanAddItems);

public sealed record ChoiceListSummary(ChoiceListInfo List, int Items, int InForce);

/// <summary>An item; <c>State</c> on the day asked is in_force, upcoming or ended.</summary>
public sealed record ChoiceItemInfo(
    string Code, string Name, string Description, int SortOrder, bool IsProduct, string? BehavesLike, string? Behavior,
    DateOnly ValidFrom, DateOnly? ValidTo, string State, bool Editable);

public sealed record ChoiceListDetail(ChoiceListInfo List, DateOnly Day, IReadOnlyList<ChoiceItemInfo> Items);

/// <summary>An approval request as lists show it (slice 13). Amount is text; <c>Currency</c> its ISO code, <c>CurrencyName</c> how to show it (the server names it once).</summary>
public sealed record ApprovalSummary(
    Guid Id, string DocumentType, string DocumentTypeName, Guid DocumentId, string DocumentRef, Guid UnitId, string Amount, string Status,
    string StatusName, DateTimeOffset RequestedAt, int? PendingStep, string? PendingStepName, string Currency, string CurrencyName);

public sealed record ApprovalStepInfo(int No, string Name, string RoleCode, string RoleName, string Range, string Status, string StatusName, string? ActedBy, DateTimeOffset? ActedAt, string Comment, string? ApprovedAmount = null);

public sealed record ApprovalNote(int Seq, int StepNo, string Kind, string KindName, string Actor, DateTimeOffset At, string Text);

/// <summary>A request with its frozen steps; <c>CanDecideNow</c> names who may decide the pending step.</summary>
public sealed record ApprovalDetail(ApprovalSummary Request, string RequestedBy, int RouteVersion, IReadOnlyList<ApprovalStepInfo> Steps, IReadOnlyList<string> CanDecideNow, bool YouCanDecide,
    string? ApprovedAmount = null, IReadOnlyList<ApprovalNote>? Notes = null, bool YouMustRespond = false);

public sealed record PreviewStepInfo(int No, string Name, string RoleName, string Range, bool Applies, IReadOnlyList<string> Approvers);

public sealed record PreviewProblemInfo(string Code, string Message);

/// <summary>What sending would do (slice 14): the route, the steps that apply with their approvers, and the problems.</summary>
public sealed record PreviewInfo(bool CanSend, string? RouteName, int? Version, IReadOnlyList<PreviewStepInfo> Steps, IReadOnlyList<PreviewProblemInfo> Problems);

public sealed record ExceptionInfo(Guid Id, string Kind, string Title, string Detail, string? Owner, DateTimeOffset DueAt, bool Overdue, string Status, string SubjectType, Guid SubjectId, int? StepNo, DateTimeOffset RaisedAt, string? Resolution);

public sealed record GeneralRequestInfo(Guid Id, Guid UnitId, string Subject, string Details, string Amount, DateTimeOffset CreatedAt, ApprovalDetail Approval, string Currency, string CurrencyName);

/// <summary>An error the server answered with: stable code and an Arabic message that says what to do.</summary>
public sealed class EstrApiException(int status, string code, string message) : Exception(message)
{
    public int Status { get; } = status;

    public string Code { get; } = code;
}

/// <summary>
/// Talks to Estr.Api. The tenant is chosen by host name (target-architecture §5); when the client reaches the server by
/// another address (desktop on the same machine), <paramref name="tenantHost"/> is sent as the Host header.
/// Desktop and tools sign in as a "device" and send the token as a bearer header (no cookie, no CSRF).
/// The token lives in memory only; keeping it in the Windows protected store is TD-020.
/// </summary>
public sealed class EstrApiClient(HttpClient http, string? tenantHost = null, string? deviceToken = null)
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    private string? token = deviceToken;

    public bool IsSignedIn => token is not null;

    public string? DeviceToken => token;

    public async Task<SignedInUser> SignInAsync(string username, string password, CancellationToken cancellationToken)
    {
        using var request = Request(HttpMethod.Post, "v1/identity/sessions");
        request.Content = JsonContent.Create(new { username, password, client = "device" }, options: Json);
        using var response = await http.SendAsync(request, cancellationToken).ConfigureAwait(false);
        if (!response.IsSuccessStatusCode)
        {
            throw await ErrorAsync(response, cancellationToken).ConfigureAwait(false);
        }

        var body = await response.Content.ReadFromJsonAsync<SignInBody>(Json, cancellationToken).ConfigureAwait(false)
            ?? throw new EstrApiException((int)response.StatusCode, "client.empty_response", "ردّ الخادم فارغ. أعد المحاولة.");
        token = body.DeviceToken ?? throw new EstrApiException((int)response.StatusCode, "client.no_token", "لم يُرسل الخادم رمز الجهاز.");
        return new SignedInUser(body.User.Id, body.User.Username, body.User.DisplayName, body.SessionId);
    }

    public async Task SignOutAsync(CancellationToken cancellationToken)
    {
        using var request = Request(HttpMethod.Delete, "v1/identity/sessions/current");
        using var response = await http.SendAsync(request, cancellationToken).ConfigureAwait(false);
        token = null;
        if (!response.IsSuccessStatusCode && (int)response.StatusCode != 401)
        {
            throw await ErrorAsync(response, cancellationToken).ConfigureAwait(false);
        }
    }

    private HttpRequestMessage Request(HttpMethod method, string path)
    {
        var request = new HttpRequestMessage(method, path);
        if (tenantHost is not null)
        {
            request.Headers.Host = tenantHost;
        }

        if (token is not null)
        {
            request.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", token);
        }

        return request;
    }

    public async Task<PingResult> CreatePingAsync(string message, string idempotencyKey, CancellationToken cancellationToken)
    {
        using var request = Request(HttpMethod.Post, "v1/diagnostics/pings");
        request.Content = JsonContent.Create(new { message }, options: Json);
        request.Headers.Add("Idempotency-Key", idempotencyKey);

        using var response = await http.SendAsync(request, cancellationToken).ConfigureAwait(false);
        if (!response.IsSuccessStatusCode)
        {
            throw await ErrorAsync(response, cancellationToken).ConfigureAwait(false);
        }

        var body = await response.Content.ReadFromJsonAsync<PingBody>(Json, cancellationToken).ConfigureAwait(false)
            ?? throw new EstrApiException((int)response.StatusCode, "client.empty_response", "ردّ الخادم فارغ. أعد المحاولة.");
        var replayed = response.Headers.TryGetValues("Idempotent-Replayed", out var v) && v.Contains("true", StringComparer.Ordinal);
        return new PingResult(body.Id, body.Message, body.CreatedBy, body.CreatedAt, body.AuditSeq, replayed);
    }

    public async Task<OrgTree> GetOrganizationTreeAsync(CancellationToken cancellationToken)
    {
        using var request = Request(HttpMethod.Get, "v1/organization/tree");
        using var response = await http.SendAsync(request, cancellationToken).ConfigureAwait(false);
        if (!response.IsSuccessStatusCode)
        {
            throw await ErrorAsync(response, cancellationToken).ConfigureAwait(false);
        }

        return await response.Content.ReadFromJsonAsync<OrgTree>(Json, cancellationToken).ConfigureAwait(false)
            ?? throw new EstrApiException((int)response.StatusCode, "client.empty_response", "ردّ الخادم فارغ. أعد المحاولة.");
    }

    public async Task<MyAccess> GetMyAccessAsync(CancellationToken cancellationToken)
    {
        using var request = Request(HttpMethod.Get, "v1/access/me");
        using var response = await http.SendAsync(request, cancellationToken).ConfigureAwait(false);
        if (!response.IsSuccessStatusCode)
        {
            throw await ErrorAsync(response, cancellationToken).ConfigureAwait(false);
        }

        return await response.Content.ReadFromJsonAsync<MyAccess>(Json, cancellationToken).ConfigureAwait(false)
            ?? throw new EstrApiException((int)response.StatusCode, "client.empty_response", "ردّ الخادم فارغ. أعد المحاولة.");
    }

    public async Task<MyActivity> GetMyActivityAsync(int days, CancellationToken cancellationToken)
    {
        using var request = Request(HttpMethod.Get, "v1/audit/mine?days=" + days.ToString(System.Globalization.CultureInfo.InvariantCulture));
        using var response = await http.SendAsync(request, cancellationToken).ConfigureAwait(false);
        if (!response.IsSuccessStatusCode)
        {
            throw await ErrorAsync(response, cancellationToken).ConfigureAwait(false);
        }

        return await response.Content.ReadFromJsonAsync<MyActivity>(Json, cancellationToken).ConfigureAwait(false)
            ?? throw new EstrApiException((int)response.StatusCode, "client.empty_response", "ردّ الخادم فارغ. أعد المحاولة.");
    }

    public async Task<IReadOnlyList<ChoiceListSummary>> GetListsAsync(CancellationToken cancellationToken) =>
        (await GetAsync<ListsBody>("v1/lists", cancellationToken).ConfigureAwait(false)).Lists;

    /// <summary>The list's items in force today, or every item (ended and upcoming too) when <paramref name="all"/>.</summary>
    public Task<ChoiceListDetail> GetListAsync(string code, bool all, CancellationToken cancellationToken) =>
        GetAsync<ChoiceListDetail>("v1/lists/" + Uri.EscapeDataString(code) + (all ? "?all=true" : string.Empty), cancellationToken);

    /// <summary>The whole inbox: every keyset page the server returns, followed through <c>nextCursor</c> until the last one.</summary>
    public async Task<IReadOnlyList<ApprovalSummary>> GetInboxAsync(CancellationToken cancellationToken)
    {
        var all = new List<ApprovalSummary>();
        string? cursor = null;
        do
        {
            var path = "v1/workflow/inbox" + (cursor is null ? string.Empty : "?cursor=" + Uri.EscapeDataString(cursor));
            var page = await GetAsync<InboxBody>(path, cancellationToken).ConfigureAwait(false);
            all.AddRange(page.Requests);
            cursor = page.NextCursor;
        }
        while (cursor is not null);

        return all;
    }

    public async Task<IReadOnlyList<ApprovalSummary>> GetMyRequestsAsync(CancellationToken cancellationToken) =>
        (await GetAsync<ApprovalsBody>("v1/workflow/requests/mine", cancellationToken).ConfigureAwait(false)).Requests;

    public Task<ApprovalDetail> GetApprovalAsync(Guid id, CancellationToken cancellationToken) =>
        GetAsync<ApprovalDetail>("v1/workflow/requests/" + id, cancellationToken);

    public Task<ScreenDefinition> GetScreenAsync(string id, CancellationToken cancellationToken) =>
        GetAsync<ScreenDefinition>("v1/screens/" + Uri.EscapeDataString(id), cancellationToken);

    /// <summary>Only editable fields from the visible form reach the command. The step is the one the user saw.</summary>
    public Task<ApprovalDetail> SubmitDecisionAsync(Guid id, IReadOnlyDictionary<string, string> fields, int step, string idempotencyKey, CancellationToken cancellationToken)
    {
        var body = fields.ToDictionary(pair => pair.Key, pair => (object)pair.Value, StringComparer.Ordinal);
        body.Add("step", step);
        return PostAsync<ApprovalDetail>("v1/workflow/requests/" + id + "/decisions", body, idempotencyKey, cancellationToken);
    }

    /// <summary>"approve" or "reject"; <paramref name="step"/> is the step the user saw, so a request that moved is not decided blind.</summary>
    public Task<ApprovalDetail> DecideAsync(Guid id, string decision, string comment, int step, string idempotencyKey, CancellationToken cancellationToken, string? approvedAmount = null) =>
        PostAsync<ApprovalDetail>("v1/workflow/requests/" + id + "/decisions", new { decision, comment, step, approvedAmount }, idempotencyKey, cancellationToken);

    /// <summary>The requester's answer to a return of a general request.</summary>
    public Task<GeneralRequestInfo> RespondToGeneralRequestAsync(Guid generalRequestId, string text, string idempotencyKey, CancellationToken cancellationToken) =>
        PostAsync<GeneralRequestInfo>("v1/workflow/general-requests/" + generalRequestId + "/responses", new { text }, idempotencyKey, cancellationToken);

    public Task<GeneralRequestInfo> CreateGeneralRequestAsync(Guid unitId, string subject, string details, string amount, string idempotencyKey, CancellationToken cancellationToken) =>
        PostAsync<GeneralRequestInfo>("v1/workflow/general-requests", new { unitId, subject, details, amount }, idempotencyKey, cancellationToken);

    public Task<PreviewInfo> PreviewAsync(string documentType, Guid unitId, string amount, CancellationToken cancellationToken) =>
        GetAsync<PreviewInfo>($"v1/workflow/preview?documentType={Uri.EscapeDataString(documentType)}&unitId={unitId}&amount={Uri.EscapeDataString(amount)}", cancellationToken);

    public async Task<IReadOnlyList<ExceptionInfo>> GetMyExceptionsAsync(CancellationToken cancellationToken) =>
        (await GetAsync<ExceptionsBody>("v1/workflow/exceptions", cancellationToken).ConfigureAwait(false)).Exceptions;

    private async Task<T> PostAsync<T>(string path, object body, string idempotencyKey, CancellationToken cancellationToken)
    {
        using var request = Request(HttpMethod.Post, path);
        request.Content = JsonContent.Create(body, options: Json);
        request.Headers.Add("Idempotency-Key", idempotencyKey);
        using var response = await http.SendAsync(request, cancellationToken).ConfigureAwait(false);
        if (!response.IsSuccessStatusCode)
        {
            throw await ErrorAsync(response, cancellationToken).ConfigureAwait(false);
        }

        return await response.Content.ReadFromJsonAsync<T>(Json, cancellationToken).ConfigureAwait(false)
            ?? throw new EstrApiException((int)response.StatusCode, "client.empty_response", "ردّ الخادم فارغ. أعد المحاولة.");
    }

    private async Task<T> GetAsync<T>(string path, CancellationToken cancellationToken)
    {
        using var request = Request(HttpMethod.Get, path);
        using var response = await http.SendAsync(request, cancellationToken).ConfigureAwait(false);
        if (!response.IsSuccessStatusCode)
        {
            throw await ErrorAsync(response, cancellationToken).ConfigureAwait(false);
        }

        return await response.Content.ReadFromJsonAsync<T>(Json, cancellationToken).ConfigureAwait(false)
            ?? throw new EstrApiException((int)response.StatusCode, "client.empty_response", "ردّ الخادم فارغ. أعد المحاولة.");
    }

    private static async Task<EstrApiException> ErrorAsync(HttpResponseMessage response, CancellationToken cancellationToken)
    {
        try
        {
            var problem = await response.Content.ReadFromJsonAsync<Problem>(Json, cancellationToken).ConfigureAwait(false);
            return new EstrApiException((int)response.StatusCode, problem?.Code ?? "http." + (int)response.StatusCode, problem?.Detail ?? problem?.Title ?? "تعذّر تنفيذ الطلب.");
        }
        catch (JsonException)
        {
            return new EstrApiException((int)response.StatusCode, "http." + (int)response.StatusCode, "تعذّر تنفيذ الطلب. أعد المحاولة أو تواصل مع مسؤول النظام.");
        }
    }

    private sealed record SignInUserBody(Guid Id, string Username, string DisplayName);

    private sealed record SignInBody(SignInUserBody User, Guid SessionId, string? DeviceToken);

    private sealed record PingBody(Guid Id, string Message, string CreatedBy, string CreatedAt, long AuditSeq);

    private sealed record ExceptionsBody(IReadOnlyList<ExceptionInfo> Exceptions);

    private sealed record ApprovalsBody(IReadOnlyList<ApprovalSummary> Requests);

    private sealed record InboxBody(IReadOnlyList<ApprovalSummary> Requests, string? NextCursor);

    private sealed record ListsBody(IReadOnlyList<ChoiceListSummary> Lists);

    private sealed record Problem(string? Title, string? Detail, string? Code);
}

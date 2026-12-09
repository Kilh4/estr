using Estr.Contracts.Abstractions;
using Estr.Application;
using Estr.Kernel;
using Estr.Platform.Access.Contracts;
using Estr.Platform.Identity.Contracts;
using Estr.Platform.Workflow.Domain;

namespace Estr.Platform.Workflow.Application;

/// <summary>Builds the views of routes and requests inside a unit of work; shared by commands (their answers) and queries.</summary>
public sealed class WorkflowViews(IWorkflowStore store, IRoleDirectory roles, IUserDirectory users, TimeProvider clock)
{
    public async Task<RouteDetailView> RouteAsync(IUnitOfWork unit, Guid routeId, CancellationToken cancellationToken)
    {
        var route = await store.RouteAsync(unit, routeId, cancellationToken)
            ?? throw new NotFoundException("workflow.route_unknown", "المسار غير موجود.");
        var versions = await store.VersionsAsync(unit, route.Id, cancellationToken);
        var now = clock.GetUtcNow();
        var inForce = versions.LastOrDefault(v => v.EffectiveFrom <= now)?.Version;
        var roleNames = new Dictionary<string, string>(StringComparer.Ordinal);
        var list = new List<RouteVersionView>();
        IReadOnlyList<RouteStep> before = [];
        foreach (var v in versions)
        {
            var steps = new List<RouteStepView>();
            foreach (var s in v.Steps)
            {
                steps.Add(new RouteStepView(s.No, s.Name, s.RoleCode, await RoleNameAsync(unit, s.RoleCode, roleNames, cancellationToken),
                    ApprovalRules.AmountText(s.MinAmount), s.MaxAmount is { } m ? ApprovalRules.AmountText(m) : null, ApprovalRules.Range(s),
                    s.MinAmount.Currency.Code, ApprovalRules.CurrencyName(s.MinAmount.Currency)));
            }

            list.Add(new RouteVersionView(v.Version, v.EffectiveFrom, v.Note, v.CreatedBy, v.CreatedAt, v.Version == inForce, steps,
                v.Version == 1 ? ["النسخة الأولى."] : ApprovalRules.Diff(before, v.Steps)));
            before = v.Steps;
        }

        return new RouteDetailView(await SummaryAsync(unit, route, versions.Count, inForce, cancellationToken), list);
    }

    public async Task<RouteSummaryView> SummaryAsync(IUnitOfWork unit, RouteRow route, int versions, int? inForce, CancellationToken cancellationToken) =>
        new(route.Id, route.DocumentType, await store.DocumentTypeNameAsync(unit, route.DocumentType, cancellationToken) ?? route.DocumentType,
            route.ScopeUnitId, route.ScopeUnitName, route.Name, versions, inForce);

    public async Task<RequestSummaryView> RequestSummaryAsync(IUnitOfWork unit, RequestRow r, PlannedStep? pending, CancellationToken cancellationToken) =>
        new(r.Id, r.DocumentType, await store.DocumentTypeNameAsync(unit, r.DocumentType, cancellationToken) ?? r.DocumentType, r.DocumentId, r.DocumentRef,
            r.UnitId, ApprovalRules.AmountText(r.Amount), r.Status, WorkflowNames.RequestStatus(r.Status), r.RequestedAt, pending?.Step.No, pending?.Step.Name,
            r.Amount.Currency.Code, ApprovalRules.CurrencyName(r.Amount.Currency));

    public async Task<RequestDetailView> RequestAsync(IUnitOfWork unit, ICommandContext context, Guid requestId, CancellationToken cancellationToken)
    {
        var request = await store.RequestAsync(unit, requestId, cancellationToken)
            ?? throw new NotFoundException("workflow.request_unknown", "الطلب غير موجود في وحداتك.");
        var plan = await store.PlanAsync(unit, request.Id, cancellationToken);
        var pending = plan.FirstOrDefault(p => p.Status == StepStatus.Pending);
        var roleNames = new Dictionary<string, string>(StringComparer.Ordinal);
        var steps = new List<RequestStepView>();
        foreach (var p in plan)
        {
            steps.Add(new RequestStepView(p.Step.No, p.Step.Name, p.Step.RoleCode, await RoleNameAsync(unit, p.Step.RoleCode, roleNames, cancellationToken),
                ApprovalRules.Range(p.Step), ApprovalRules.StatusCode(p.Status), WorkflowNames.StepStatus(p.Status),
                p.ActedBy is { } by ? await NameAsync(unit, by, cancellationToken) : null, p.ActedAt, p.Comment,
                p.ApprovedAmount is { } a ? ApprovalRules.AmountText(a) : null));
        }

        var eligible = pending is null || request.Status != "pending" ? [] : await EligibleAsync(unit, request, plan, pending, cancellationToken);
        var notes = new List<RequestNoteView>();
        foreach (var n in await store.NotesAsync(unit, request.Id, cancellationToken))
        {
            notes.Add(new RequestNoteView(n.Seq, n.StepNo, n.Kind, n.Kind == "return" ? "إرجاع للاستيضاح" : "رد صاحب الطلب", await NameAsync(unit, n.Actor, cancellationToken), n.At, n.Text));
        }

        var me = Actors.UserId(context.Actor);
        var names = new List<string>();
        foreach (var id in eligible)
        {
            names.Add(await NameAsync(unit, id, cancellationToken));
        }

        return new RequestDetailView(await RequestSummaryAsync(unit, request, pending, cancellationToken), await NameAsync(unit, request.RequestedBy, cancellationToken),
            request.RouteVersion, steps, names, me is { } m && eligible.Contains(m),
            request.ApprovedAmount is { } approved ? ApprovalRules.AmountText(approved) : null, notes,
            request.Status == "returned" && me == request.RequestedBy);
    }

    public async Task<GeneralRequestView> GeneralRequestAsync(IUnitOfWork unit, ICommandContext context, Guid id, CancellationToken cancellationToken)
    {
        var row = await store.GeneralRequestAsync(unit, id, cancellationToken)
            ?? throw new NotFoundException("workflow.request_unknown", "الطلب غير موجود في وحداتك.");
        var request = await store.LatestRequestAsync(unit, GeneralRequestCommands.DocumentType, id, cancellationToken)
            ?? throw new InvalidOperationException("A general request is always sent in the transaction that wrote it.");
        return new GeneralRequestView(row.Id, row.UnitId, row.Subject, row.Details, ApprovalRules.AmountText(row.Amount), row.CreatedAt,
            await RequestAsync(unit, context, request.Id, cancellationToken),
            row.Amount.Currency.Code, ApprovalRules.CurrencyName(row.Amount.Currency));
    }

    public async Task<ExceptionView> ExceptionAsync(IUnitOfWork unit, Guid id, CancellationToken cancellationToken)
    {
        var row = await store.ExceptionAsync(unit, id, cancellationToken)
            ?? throw new NotFoundException("workflow.exception_unknown", "البند غير موجود.");
        return await ExceptionViewAsync(unit, row, cancellationToken);
    }

    public async Task<ExceptionView> ExceptionViewAsync(IUnitOfWork unit, ExceptionRow e, CancellationToken cancellationToken) =>
        new(e.Id, e.Kind, e.Title, e.Detail, e.OwnerUserId is { } o ? await NameAsync(unit, o, cancellationToken) : null, e.DueAt,
            e.Status == "open" && e.DueAt < clock.GetUtcNow(), e.Status, e.SubjectType, e.SubjectId, e.StepNo, e.RaisedAt, e.Resolution);

    /// <summary>
    /// BR-WF13: what sending would do for this sender, document type, unit and amount, without writing anything: the route,
    /// the steps that apply, who may decide each (not the sender), and every problem that would block or stall it.
    /// </summary>
    public async Task<PreviewView> PreviewAsync(IUnitOfWork unit, Guid sender, string documentType, Guid unitId, string? amountText, CancellationToken cancellationToken)
    {
        var problems = new List<PreviewProblemView>();
        var typeName = await store.DocumentTypeNameAsync(unit, documentType, cancellationToken);
        if (typeName is null)
        {
            return new PreviewView(false, null, null, [], [new("workflow.document_type_unknown", $"«{documentType}» ليس من أنواع المستندات التي تُرسل للاعتماد.")]);
        }

        Estr.Kernel.Money amount;
        try
        {
            amount = ApprovalRules.Amount(string.IsNullOrWhiteSpace(amountText) ? "0" : amountText, "المبلغ");
        }
        catch (Estr.Kernel.DomainException e)
        {
            return new PreviewView(false, null, null, [], [new(e.Code, e.Message)]);
        }

        var route = await store.ApplicableRouteAsync(unit, documentType, unitId, clock.GetUtcNow(), cancellationToken);
        if (route is null)
        {
            return new PreviewView(false, null, null, [], [new("workflow.no_route", $"لا مسار اعتماد لـ«{typeName}» في هذه الوحدة ولا فيما فوقها.")]);
        }

        var roleNames = new Dictionary<string, string>(StringComparer.Ordinal);
        var steps = new List<PreviewStepView>();
        var soleApprovers = new HashSet<Guid>();
        foreach (var step in route.Steps)
        {
            var applies = ApprovalRules.StepApplies(step, amount);
            var approvers = new List<string>();
            if (applies)
            {
                var candidates = await ActiveHoldersAsync(unit, step.RoleCode, unitId, cancellationToken);
                var eligible = candidates.Where(h => h.Id != sender).ToList();
                foreach (var user in eligible)
                {
                    approvers.Add(user.DisplayName);
                }

                if (approvers.Count == 0)
                {
                    problems.Add(new("workflow.step_without_approver", $"لا أحد غيرك يحمل دور «{await RoleNameAsync(unit, step.RoleCode, roleNames, cancellationToken)}» لخطوة «{step.Name}»، فسيقف الطلب عندها ويذهب بندًا لمالك المسار."));
                }
                else if (eligible.Count == 1 && !soleApprovers.Add(eligible[0].Id))
                {
                    problems.Add(new("workflow.same_person_twice", $"«{approvers[0]}» وحده يحمل دور خطوتين، ولا يعتمد شخص خطوتين، فستقف الثانية."));
                }
            }

            steps.Add(new PreviewStepView(step.No, step.Name, await RoleNameAsync(unit, step.RoleCode, roleNames, cancellationToken), ApprovalRules.Range(step), applies, approvers));
        }

        if (!steps.Any(s => s.Applies))
        {
            problems.Add(new("workflow.no_applicable_step", $"لا خطوة في مسار «{route.Name}» تشمل مبلغ {ApprovalRules.AmountText(amount)} {ApprovalRules.CurrencyName(amount.Currency)}."));
        }

        var canSend = steps.Any(s => s.Applies);
        return new PreviewView(canSend, route.Name, route.Version, steps, problems);
    }

    /// <summary>
    /// BR-WF04, BR-WF05: who may decide the pending step: holders of its role over the request's unit, less the requester and
    /// whoever approved an earlier step.
    /// </summary>
    public async Task<IReadOnlyList<Guid>> EligibleAsync(IUnitOfWork unit, RequestRow request, IReadOnlyList<PlannedStep> plan, PlannedStep pending, CancellationToken cancellationToken)
    {
        var excluded = plan.Where(p => p.Status == StepStatus.Approved && p.ActedBy is not null).Select(p => p.ActedBy!.Value).Append(request.RequestedBy).ToHashSet();
        var holders = await ActiveHoldersAsync(unit, pending.Step.RoleCode, request.UnitId, cancellationToken);
        return holders.Where(h => !excluded.Contains(h.Id)).Select(h => h.Id).ToList();
    }

    private async Task<List<UserRef>> ActiveHoldersAsync(IUnitOfWork unit, string role, Guid place, CancellationToken cancellationToken)
    {
        var active = new List<UserRef>();
        foreach (var id in await roles.HoldersAsync(unit, role, place, cancellationToken))
        {
            if (await users.FindByIdAsync(unit, id, cancellationToken) is { IsActive: true } user)
            {
                active.Add(user);
            }
        }

        return active;
    }

    private async Task<string> NameAsync(IUnitOfWork unit, Guid userId, CancellationToken cancellationToken) =>
        await users.FindByIdAsync(unit, userId, cancellationToken) is { } u ? u.DisplayName : userId.ToString();

    private async Task<string> RoleNameAsync(IUnitOfWork unit, string code, Dictionary<string, string> cache, CancellationToken cancellationToken)
    {
        if (!cache.TryGetValue(code, out var name))
        {
            cache[code] = name = (await roles.RoleAsync(unit, code, cancellationToken))?.Name ?? code;
        }

        return name;
    }
}

public sealed record DocumentTypeView(string Code, string Name);

/// <summary>A page of the inbox and the token of the next one (null when this page ends the list).</summary>
public sealed record InboxPage(IReadOnlyList<RequestSummaryView> Requests, string? NextCursor);

/// <summary>Reads. Routes are configuration every signed-in user may read; requests follow RLS (requester, deciders, viewers).</summary>
public sealed class WorkflowQueries(IUnitOfWorkFactory units, IWorkflowStore store, WorkflowViews views, IAccessGuard access, IRoleDirectory roles)
{
    public async Task<(IReadOnlyList<DocumentTypeView> Types, IReadOnlyList<RouteSummaryView> Routes)> RoutesAsync(ICommandContext context, CancellationToken cancellationToken)
    {
        await using var unit = await units.BeginAsync(context, cancellationToken);
        var types = (await store.DocumentTypesAsync(unit, cancellationToken)).Select(t => new DocumentTypeView(t.Code, t.Name)).ToList();
        var routes = new List<RouteSummaryView>();
        foreach (var r in await store.RoutesAsync(unit, cancellationToken))
        {
            var detail = await views.RouteAsync(unit, r.Id, cancellationToken);
            routes.Add(detail.Route);
        }

        return (types, routes);
    }

    public async Task<RouteDetailView> RouteAsync(ICommandContext context, Guid routeId, CancellationToken cancellationToken)
    {
        await using var unit = await units.BeginAsync(context, cancellationToken);
        return await views.RouteAsync(unit, routeId, cancellationToken);
    }

    /// <summary>Requests in one inbox page; a page is never longer than this.</summary>
    public const int InboxPageSize = 200;

    /// <summary>
    /// The steps waiting for the caller: open requests they can see whose pending step they may decide, oldest first, one page
    /// at a time. <paramref name="cursor"/> is the <c>nextCursor</c> of the page before (null for the first); a page that ends
    /// the list has no <c>nextCursor</c>.
    /// </summary>
    public async Task<InboxPage> InboxAsync(ICommandContext context, string? cursor, CancellationToken cancellationToken)
    {
        var after = InboxCursor.Parse(cursor);
        var me = Actors.UserId(context.Actor);
        await using var unit = await units.BeginAsync(context, cancellationToken);
        if (me is not { } user)
        {
            return new InboxPage([], null);
        }

        // The role and place test runs in SQL (grants of the caller against each request's unit), so a user who holds the role on
        // none of N open requests reads none of them, and every row of a page is an answer: no C# filtering, no skipped page.
        var grants = await roles.HeldAsync(unit, user, cancellationToken);
        if (grants.Count == 0)
        {
            return new InboxPage([], null);
        }

        // One row more than a page tells whether another page exists, without a count.
        var rows = await store.OpenRequestsAsync(unit, user, grants, after, InboxPageSize + 1, cancellationToken);
        var list = new List<RequestSummaryView>();
        foreach (var (request, pending) in rows.Take(InboxPageSize))
        {
            list.Add(await views.RequestSummaryAsync(unit, request, pending, cancellationToken));
        }

        return new InboxPage(list, rows.Count > InboxPageSize ? InboxCursor.After(rows[InboxPageSize - 1].Request).ToToken() : null);
    }

    public async Task<IReadOnlyList<RequestSummaryView>> MineAsync(ICommandContext context, CancellationToken cancellationToken)
    {
        await using var unit = await units.BeginAsync(context, cancellationToken);
        var list = new List<RequestSummaryView>();
        if (Actors.UserId(context.Actor) is not { } me)
        {
            return list;
        }

        foreach (var r in await store.RequestsByAsync(unit, me, 100, cancellationToken))
        {
            var pending = r.Status is "pending" or "returned" ? (await store.PlanAsync(unit, r.Id, cancellationToken)).FirstOrDefault(p => p.Status == StepStatus.Pending) : null;
            list.Add(await views.RequestSummaryAsync(unit, r, pending, cancellationToken));
        }

        return list;
    }

    public async Task<RequestDetailView> RequestAsync(ICommandContext context, Guid requestId, CancellationToken cancellationToken)
    {
        await using var unit = await units.BeginAsync(context, cancellationToken);
        return await views.RequestAsync(unit, context, requestId, cancellationToken);
    }

    public async Task<GeneralRequestView> GeneralRequestAsync(ICommandContext context, Guid id, CancellationToken cancellationToken)
    {
        await using var unit = await units.BeginAsync(context, cancellationToken);
        return await views.GeneralRequestAsync(unit, context, id, cancellationToken);
    }

    /// <summary>Open items of the caller; with <c>all</c>, every open item, for whoever looks after routes.</summary>
    public async Task<IReadOnlyList<ExceptionView>> ExceptionsAsync(ICommandContext context, bool all, CancellationToken cancellationToken)
    {
        await using var unit = await units.BeginAsync(context, cancellationToken);
        if (all)
        {
            await access.DemandCompanyAsync(unit, context, Contracts.WorkflowPermissions.RoutesManage, cancellationToken);
        }

        var me = Actors.UserId(context.Actor);
        if (!all && me is null)
        {
            return [];
        }

        var list = new List<ExceptionView>();
        foreach (var e in await store.OpenExceptionsAsync(unit, all ? null : me, cancellationToken))
        {
            list.Add(await views.ExceptionViewAsync(unit, e, cancellationToken));
        }

        return list;
    }

    public async Task<PreviewView> PreviewAsync(ICommandContext context, string documentType, Guid unitId, string? amount, CancellationToken cancellationToken)
    {
        await using var unit = await units.BeginAsync(context, cancellationToken);
        var me = Actors.UserId(context.Actor) ?? Guid.Empty;
        try
        {
            await access.DemandAsync(unit, context, Contracts.WorkflowPermissions.RequestsCreate, unitId, cancellationToken);
        }
        catch (AccessDeniedException)
        {
            throw new NotFoundException("workflow.unit_unknown", "الوحدة غير موجودة في نطاق تقديم طلباتك.");
        }
        return await views.PreviewAsync(unit, me, documentType, unitId, amount, cancellationToken);
    }
}

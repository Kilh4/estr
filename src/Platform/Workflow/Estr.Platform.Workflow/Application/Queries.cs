using Estr.Application;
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
        var now = clock.GetUtcNow().UtcDateTime;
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
                    ApprovalRules.AmountText(s.MinAmount), s.MaxAmount is { } m ? ApprovalRules.AmountText(m) : null, ApprovalRules.Range(s)));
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
            r.UnitId, ApprovalRules.AmountText(r.Amount), r.Status, WorkflowNames.RequestStatus(r.Status), r.RequestedAt, pending?.Step.No, pending?.Step.Name);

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
                p.ActedBy is { } by ? await NameAsync(unit, by, cancellationToken) : null, p.ActedAt, p.Comment));
        }

        var eligible = pending is null ? [] : await EligibleAsync(unit, request, plan, pending, cancellationToken);
        var me = Actors.UserId(context.Actor);
        var names = new List<string>();
        foreach (var id in eligible)
        {
            names.Add(await NameAsync(unit, id, cancellationToken));
        }

        return new RequestDetailView(await RequestSummaryAsync(unit, request, pending, cancellationToken), await NameAsync(unit, request.RequestedBy, cancellationToken),
            request.RouteVersion, steps, names, me is { } m && eligible.Contains(m));
    }

    public async Task<GeneralRequestView> GeneralRequestAsync(IUnitOfWork unit, ICommandContext context, Guid id, CancellationToken cancellationToken)
    {
        var row = await store.GeneralRequestAsync(unit, id, cancellationToken)
            ?? throw new NotFoundException("workflow.request_unknown", "الطلب غير موجود في وحداتك.");
        var request = await store.LatestRequestAsync(unit, GeneralRequestCommands.DocumentType, id, cancellationToken)
            ?? throw new InvalidOperationException("A general request is always sent in the transaction that wrote it.");
        return new GeneralRequestView(row.Id, row.UnitId, row.Subject, row.Details, ApprovalRules.AmountText(row.Amount), row.CreatedAt,
            await RequestAsync(unit, context, request.Id, cancellationToken));
    }

    /// <summary>
    /// BR-WF04, BR-WF05: who may decide the pending step: holders of its role over the request's unit, less the requester and
    /// whoever approved an earlier step.
    /// </summary>
    public async Task<IReadOnlyList<Guid>> EligibleAsync(IUnitOfWork unit, RequestRow request, IReadOnlyList<PlannedStep> plan, PlannedStep pending, CancellationToken cancellationToken)
    {
        var excluded = plan.Where(p => p.Status == StepStatus.Approved && p.ActedBy is not null).Select(p => p.ActedBy!.Value).Append(request.RequestedBy).ToHashSet();
        var holders = await roles.HoldersAsync(unit, pending.Step.RoleCode, request.UnitId, cancellationToken);
        return holders.Where(h => !excluded.Contains(h)).ToList();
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

/// <summary>Reads. Routes are configuration every signed-in user may read; requests follow RLS (requester, deciders, viewers).</summary>
public sealed class WorkflowQueries(IUnitOfWorkFactory units, IWorkflowStore store, WorkflowViews views)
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

    /// <summary>The steps waiting for the caller: open requests they can see whose pending step they may decide.</summary>
    public async Task<IReadOnlyList<RequestSummaryView>> InboxAsync(ICommandContext context, CancellationToken cancellationToken)
    {
        var me = Actors.UserId(context.Actor);
        await using var unit = await units.BeginAsync(context, cancellationToken);
        var list = new List<RequestSummaryView>();
        if (me is not { } user)
        {
            return list;
        }

        foreach (var (request, pending) in await store.OpenRequestsAsync(unit, 200, cancellationToken))
        {
            var plan = await store.PlanAsync(unit, request.Id, cancellationToken);
            if ((await views.EligibleAsync(unit, request, plan, pending, cancellationToken)).Contains(user))
            {
                list.Add(await views.RequestSummaryAsync(unit, request, pending, cancellationToken));
            }
        }

        return list;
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
            var pending = r.Status == "pending" ? (await store.PlanAsync(unit, r.Id, cancellationToken)).FirstOrDefault(p => p.Status == StepStatus.Pending) : null;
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
}

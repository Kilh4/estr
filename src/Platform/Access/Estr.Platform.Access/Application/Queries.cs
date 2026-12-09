using Estr.Contracts.Abstractions;
using Estr.Application;
using Estr.Kernel;
using Estr.Platform.Access.Contracts;
using Estr.Platform.Access.Domain;

namespace Estr.Platform.Access.Application;

public sealed record PermissionView(string Code, string Module, string Name, string Scope);

public sealed record RoleView(string Code, string Name, string Description, bool IsSystem, IReadOnlyList<string> Permissions);

/// <summary>What the signed-in user holds: each live assignment and the permissions it brings.</summary>
public sealed record MyAccessView(IReadOnlyList<AssignmentView> Assignments, IReadOnlyList<string> Permissions);

public sealed class AccessQueries(IUnitOfWorkFactory units, IAccessStore store, IAccessGuard guard, Estr.Platform.Identity.Contracts.IUserDirectory users, TimeProvider clock)
{
    public async Task<IReadOnlyList<PermissionView>> PermissionsAsync(ICommandContext context, CancellationToken cancellationToken)
    {
        await using var unit = await units.BeginAsync(context, cancellationToken);
        return (await store.PermissionsAsync(unit, cancellationToken))
            .Select(p => new PermissionView(p.Code, p.Module, p.Name, p.Scope == PermissionScope.Company ? "company" : "unit")).ToList();
    }

    public async Task<IReadOnlyList<RoleView>> RolesAsync(ICommandContext context, CancellationToken cancellationToken)
    {
        await using var unit = await units.BeginAsync(context, cancellationToken);
        return (await store.RolesAsync(unit, cancellationToken)).Select(r => new RoleView(r.Code, r.Name, r.Description, r.IsSystem, r.Permissions)).ToList();
    }

    public async Task<MyAccessView> MineAsync(ICommandContext context, CancellationToken cancellationToken)
    {
        var userId = Actors.UserId(context.Actor) ?? throw new AccessDeniedException("access.denied", "سجّل الدخول لترى صلاحياتك.");
        await using var unit = await units.BeginAsync(context, cancellationToken);
        var now = clock.GetUtcNow().UtcDateTime;
        var rows = await NamedAsync(unit, await store.AssignmentsOfAsync(unit, userId, now, cancellationToken), cancellationToken);
        var roles = (await store.RolesAsync(unit, cancellationToken)).ToDictionary(r => r.Code, StringComparer.Ordinal);
        var live = rows.Where(r => r.Assignment.IsLive(now)).ToList();
        var permissions = live.SelectMany(r => roles[r.Assignment.RoleCode].Permissions).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToList();
        return new MyAccessView(live.Select(r => AssignmentView.From(r, now)).ToList(), permissions);
    }

    /// <summary>Who holds what at the unit and below. Needs «access.grants.view» over the unit.</summary>
    public async Task<IReadOnlyList<AssignmentView>> AssignmentsUnderAsync(ICommandContext context, Guid orgUnitId, bool history, CancellationToken cancellationToken)
    {
        await using var unit = await units.BeginAsync(context, cancellationToken);
        if (await store.UnitAsync(unit, orgUnitId, cancellationToken) is null)
        {
            throw new NotFoundException("access.unit_not_found", "الوحدة غير موجودة في منشأتك.");
        }

        await guard.DemandAsync(unit, context, Permissions.GrantsView, orgUnitId, cancellationToken);
        var now = clock.GetUtcNow().UtcDateTime;
        var rows = await NamedAsync(unit, await store.AssignmentsUnderAsync(unit, orgUnitId, history, now, cancellationToken), cancellationToken);
        return rows.Select(r => AssignmentView.From(r, now)).ToList();
    }

    private async Task<IReadOnlyList<AssignmentRow>> NamedAsync(IUnitOfWork unit, IReadOnlyList<AssignmentRow> rows, CancellationToken cancellationToken)
    {
        var names = new Dictionary<Guid, (string Username, string DisplayName)>();
        foreach (var id in rows.Select(r => r.Assignment.UserId).Distinct())
        {
            var user = await users.FindByIdAsync(unit, id, cancellationToken);
            names[id] = user is null ? (string.Empty, string.Empty) : (user.Username, user.DisplayName);
        }

        return rows.Select(r => r with { Username = names[r.Assignment.UserId].Username, DisplayName = names[r.Assignment.UserId].DisplayName }).ToList();
    }
}

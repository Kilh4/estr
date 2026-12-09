using Estr.Contracts.Abstractions;
using Estr.Application;
using Estr.Kernel;
using Estr.Platform.Access.Application;

namespace Estr.Platform.Access.Infrastructure;

/// <summary>
/// The one implementation of <see cref="IAccessGuard"/>. A permission held over a unit covers the unit and everything under
/// it, through Organization's closure table, so moving a project under a directorate brings it into the directorate's reach.
/// </summary>
public sealed class AccessGuard(IUnitOfWorkFactory units, IAccessStore store, TimeProvider clock) : IAccessGuard
{
    public async Task DemandAsync(IUnitOfWork unit, ICommandContext context, string permission, Guid orgUnitId, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(context);
        if (Actors.IsSystem(context.Actor))
        {
            return;
        }

        var userId = Actors.UserId(context.Actor) ?? throw new AccessDeniedException("access.denied", "لا يُعرف من يطلب هذا. سجّل الدخول.");
        if (await store.HoldsOverUnitAsync(unit, userId, permission, orgUnitId, clock.GetUtcNow().UtcDateTime, cancellationToken))
        {
            return;
        }

        var place = await store.UnitAsync(unit, orgUnitId, cancellationToken);
        var name = (await store.PermissionsAsync(unit, cancellationToken)).FirstOrDefault(p => p.Code == permission)?.Name ?? permission;
        var where = place is null ? "هذه الوحدة" : $"{place.Code} — {place.Name}";
        throw new AccessDeniedException("access.denied", $"ليست لديك صلاحية «{name}» في {where}. اطلبها ممن يدير الصلاحيات فيها.");
    }

    public async Task DemandCompanyAsync(IUnitOfWork unit, ICommandContext context, string permission, CancellationToken cancellationToken)
    {
        var head = await store.HeadOfficeAsync(unit, cancellationToken);
        await DemandAsync(unit, context, permission, head.Id, cancellationToken);
    }

    public async Task<bool> HoldsAnywhereAsync(ICommandContext context, string permission, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(context);
        if (Actors.IsSystem(context.Actor))
        {
            return true;
        }

        if (Actors.UserId(context.Actor) is not { } userId)
        {
            return false;
        }

        await using var unit = await units.BeginAsync(context, cancellationToken);
        return await store.HoldsAnywhereAsync(unit, userId, permission, clock.GetUtcNow().UtcDateTime, cancellationToken);
    }
}

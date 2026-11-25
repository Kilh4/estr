using Estr.Application;
using Estr.Kernel;
using Estr.Platform.Organization.Domain;

namespace Estr.Platform.Organization.Application;

public sealed record LegalEntityRef(Guid Id, string Code, string Name);

/// <summary>One node of the administrative tree. <c>LegalEntityInherited</c> is true when the entity comes from an ancestor.</summary>
public sealed record OrgTreeNode(
    Guid Id, string Code, string Name, string Kind, string KindName, string Status, string? FunctionCode, string? FunctionName,
    LegalEntityRef? LegalEntity, bool LegalEntityInherited, IReadOnlyList<OrgTreeNode> Children);

/// <summary>The whole tree, and what needs the administrator's attention (units acting for no legal entity).</summary>
public sealed record OrgTreeView(OrgTreeNode Root, int Units, IReadOnlyList<string> Warnings);

public sealed class OrganizationQueries(IUnitOfWorkFactory units, IOrganizationStore store)
{
    public async Task<OrgTreeView> TreeAsync(ICommandContext context, CancellationToken cancellationToken)
    {
        await using var unit = await units.BeginAsync(context, cancellationToken);
        var rows = await store.TreeAsync(unit, cancellationToken);
        return Build(rows);
    }

    public async Task<IReadOnlyList<LegalEntityView>> LegalEntitiesAsync(ICommandContext context, CancellationToken cancellationToken)
    {
        await using var unit = await units.BeginAsync(context, cancellationToken);
        return (await store.LegalEntitiesAsync(unit, cancellationToken)).Select(LegalEntityView.From).ToList();
    }

    public async Task<IReadOnlyList<OrgFunction>> FunctionsAsync(ICommandContext context, CancellationToken cancellationToken)
    {
        await using var unit = await units.BeginAsync(context, cancellationToken);
        return await store.FunctionsAsync(unit, cancellationToken);
    }

    /// <summary>Builds the nested tree from flat rows: children by kind (directorates, projects, departments), then code.</summary>
    public static OrgTreeView Build(IReadOnlyList<OrgUnitRow> rows)
    {
        ArgumentNullException.ThrowIfNull(rows);
        var byParent = rows.Where(r => r.Unit.ParentId is not null).ToLookup(r => r.Unit.ParentId!.Value);
        var root = rows.SingleOrDefault(r => r.Unit.ParentId is null)
            ?? throw new InvalidOperationException("The tenant has no head office; migration 0003 creates it.");
        var warnings = new List<string>();

        // The head office is every unit's ancestor, so a unit without an entity means the head office has none.
        var orphans = rows.Count(r => r.EffectiveLegalEntityId is null && r.Unit.IsActive);
        if (orphans > 0)
        {
            warnings.Add($"المركز الرئيسي بلا كيان قانوني، فالوحدات التي لا تتبع أي كيان عددها {orphans}. أنشئ الكيان القانوني واربطه بالمركز الرئيسي.");
        }

        OrgTreeNode Node(OrgUnitRow row)
        {
            var u = row.Unit;
            var children = byParent[u.Id].OrderBy(c => c.Unit.Kind).ThenBy(c => c.Unit.Code, StringComparer.Ordinal).Select(Node).ToList();
            var entity = row.EffectiveLegalEntityId is { } id ? new LegalEntityRef(id, row.EffectiveLegalEntityCode!, row.EffectiveLegalEntityName!) : null;
            return new OrgTreeNode(u.Id, u.Code, u.Name, OrgUnitKinds.Code(u.Kind), OrgUnitKinds.Name(u.Kind), u.Status, u.FunctionCode, row.FunctionName,
                entity, entity is not null && u.LegalEntityId != entity.Id, children);
        }

        var tree = Node(root);
        return new OrgTreeView(tree, rows.Count, warnings);
    }
}

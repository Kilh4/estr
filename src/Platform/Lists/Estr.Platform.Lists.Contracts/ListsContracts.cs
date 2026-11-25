using Estr.Contracts.Abstractions;
using Estr.Kernel;

namespace Estr.Platform.Lists.Contracts;

/// <summary>Lists' permission codes (catalog rows seeded by migration 0007). Both are company-wide.</summary>
public static class ListsPermissions
{
    /// <summary>Add items to extensible and tenant lists, change the tenant's own items and end them.</summary>
    public const string ItemsManage = "lists.items.manage";

    /// <summary>Create lists of the tenant's own.</summary>
    public const string DefinitionsManage = "lists.definitions.manage";
}

/// <summary>
/// A list item as another module stores and reads it. A record keeps <see cref="Code"/>; <see cref="Behavior"/> is the
/// product item whose meaning applies: the item itself for a product item, the one it behaves like for a tenant item, or
/// null for a tenant item that carries no behaviour.
/// </summary>
public sealed record ChoiceRef(string ListCode, string Code, string Name, string? Behavior, bool IsProduct);

/// <summary>Reads and checks list values inside the caller's unit of work.</summary>
public interface IChoiceLists
{
    /// <summary>
    /// For a value being chosen now: the item must exist in the list and be in force on <paramref name="onDate"/>.
    /// Otherwise throws a DomainException (lists.item_unknown, lists.item_not_in_force) whose message names the list.
    /// </summary>
    Task<ChoiceRef> ResolveAsync(IUnitOfWork unit, string listCode, string itemCode, DateOnly onDate, CancellationToken cancellationToken);

    /// <summary>For showing a stored value: the item whatever its dates, or null if no such item ever existed.</summary>
    Task<ChoiceRef?> DescribeAsync(IUnitOfWork unit, string listCode, string itemCode, CancellationToken cancellationToken);
}

/// <summary>A tenant created a list of its own. Schema version 1.</summary>
public sealed record ChoiceListCreatedV1(string ListCode, string Name) : IIntegrationEvent
{
    public string EventType => "lists.list.created";

    public int SchemaVersion => 1;
}

/// <summary>An item was added to a list, or its name, order or end date changed. Change is "added" or "updated". Schema version 1.</summary>
public sealed record ChoiceItemChangedV1(string ListCode, string ItemCode, string Change, DateOnly ValidFrom, DateOnly? ValidTo) : IIntegrationEvent
{
    public string EventType => "lists.item.changed";

    public int SchemaVersion => 1;
}

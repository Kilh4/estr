using Estr.Contracts.Abstractions;
using Estr.Platform.Lists.Domain;

namespace Estr.Platform.Lists.Application;

/// <summary>A list with how many items it holds and how many are in force on the day asked.</summary>
public sealed record ListSummary(ChoiceList List, int Items, int InForce);

public interface IListStore
{
    /// <summary>Serialises changes to one list (the advisory lock "lock|tenant|lists.list|code").</summary>
    Task LockListAsync(IUnitOfWork unit, string listCode, CancellationToken cancellationToken);

    /// <summary>Serialises creating lists (the advisory lock "lock|tenant|lists.catalog").</summary>
    Task LockCatalogAsync(IUnitOfWork unit, CancellationToken cancellationToken);

    Task<IReadOnlyList<ListSummary>> ListsAsync(IUnitOfWork unit, DateOnly day, CancellationToken cancellationToken);

    Task<ChoiceList?> FindListAsync(IUnitOfWork unit, string listCode, CancellationToken cancellationToken);

    Task<int> TenantListsAsync(IUnitOfWork unit, CancellationToken cancellationToken);

    /// <summary>Every item of the list, ended and future ones included, by sort order then code.</summary>
    Task<IReadOnlyList<ChoiceItem>> ItemsAsync(IUnitOfWork unit, string listCode, CancellationToken cancellationToken);

    Task<ChoiceItem?> FindItemAsync(IUnitOfWork unit, string listCode, string itemCode, CancellationToken cancellationToken);

    Task InsertListAsync(IUnitOfWork unit, ChoiceList list, DateTime at, string by, CancellationToken cancellationToken);

    Task InsertItemAsync(IUnitOfWork unit, ChoiceItem item, DateTime at, string by, CancellationToken cancellationToken);

    /// <summary>Writes name, description, sort order and end date; the rest of an item never changes (choice_item_guard).</summary>
    Task UpdateItemAsync(IUnitOfWork unit, ChoiceItem item, DateTime at, string by, CancellationToken cancellationToken);
}

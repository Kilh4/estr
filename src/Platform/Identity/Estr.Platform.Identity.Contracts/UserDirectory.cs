using Estr.Contracts.Abstractions;

namespace Estr.Platform.Identity.Contracts;

/// <summary>
/// A user as other modules may know them: id, sign-in name, its folded key (how sign-in lines name the user, even failed
/// ones), display name, and whether they can sign in.
/// </summary>
public sealed record UserRef(Guid Id, string Username, string UsernameKey, string DisplayName, bool IsActive);

/// <summary>Finds users of the current tenant inside the caller's unit of work.</summary>
public interface IUserDirectory
{
    /// <summary>By sign-in name, matched the way sign-in matches it (case and width folded).</summary>
    Task<UserRef?> FindByUsernameAsync(IUnitOfWork unit, string username, CancellationToken cancellationToken);

    Task<UserRef?> FindByIdAsync(IUnitOfWork unit, Guid id, CancellationToken cancellationToken);
}

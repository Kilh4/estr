using Estr.Platform.Identity.Application;

namespace Estr.Platform.Identity.Api;

public sealed record IdentitySignInResponse(
    IdentityUserResponse User, Guid SessionId, string CsrfToken, string? DeviceToken, int IdleMinutes, DateTime AbsoluteExpiresAt);

public sealed record IdentityUserResponse(Guid Id, string Username, string DisplayName);

public sealed record IdentityMeResponse(Guid Id, string Username, string DisplayName, Guid SessionId);

public sealed record IdentitySessionsResponse(IReadOnlyList<SessionView> Sessions);

public sealed record IdentitySignOutOthersResponse(int SignedOut);

public sealed record IdentityCsrfResponse(Guid SessionId, string CsrfToken);

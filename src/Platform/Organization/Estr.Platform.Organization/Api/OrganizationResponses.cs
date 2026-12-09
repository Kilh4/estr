using Estr.Platform.Organization.Application;

namespace Estr.Platform.Organization.Api;

public sealed record OrganizationLegalEntitiesResponse(IReadOnlyList<LegalEntityView> LegalEntities);

public sealed record OrganizationFunctionsResponse(IReadOnlyList<OrgFunction> Functions);

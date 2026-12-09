using Estr.Platform.Lists.Application;

namespace Estr.Platform.Lists.Api;

public sealed record ListsResponse(IReadOnlyList<ChoiceListSummaryView> Lists);

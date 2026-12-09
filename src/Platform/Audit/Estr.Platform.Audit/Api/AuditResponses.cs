using Estr.Platform.Audit.Application;

namespace Estr.Platform.Audit.Api;

public sealed record AuditIntegrityRunsResponse(IReadOnlyList<IntegrityRun> Runs);

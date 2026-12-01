using Estr.Persistence;
using Estr.Platform.Access;
using Estr.Platform.Audit;
using Estr.Worker;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

// The only process that dispatches the outbox and runs the daily audit integrity check in the Compose stack.
// Settings: ConnectionStrings:App + Estr:Database:PasswordFile (as the API), Estr:Audit:AnchorDirectory / AnchorKeyFile (signing key),
// Estr:Audit:IntegrityEveryHours, Estr:Worker:PulseDirectory (default <temp>/estr-worker; one <loop>.pulse file per loop, read by the
// container health check deploy/docker/worker-health.sh).
var builder = Host.CreateApplicationBuilder(args);
var configuration = builder.Configuration;

builder.Services.AddSingleton(TimeProvider.System);
var pulseDirectory = configuration["Estr:Worker:PulseDirectory"] is { Length: > 0 } configured ? configured : Path.Combine(Path.GetTempPath(), "estr-worker");
Directory.CreateDirectory(pulseDirectory);
builder.Services.AddSingleton<IWorkerPulse>(sp => new FileWorkerPulse(pulseDirectory, sp.GetRequiredService<TimeProvider>(), sp.GetRequiredService<ILogger<FileWorkerPulse>>()));
builder.Services.AddEstrPersistence();
builder.Services.AddAccessModule();
builder.Services.AddAuditModule(configuration);
builder.Services.AddOutboxWorker();
builder.Services.AddAuditIntegrityWorker(configuration);

using var host = builder.Build();
var log = host.Services.GetRequiredService<ILoggerFactory>().CreateLogger("Estr.Worker");
if (string.IsNullOrWhiteSpace(configuration["Estr:Audit:AnchorDirectory"]) || string.IsNullOrWhiteSpace(configuration["Estr:Audit:AnchorKeyFile"]))
{
    log.LogWarning("Audit anchoring is not configured (Estr:Audit:AnchorDirectory / AnchorKeyFile): the daily check verifies the chain inside the database only");
}

log.LogInformation("Estr.Worker started: outbox dispatch and daily audit integrity; pulse directory {PulseDirectory}", pulseDirectory);
await host.RunAsync();

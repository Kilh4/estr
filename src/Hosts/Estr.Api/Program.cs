using Estr.Api;
using Estr.Persistence;
using Estr.Platform.Diagnostics;
using Estr.Platform.Diagnostics.Api;
using Estr.Platform.Identity;
using Estr.Platform.Access;
using Estr.Platform.Access.Api;
using Estr.Platform.Audit;
using Estr.Platform.Audit.Api;
using Estr.Platform.Identity.Api;
using Estr.Platform.Lists;
using Estr.Platform.Lists.Api;
using Estr.Platform.Workflow;
using Estr.Platform.Workflow.Api;
using Estr.Platform.Organization;
using Estr.Platform.Organization.Api;
using Estr.Web;
using Npgsql;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddEstrPersistence();
builder.Services.AddEstrWeb();
builder.Services.AddIdentityModule();
builder.Services.AddDiagnosticsModule();
builder.Services.AddOrganizationModule();
builder.Services.AddAccessModule();
builder.Services.AddAuditModule(builder.Configuration);
builder.Services.AddListsModule();
builder.Services.AddWorkflowModule();
// The contract the generated clients are built from (P0-3): contracts/openapi/estr-v1.json, written by tools/openapi-codegen.
builder.Services.AddOpenApi("v1", EstrOpenApi.Configure);

// The background loops belong to Estr.Worker. They run inside the API only when Estr:Workers:InProcess is true (default, one-process development);
// the Compose stack sets it to false so that only the Worker container dispatches the outbox and runs the daily audit check.
if (WorkerSettings.OutboxEnabledInProcess(builder.Configuration))
{
    builder.Services.AddOutboxWorker();
}

if (AuditModule.EnabledInProcess(builder.Configuration))
{
    builder.Services.AddAuditIntegrityWorker(builder.Configuration);
}

var app = builder.Build();

// Order matters: errors → routing → tenant from host → session → declared access → endpoint.
app.UseEstrErrors();
app.UseRouting();
app.UseEstrTenancy();
app.UseEstrSessions();
app.UseEstrAccess();

app.MapGet("/health/live", () => Results.Ok(new HealthStatusResponse("live")))
    .AllowAnonymousEstr()
    .WithName("HealthLive")
    .Produces<HealthStatusResponse>(StatusCodes.Status200OK);
app.MapGet("/health/ready", async (NpgsqlDataSource db, CancellationToken cancellationToken) =>
{
    await using var cmd = db.CreateCommand("SELECT 1");
    await cmd.ExecuteScalarAsync(cancellationToken);
    return Results.Ok(new HealthStatusResponse("ready"));
})
    .AllowAnonymousEstr()
    .WithName("HealthReady")
    .Produces<HealthStatusResponse>(StatusCodes.Status200OK);
if (app.Environment.IsDevelopment())
{
    app.MapOpenApi("/openapi/{documentName}.json").AllowAnonymousEstr();
}

app.MapIdentity();
app.MapDiagnostics();
app.MapOrganization();
app.MapAccess();
app.MapAudit();
app.MapLists();
app.MapWorkflow();

await app.RunAsync();

/// <summary>Entry point, visible to the in-process test host.</summary>
public partial class Program;

namespace Estr.Api
{
    public sealed record HealthStatusResponse(string Status);
}

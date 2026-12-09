using Microsoft.AspNetCore.OpenApi;
using Microsoft.OpenApi;

/// <summary>
/// The OpenAPI 3.1 contract of the API (P0-3, TD-002). tools/openapi-codegen/build.mjs writes it to
/// contracts/openapi/estr-v1.json and generates the TypeScript client (web/src/api) and the C# client
/// (Estr.ApiClient/Generated) from it; CI fails when they are stale.
/// </summary>
internal static class EstrOpenApi
{
    public static void Configure(OpenApiOptions options)
    {
        options.OpenApiVersion = OpenApiSpecVersion.OpenApi3_1;
        options.AddDocumentTransformer((document, _, _) =>
        {
            document.Info = new OpenApiInfo
            {
                Title = "ESTR API",
                Version = "v1",
                Description = "Generated from the running endpoints. Sessions: browser clients use the session cookie and send the "
                    + "CSRF token in X-CSRF-Token; desktop clients send Authorization: Bearer. Writes carry Idempotency-Key.",
            };
            document.Servers = [];   // the client chooses the server; the contract does not name a machine
            return Task.CompletedTask;
        });
    }
}

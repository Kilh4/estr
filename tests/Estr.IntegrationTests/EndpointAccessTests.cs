using Estr.Web;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;

namespace Estr.IntegrationTests;

/// <summary>Every route declares who may call it (estr-access-security, rule 1). An undeclared one would be refused at run time; this finds it at build time.</summary>
public sealed class EndpointAccessTests(DatabaseFixture fx)
{
    [Fact]
    public void Every_endpoint_declares_its_access()
    {
        var endpoints = fx.Api.Services.GetRequiredService<EndpointDataSource>().Endpoints.OfType<RouteEndpoint>().ToList();
        Assert.True(endpoints.Count >= 10, $"expected the API's endpoints, found {endpoints.Count}");
        var undeclared = endpoints.Where(e => e.Metadata.GetMetadata<EstrAccessMetadata>() is null).Select(e => e.RoutePattern.RawText).ToList();
        Assert.Empty(undeclared);
        var anonymous = endpoints.Where(e => e.Metadata.GetMetadata<EstrAccessMetadata>()!.Access == EstrAccess.Anonymous).Select(e => e.RoutePattern.RawText).Order(StringComparer.Ordinal).ToList();
        Assert.Equal(["/health/live", "/health/ready", "/v1/identity/sessions"], anonymous);
    }

    /// <summary>
    /// Slice 10: a write on company data names its permission. Only the user's own account (/v1/identity) and the walking
    /// skeleton's ping (/v1/diagnostics) write with sign-in alone.
    /// </summary>
    [Fact]
    public void Every_write_on_company_data_names_its_permission()
    {
        var writes = fx.Api.Services.GetRequiredService<EndpointDataSource>().Endpoints.OfType<RouteEndpoint>()
            .Where(e => e.Metadata.GetMetadata<HttpMethodMetadata>()?.HttpMethods.Any(m => m is "POST" or "PUT" or "PATCH" or "DELETE") == true)
            .Where(e => e.RoutePattern.RawText is { } p && !p.StartsWith("/v1/identity", StringComparison.Ordinal) && !p.StartsWith("/v1/diagnostics", StringComparison.Ordinal))
            .ToList();
        Assert.True(writes.Count >= 8, $"expected organization and access writes, found {writes.Count}");
        var bare = writes.Where(e => e.Metadata.GetMetadata<EstrAccessMetadata>() is not { Access: EstrAccess.Permission, Permission: not null })
            .Select(e => e.RoutePattern.RawText).ToList();
        Assert.Empty(bare);
    }
}

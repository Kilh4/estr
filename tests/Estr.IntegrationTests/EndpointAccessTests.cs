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
}

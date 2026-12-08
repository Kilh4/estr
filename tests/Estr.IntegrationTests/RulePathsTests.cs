using Estr.Testing;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;

namespace Estr.IntegrationTests;

public sealed class RulePathsTests(DatabaseFixture fx)
{
    [Fact]
    public void FF31_each_write_has_exactly_one_rule_paths_row()
    {
        var source = fx.Api.Services.GetRequiredService<EndpointDataSource>();
        var routes = ApiRouteChecks.Methods(source)
            .Where(r => ApiRouteChecks.IsWrite(r.Method))
            .Select(r => $"{r.Method} {r.Endpoint.RoutePattern.RawText}")
            .ToHashSet(StringComparer.Ordinal);
        Assert.NotEmpty(routes);

        var rows = new HashSet<string>(StringComparer.Ordinal);
        var file = Path.Combine(RepoPaths.Root, "docs", "engineering", "rule-paths.md");
        foreach (var line in File.ReadLines(file).Select(l => l.Trim()).Where(l => l.StartsWith('|')))
        {
            var cells = line.Trim('|').Split('|', StringSplitOptions.TrimEntries);
            if (cells.All(c => c.Trim(':').All(ch => ch == '-')) || cells[0] == "Method")
            {
                continue;
            }

            Assert.True(cells.Length == 6 && cells.All(c => c.Length > 0), $"Malformed rule-paths row: {line}");
            var route = $"{cells[0].Trim('`')} {cells[1].Trim('`')}";
            Assert.True(rows.Add(route), $"Duplicate rule-paths row: {route}");
        }

        var differences = routes.Except(rows).Order(StringComparer.Ordinal).Select(r => $"Missing rule-paths row: {r}")
            .Concat(rows.Except(routes).Order(StringComparer.Ordinal).Select(r => $"Stale rule-paths row: {r}"))
            .ToArray();
        Assert.True(differences.Length == 0, string.Join(Environment.NewLine, differences));
    }
}

internal static class ApiRouteChecks
{
    public static IEnumerable<(string Method, RouteEndpoint Endpoint)> Methods(EndpointDataSource source) =>
        from endpoint in source.Endpoints.OfType<RouteEndpoint>()
        from method in endpoint.Metadata.GetMetadata<HttpMethodMetadata>()?.HttpMethods ?? []
        select (method, endpoint);

    public static bool IsWrite(string method) => method is "POST" or "PUT" or "PATCH" or "DELETE";
}

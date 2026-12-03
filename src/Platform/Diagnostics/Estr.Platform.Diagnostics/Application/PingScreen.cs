using System.Text.Json;

namespace Estr.Platform.Diagnostics.Application;

internal static class PingScreen
{
    internal static JsonElement Definition { get; } = Load();

    private static JsonElement Load()
    {
        using var resource = typeof(PingScreen).Assembly.GetManifestResourceStream("diagnostics.ping.screen.json")
            ?? throw new InvalidOperationException("Missing diagnostics ping screen.");
        return JsonSerializer.Deserialize<JsonElement>(resource);
    }
}

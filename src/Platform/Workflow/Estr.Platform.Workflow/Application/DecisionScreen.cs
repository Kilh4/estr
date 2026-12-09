using System.Text.Json;

namespace Estr.Platform.Workflow.Application;

/// <summary>The versioned product definition, packaged in the assembly so both renderers see the same bytes.</summary>
internal static class DecisionScreen
{
    internal static JsonElement Definition { get; } = Load();

    private static JsonElement Load()
    {
        using var resource = typeof(DecisionScreen).Assembly.GetManifestResourceStream("workflow.decision.screen.json")
            ?? throw new InvalidOperationException("Missing workflow decision screen.");
        return JsonSerializer.Deserialize<JsonElement>(resource);
    }
}

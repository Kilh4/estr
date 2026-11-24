using System.Reflection;
using Estr.TestHarness;

namespace Estr.ArchitectureTests;

/// <summary>
/// FF-01, FF-02, FF-03, FF-04, FF-17. Each rule also runs against a synthetic violation that it must catch,
/// so a broken rule cannot pass silently.
/// </summary>
public sealed class FitnessFunctionTests
{
    private const double DistanceWarn = 0.2;
    private const double DistanceFail = 0.4;

    [Test]
    public void Repository_has_projects_to_inspect()
    {
        var projects = Repo.SourceProjects();
        Check.True(projects.Count >= 6, $"expected at least 6 src projects, found {projects.Count}: {string.Join(", ", projects.Select(p => p.Name))}");
        Console.WriteLine("  inspected: " + string.Join(", ", projects.Select(p => $"{p.Name}[{p.Layer}]")));
    }

    [Test]
    public void FF01_no_cycles_between_modules()
    {
        var cycles = Rules.ModuleCycles(Repo.SourceProjects());
        Check.True(cycles.Count == 0, "module cycles: " + string.Join(" | ", cycles.Select(c => string.Join(" ↔ ", c))));
    }

    [Test]
    public void FF01_self_test_detects_a_cycle()
    {
        var synthetic = new[]
        {
            Node("Estr.A.Application", "A", Layer.Application, "Estr.B.Contracts"),
            Node("Estr.A.Contracts", "A", Layer.Contracts),
            Node("Estr.B.Application", "B", Layer.Application, "Estr.A.Contracts"),
            Node("Estr.B.Contracts", "B", Layer.Contracts),
        };
        var cycles = Rules.ModuleCycles(synthetic);
        Check.Equal(1, cycles.Count, "one cycle A ↔ B");
    }

    [Test]
    public void FF02_every_src_project_has_an_assembly_to_inspect()
    {
        var missing = Repo.SourceProjects()
            .Where(p => !File.Exists(Path.Combine(AppContext.BaseDirectory, p.Name + ".dll")))
            .Select(p => p.Name)
            .ToList();
        Check.True(missing.Count == 0, "src projects not inspected (not built into the test output): " + string.Join(", ", missing));
    }

    [Test]
    public void FF02_no_double_or_float_in_src_types()
    {
        var violations = new List<string>();
        foreach (var assembly in SourceAssemblies())
        {
            violations.AddRange(FloatingPointMembers(LoadableTypes(assembly)));
        }

        Check.True(violations.Count == 0, "floating point in src signatures: " + string.Join("; ", violations));
    }

    [Test]
    public void FF02_no_double_or_float_in_src_method_bodies()
    {
        var src = Path.Combine(Repo.Root(), "src");
        var sep = Path.DirectorySeparatorChar;
        var hits = Directory.GetFiles(src, "*.cs", SearchOption.AllDirectories)
            .Where(f => !f.Contains($"{sep}obj{sep}", StringComparison.Ordinal) && !f.Contains($"{sep}bin{sep}", StringComparison.Ordinal))
            .SelectMany(f => FloatingPointScan.Tokens(File.ReadAllText(f)).Select(h => $"{Path.GetRelativePath(src, f)}:{h}"))
            .ToList();
        Check.True(hits.Count == 0, "floating point in src code: " + string.Join("; ", hits));
    }

    [Test]
    public void FF02_self_test_detects_floating_point_inside_a_body()
    {
        const string code = "class X { decimal F(decimal a) { double r = 0.15; /* double in comment */ var s = \"float in text\"; return (decimal)((float)a * (float)r); } }";
        var hits = FloatingPointScan.Tokens(code);
        Check.Equal(3, hits.Count, "double local and two float casts, but not the comment or the string: " + string.Join("; ", hits));
    }

    [Test]
    public void FF02_self_test_detects_double_and_float()
    {
        var found = FloatingPointMembers([typeof(SyntheticViolations.BadAmount)]);
        Check.Equal(4, found.Count, "field, nullable-float property, return and parameter must all be caught: " + string.Join("; ", found));
    }

    [Test]
    public void FF03_layers_depend_inward_and_modules_meet_only_through_contracts()
    {
        var violations = Rules.LayerViolations(Repo.SourceProjects());
        Check.True(violations.Count == 0, "layer violations: " + string.Join("; ", violations));
    }

    [Test]
    public void FF03_self_test_detects_violations()
    {
        var synthetic = new[]
        {
            Node("Estr.Kernel", "Estr.Kernel", Layer.BuildingBlock),
            Node("Estr.Application", "Estr.Application", Layer.BuildingBlock),
            Node("Estr.A.Domain", "A", Layer.Domain, "Estr.A.Application", "Estr.Application"),
            Node("Estr.A.Application", "A", Layer.Application, "Estr.B.Domain"),
            Node("Estr.B.Domain", "B", Layer.Domain),
            Node("Estr.B.Contracts", "B", Layer.Contracts, "Estr.A.Domain"),
            Node("Estr.C.Application", "C", Layer.Application, "Estr.C.Persistence"),
            Node("Estr.C.Persistence", "Estr.C.Persistence", Layer.Unclassified, "Estr.B.Domain"),
        };
        var violations = Rules.LayerViolations(synthetic);
        Check.Equal(7, violations.Count,
            "Domain→Application, Domain→Estr.Application, cross-module Domain, Contracts→other Domain, unclassified project, "
            + "reference to unclassified, unclassified reaching another module's Domain: " + string.Join("; ", violations));
    }

    [Test]
    public void FF03_classifies_by_folder_and_name()
    {
        Check.Equal(Layer.Unclassified, Repo.Classify("Estr.Billing.Persistence", "/r/src/Modules/Billing/Estr.Billing.Persistence.csproj")!.Value.Layer, "unknown suffix");
        Check.Equal(Layer.Host, Repo.Classify("Estr.Api", "/r/src/Hosts/Estr.Api/Estr.Api.csproj")!.Value.Layer, "host folder");
        Check.Equal(Layer.Domain, Repo.Classify("Estr.Finance.GeneralLedger.Domain", "/r/src/Modules/x.csproj")!.Value.Layer, "dotted module name");
        Check.Equal("Finance.GeneralLedger", Repo.Classify("Estr.Finance.GeneralLedger.Domain", "/r/src/Modules/x.csproj")!.Value.Module, "module name");
    }

    [Test]
    public void FF04_distance_from_main_sequence()
    {
        var counts = SourceAssemblies().ToDictionary(a => a.GetName().Name!, a => CountTypes(a), StringComparer.Ordinal);
        var metrics = Rules.Metrics(Repo.SourceProjects(), name => counts.TryGetValue(name, out var c) ? c : (0, 0));
        var failures = new List<string>();
        foreach (var m in metrics)
        {
            var d = m.Distance is null ? "n/a (no coupling to other modules yet)" : m.Distance.Value.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture);
            Console.WriteLine($"  FF-04 {m.Module}: Ca={m.Ca} Ce={m.Ce} I={Fmt(m.Instability)} A={m.Abstractness:0.00} D={d}");
            if (m.Distance > DistanceFail)
            {
                failures.Add($"{m.Module} D={m.Distance:0.00} > {DistanceFail}");
            }
            else if (m.Distance > DistanceWarn)
            {
                Console.WriteLine($"  WARN FF-04 {m.Module} D={m.Distance:0.00} > {DistanceWarn}");
            }
        }

        Check.True(failures.Count == 0, string.Join("; ", failures));
    }

    [Test]
    public void FF04_self_test_flags_a_concrete_stable_module()
    {
        // B is depended on by A (Ca=1, Ce=0 → I=0) and has no abstractions (A=0) → D=1: zone of pain.
        var synthetic = new[]
        {
            Node("Estr.A.Application", "A", Layer.Application, "Estr.B.Contracts"),
            Node("Estr.B.Contracts", "B", Layer.Contracts),
        };
        var metrics = Rules.Metrics(synthetic, name => name == "Estr.B.Contracts" ? (0, 4) : (0, 1));
        var b = metrics.Single(m => m.Module == "B");
        Check.True(b.Distance > DistanceFail, $"D of B should exceed {DistanceFail}, was {b.Distance}");
    }

    [Test]
    public void FF17_desktop_client_has_no_embedded_browser()
    {
        // Whole src tree, not only src/Clients: a desktop project placed elsewhere is still scanned.
        var clients = Path.Combine(Repo.Root(), "src");
        string[] forbidden = ["WebView2", "CefSharp", "Microsoft.Web.WebView", "<WebBrowser", "Controls.WebBrowser", "Electron", "Chromium"];
        var files = Directory.Exists(clients)
            ? Directory.GetFiles(clients, "*.*", SearchOption.AllDirectories)
                .Where(f => f.EndsWith(".cs", StringComparison.Ordinal) || f.EndsWith(".xaml", StringComparison.Ordinal) || f.EndsWith(".csproj", StringComparison.Ordinal))
                .ToList()
            : [];
        var hits = files.SelectMany(f => forbidden.Where(t => File.ReadAllText(f).Contains(t, StringComparison.OrdinalIgnoreCase)).Select(t => $"{Path.GetFileName(f)}: {t}")).ToList();
        var wpf = files.Count(f => f.EndsWith(".csproj", StringComparison.Ordinal) && File.ReadAllText(f).Contains("<UseWPF>true</UseWPF>", StringComparison.OrdinalIgnoreCase));
        Console.WriteLine($"  FF-17 scanned {files.Count} src files; WPF projects: {wpf}" + (wpf == 0 ? " (Estr.Desktop not created yet: WPF needs Windows, slice 0.2 — vacuous until then)" : string.Empty));
        Check.True(hits.Count == 0, "embedded browser in desktop client: " + string.Join("; ", hits));
    }

    private static ProjectNode Node(string name, string module, Layer layer, params string[] refs) => new(name, module, layer, refs, name + ".csproj");

    private static string Fmt(double? v) => v is null ? "n/a" : v.Value.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture);

    private static List<Assembly> SourceAssemblies()
    {
        var names = Repo.SourceProjects().Select(p => p.Name).ToHashSet(StringComparer.Ordinal);
        return names.Select(n => Path.Combine(AppContext.BaseDirectory, n + ".dll"))
            .Where(File.Exists)
            .Select(Assembly.LoadFrom)
            .ToList();
    }

    private static Type[] LoadableTypes(Assembly assembly)
    {
        try
        {
            return assembly.GetTypes();
        }
        catch (ReflectionTypeLoadException ex)
        {
            return ex.Types.Where(t => t is not null).Select(t => t!).ToArray();
        }
    }

    private static (int Abstract, int Total) CountTypes(Assembly assembly)
    {
        var types = LoadableTypes(assembly).Where(t => !t.Name.Contains('<', StringComparison.Ordinal)).ToList();
        return (types.Count(t => t.IsInterface || t.IsAbstract && !t.IsSealed), types.Count);
    }

    private static bool IsFloating(Type type)
    {
        if (type == typeof(double) || type == typeof(float) || type == typeof(Half))
        {
            return true;
        }

        if (type.HasElementType && type.GetElementType() is { } element)
        {
            return IsFloating(element);
        }

        return type.IsGenericType && type.GetGenericArguments().Any(IsFloating);
    }

    private static List<string> FloatingPointMembers(IEnumerable<Type> types)
    {
        const BindingFlags all = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly;
        var found = new List<string>();
        foreach (var t in types)
        {
            found.AddRange(t.GetFields(all).Where(f => IsFloating(f.FieldType) && !f.Name.Contains("k__BackingField", StringComparison.Ordinal)).Select(f => $"{t.FullName}.{f.Name} (field)"));
            found.AddRange(t.GetProperties(all).Where(p => IsFloating(p.PropertyType)).Select(p => $"{t.FullName}.{p.Name} (property)"));
            foreach (var m in t.GetMethods(all).Where(m => !m.IsSpecialName))
            {
                if (IsFloating(m.ReturnType))
                {
                    found.Add($"{t.FullName}.{m.Name} (return)");
                }

                found.AddRange(m.GetParameters().Where(p => IsFloating(p.ParameterType)).Select(p => $"{t.FullName}.{m.Name}({p.Name})"));
            }

            foreach (var c in t.GetConstructors(all))
            {
                found.AddRange(c.GetParameters().Where(p => IsFloating(p.ParameterType)).Select(p => $"{t.FullName}.ctor({p.Name})"));
            }
        }

        return found;
    }
}

/// <summary>Deliberate violations used only by the self-tests. Not in src, so FF-02 on src is unaffected.</summary>
internal static class SyntheticViolations
{
    internal sealed class BadAmount
    {
#pragma warning disable CA1051, CS0649, IDE0044, CA1822, CA1805, CA1823, IDE0051, CS0169
        public double Field;
#pragma warning restore CA1051, CS0649, IDE0044, CA1822, CA1805, CA1823, IDE0051, CS0169

        public float? MaybeRate { get; set; }

        public static double Total() => 0d;

        public static void Set(double amount) => _ = amount;
    }
}

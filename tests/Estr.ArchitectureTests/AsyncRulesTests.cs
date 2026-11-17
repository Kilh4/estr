using System.Reflection;
using System.Runtime.CompilerServices;

namespace Estr.ArchitectureTests;

/// <summary>target-architecture §15: no async void, and every public async API takes a CancellationToken.</summary>
public sealed class AsyncRulesTests
{
    private const BindingFlags All = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly;

    [Fact]
    public void No_async_void_methods()
    {
        var violations = EstrAssemblies.All.SelectMany(a => a.GetTypes()).SelectMany(t => t.GetMethods(All)
                .Where(m => m.ReturnType == typeof(void) && m.IsDefined(typeof(AsyncStateMachineAttribute), false))
                .Select(m => $"{t.FullName}.{m.Name}"))
            .ToList();
        Assert.Empty(violations);
    }

    [Fact]
    public void Public_async_methods_take_a_cancellation_token()
    {
        var violations = EstrAssemblies.All.SelectMany(a => a.GetExportedTypes()).SelectMany(t => t.GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly)
                .Where(m => typeof(Task).IsAssignableFrom(m.ReturnType) || (m.ReturnType.IsGenericType && m.ReturnType.GetGenericTypeDefinition() == typeof(ValueTask<>)))
                .Where(m => !m.IsSpecialName && m.Name != "DisposeAsync" && m.Name != "ExecuteAsync" && m.Name != "InvokeAsync" && m.Name != "<Main>$")
                .Where(m => m.GetParameters().All(p => p.ParameterType != typeof(CancellationToken)))
                .Select(m => $"{t.FullName}.{m.Name}"))
            .ToList();
        Assert.Empty(violations);
    }
}

using System.Diagnostics;
using System.Reflection;

namespace Estr.TestHarness;

[AttributeUsage(AttributeTargets.Method, AllowMultiple = false)]
public sealed class TestAttribute : Attribute
{
}

public sealed class AssertionException : Exception
{
    public AssertionException()
    {
    }

    public AssertionException(string message)
        : base(message)
    {
    }

    public AssertionException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}

public static class Check
{
    public static void True(bool condition, string message)
    {
        if (!condition)
        {
            throw new AssertionException(message);
        }
    }

    public static void Equal<T>(T expected, T actual, string what)
    {
        if (!EqualityComparer<T>.Default.Equals(expected, actual))
        {
            throw new AssertionException($"{what}: expected <{expected}> but was <{actual}>");
        }
    }

    public static TException Throws<TException>(Action action, string what)
        where TException : Exception
    {
        ArgumentNullException.ThrowIfNull(action);
        try
        {
            action();
        }
        catch (TException ex)
        {
            return ex;
        }
        catch (Exception ex)
        {
            throw new AssertionException($"{what}: expected {typeof(TException).Name} but got {ex.GetType().Name}: {ex.Message}");
        }

        throw new AssertionException($"{what}: expected {typeof(TException).Name} but nothing was thrown");
    }

    public static async Task<TException> ThrowsAsync<TException>(Func<Task> action, string what)
        where TException : Exception
    {
        ArgumentNullException.ThrowIfNull(action);
        try
        {
            await action().ConfigureAwait(false);
        }
        catch (TException ex)
        {
            return ex;
        }
        catch (Exception ex)
        {
            throw new AssertionException($"{what}: expected {typeof(TException).Name} but got {ex.GetType().Name}: {ex.Message}");
        }

        throw new AssertionException($"{what}: expected {typeof(TException).Name} but nothing was thrown");
    }
}

/// <summary>Runs every public static or instance method marked [Test]. Exit code 0 only when all pass.</summary>
public static class Runner
{
    public static async Task<int> RunAsync(Assembly assembly, TextWriter output)
    {
        ArgumentNullException.ThrowIfNull(assembly);
        ArgumentNullException.ThrowIfNull(output);
        var hidden = assembly.GetTypes()
            .SelectMany(t => t.GetMethods(BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static).Select(m => (Type: t, Method: m)))
            .Where(x => x.Method.GetCustomAttribute<TestAttribute>() is not null)
            .ToList();
        var tests = assembly.GetTypes()
            .SelectMany(t => t.GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.Static).Select(m => (Type: t, Method: m)))
            .Where(x => x.Method.GetCustomAttribute<TestAttribute>() is not null)
            .OrderBy(x => x.Type.FullName, StringComparer.Ordinal)
            .ThenBy(x => x.Method.Name, StringComparer.Ordinal)
            .ToList();

        int passed = 0, failed = 0;
        foreach (var (type, method) in hidden)
        {
            failed++;
            await output.WriteLineAsync($"FAIL {type.Name}.{method.Name}: [Test] method is not public, so it would never run").ConfigureAwait(false);
        }

        var watch = Stopwatch.StartNew();
        foreach (var (type, method) in tests)
        {
            var name = $"{type.Name}.{method.Name}";
            try
            {
                var target = method.IsStatic ? null : Activator.CreateInstance(type);
                var result = method.Invoke(target, null);
                if (result is Task task)
                {
                    await task.ConfigureAwait(false);
                }

                passed++;
                await output.WriteLineAsync($"PASS {name}").ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                failed++;
                var inner = ex is TargetInvocationException { InnerException: not null } tie ? tie.InnerException! : ex;
                await output.WriteLineAsync($"FAIL {name}: {inner.Message}").ConfigureAwait(false);
            }
        }

        await output.WriteLineAsync($"{assembly.GetName().Name}: {passed} passed, {failed} failed, {tests.Count + hidden.Count} total ({watch.ElapsedMilliseconds} ms)").ConfigureAwait(false);
        return failed == 0 && tests.Count > 0 ? 0 : 1;
    }
}

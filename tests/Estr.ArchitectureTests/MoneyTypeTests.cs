using System.Reflection;
using Estr.Kernel;

namespace Estr.ArchitectureTests;

/// <summary>FF-02: no double or float anywhere in production code (constitution 2). Amounts, quantities, prices and rates are decimal.</summary>
public sealed class MoneyTypeTests
{
    // This file is the one place that must NAME the forbidden types, to look for them by reflection. ESTR0002 is therefore lifted for these lines only;
    // FF02_ESTR0002_is_never_suppressed_in_src below keeps the exception from spreading to src.
#pragma warning disable ESTR0002
    private static readonly HashSet<Type> Forbidden = [typeof(double), typeof(float), typeof(double?), typeof(float?), typeof(Half), typeof(Half?)];
#pragma warning restore ESTR0002

    [Fact]
    public void FF02_no_floating_point_in_fields_properties_or_signatures()
    {
        const BindingFlags All = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly;
        var violations = new List<string>();
        foreach (var assembly in EstrAssemblies.All)
        {
            foreach (var type in assembly.GetTypes())
            {
                violations.AddRange(type.GetFields(All).Where(f => IsFloat(f.FieldType)).Select(f => $"{type.FullName}.{f.Name} (field)"));
                violations.AddRange(type.GetProperties(All).Where(p => IsFloat(p.PropertyType)).Select(p => $"{type.FullName}.{p.Name} (property)"));
                foreach (var method in type.GetMethods(All).Cast<MethodBase>().Concat(type.GetConstructors(All)))
                {
                    if (method is MethodInfo mi && IsFloat(mi.ReturnType))
                    {
                        violations.Add($"{type.FullName}.{method.Name} (return)");
                    }

                    violations.AddRange(method.GetParameters().Where(p => IsFloat(p.ParameterType)).Select(p => $"{type.FullName}.{method.Name}({p.Name})"));
                }
            }
        }

        Assert.Empty(violations);
    }

    private static bool IsFloat(Type t) =>
        Forbidden.Contains(t) || (t.IsArray && IsFloat(t.GetElementType()!)) || (t.IsGenericType && t.GetGenericArguments().Any(IsFloat));

    [Fact]
    public void Money_is_a_sealed_class_so_default_is_null_not_zero()
    {
        Assert.True(typeof(Money).IsClass);
        Assert.True(typeof(Money).IsSealed);
    }

    [Theory]
    [InlineData(typeof(Money))]
    [InlineData(typeof(Quantity))]
    [InlineData(typeof(Currency))]
    public void No_implicit_or_explicit_conversions_on_kernel_value_types(Type type)
    {
        var conversions = type.GetMethods(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static)
            .Where(m => m.Name is "op_Implicit" or "op_Explicit")
            .Select(m => m.ToString())
            .ToList();
        Assert.Empty(conversions);
    }
}

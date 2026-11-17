using System.Reflection;

namespace Estr.ArchitectureTests;

/// <summary>FF-02: no double or float anywhere in production code (constitution 2). Amounts, quantities, prices and rates are decimal.</summary>
public sealed class MoneyTypeTests
{
    private static readonly HashSet<Type> Forbidden = [typeof(double), typeof(float), typeof(double?), typeof(float?)];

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
}

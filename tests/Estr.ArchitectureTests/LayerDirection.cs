using Mono.Cecil;
using Mono.Cecil.Cil;

namespace Estr.ArchitectureTests;

/// <summary>
/// FF-23: inside every module the layers point one way, Domain ← Application ← Api, and Infrastructure only implements Application
/// (target-architecture §4). Read straight from the IL with Cecil, every type including the compiler-generated ones (async state machines,
/// lambda closures, local functions, which C# nests inside the type that wrote them and which have no namespace of their own), and every
/// place a type can be named: base type, interfaces, fields, properties, events, method signatures, locals, attributes, generic arguments,
/// and each instruction operand.
/// Why not only NetArchTest (FF-03)? On 2026-12-03 an Application command built an Api record inside an async lambda
/// (Estr.Platform.Access, merge of ext/codex-gpt-6.2-sol/p0-3b) and FF03_application_does_not_depend_on_infrastructure_or_api stayed green.
/// </summary>
public static class LayerDirection
{
    public enum Layer { Domain, Application, Infrastructure, Api }

    /// <summary>Which layers a layer may not reach. The module root (composition, e.g. IdentityModule) and other namespaces are not layers and are free.</summary>
    private static readonly Dictionary<Layer, Layer[]> Forbidden = new()
    {
        [Layer.Domain] = [Layer.Application, Layer.Infrastructure, Layer.Api],
        [Layer.Application] = [Layer.Infrastructure, Layer.Api],
        [Layer.Infrastructure] = [Layer.Api],
        [Layer.Api] = [Layer.Infrastructure],
    };

    public static Layer? LayerOf(string? @namespace, string module)
    {
        if (string.IsNullOrEmpty(@namespace))
        {
            return null;
        }

        foreach (var layer in Enum.GetValues<Layer>())
        {
            var prefix = $"{module}.{layer}";
            if (@namespace == prefix || @namespace.StartsWith(prefix + ".", StringComparison.Ordinal))
            {
                return layer;
            }
        }

        return null;
    }

    /// <summary>"From -> To (where)" for every reference that goes the wrong way, sorted and distinct.</summary>
    public static IReadOnlyList<string> Violations(ModuleDefinition module, string moduleName)
    {
        var found = new SortedSet<string>(StringComparer.Ordinal);
        foreach (var type in module.GetTypes())
        {
            var owner = Outermost(type);
            if (LayerOf(owner.Namespace, moduleName) is not { } from)
            {
                continue;
            }

            foreach (var (target, where) in References(type))
            {
                if (LayerOf(Outermost(target).Namespace, moduleName) is { } to && Forbidden[from].Contains(to))
                {
                    found.Add($"{owner.FullName} ({from}) -> {Outermost(target).FullName} ({to}) via {where}");
                }
            }
        }

        return [.. found];
    }

    private static TypeReference Outermost(TypeReference type)
    {
        var t = type.GetElementType();
        while (t.DeclaringType is not null)
        {
            t = t.DeclaringType;
        }

        return t;
    }

    private static IEnumerable<(TypeReference Type, string Where)> References(TypeDefinition type)
    {
        var name = type.FullName;
        if (type.BaseType is not null)
        {
            foreach (var t in Expand(type.BaseType)) { yield return (t, $"{name} base type"); }
        }

        foreach (var i in type.Interfaces)
        {
            foreach (var t in Expand(i.InterfaceType)) { yield return (t, $"{name} interface"); }
        }

        foreach (var a in type.CustomAttributes)
        {
            foreach (var t in Expand(a.AttributeType)) { yield return (t, $"{name} attribute"); }
        }

        foreach (var f in type.Fields)
        {
            foreach (var t in Expand(f.FieldType)) { yield return (t, $"{name}.{f.Name} field"); }
        }

        foreach (var p in type.Properties)
        {
            foreach (var t in Expand(p.PropertyType)) { yield return (t, $"{name}.{p.Name} property"); }
        }

        foreach (var e in type.Events)
        {
            foreach (var t in Expand(e.EventType)) { yield return (t, $"{name}.{e.Name} event"); }
        }

        foreach (var m in type.Methods)
        {
            var where = $"{name}.{m.Name}";
            foreach (var t in Expand(m.ReturnType)) { yield return (t, where + " return"); }
            foreach (var p in m.Parameters)
            {
                foreach (var t in Expand(p.ParameterType)) { yield return (t, where + " parameter"); }
            }

            foreach (var a in m.CustomAttributes)
            {
                foreach (var t in Expand(a.AttributeType)) { yield return (t, where + " attribute"); }
            }

            if (!m.HasBody)
            {
                continue;
            }

            foreach (var v in m.Body.Variables)
            {
                foreach (var t in Expand(v.VariableType)) { yield return (t, where + " local"); }
            }

            foreach (var instruction in m.Body.Instructions)
            {
                foreach (var t in OperandTypes(instruction)) { yield return (t, where + " body"); }
            }
        }
    }

    private static IEnumerable<TypeReference> OperandTypes(Instruction instruction)
    {
        switch (instruction.Operand)
        {
            case TypeReference t:
                foreach (var x in Expand(t)) { yield return x; }
                break;
            case MethodReference m:
                foreach (var x in Expand(m.DeclaringType)) { yield return x; }
                foreach (var x in Expand(m.ReturnType)) { yield return x; }
                foreach (var p in m.Parameters)
                {
                    foreach (var x in Expand(p.ParameterType)) { yield return x; }
                }

                if (m is GenericInstanceMethod g)
                {
                    foreach (var arg in g.GenericArguments)
                    {
                        foreach (var x in Expand(arg)) { yield return x; }
                    }
                }

                break;
            case FieldReference f:
                foreach (var x in Expand(f.DeclaringType)) { yield return x; }
                foreach (var x in Expand(f.FieldType)) { yield return x; }
                break;
        }
    }

    /// <summary>The type itself and every type inside it: element types of arrays, pointers and refs, and generic arguments, recursively.</summary>
    private static IEnumerable<TypeReference> Expand(TypeReference? type)
    {
        if (type is null || type.IsGenericParameter)
        {
            yield break;
        }

        yield return type;
        switch (type)
        {
            case GenericInstanceType g:
                foreach (var arg in g.GenericArguments)
                {
                    foreach (var x in Expand(arg)) { yield return x; }
                }

                break;
            case TypeSpecification spec:
                foreach (var x in Expand(spec.ElementType)) { yield return x; }
                break;
        }
    }
}

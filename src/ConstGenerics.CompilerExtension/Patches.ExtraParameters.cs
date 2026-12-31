using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Reflection.Metadata;
using System.Runtime.CompilerServices;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Symbols;
using Microsoft.CodeAnalysis.CSharp.Symbols.Metadata.PE;
using PEGenericType = Microsoft.CodeAnalysis.CSharp.Symbols.Metadata.PE.PENamedTypeSymbol.PENamedTypeSymbolGeneric;

namespace ConstGenerics;

// Compiled libraries: class Longer<N, X> : Row<X> is class Longer<int N> : Row<N + 1> again. See ExtraParameters.
internal static partial class Patches
{
    /// <summary>Whether a library uses const generics, so that it can have extra parameters.</summary>
    private static readonly ConditionalWeakTable<PEModuleSymbol, StrongBox<bool>> UsesConstGenerics = new();

    /// <summary>How many type parameters a type has.</summary>
    private static void CountTypeParameters(PEModuleSymbol moduleSymbol, TypeDefinitionHandle handle, GenericParameterHandleCollection genericParameterHandles, ref ushort arity)
    {
        if (arity == 0 || !CanHaveExtraParameters(moduleSymbol))
        {
            return;
        }

        MetadataReader reader = moduleSymbol.Module.MetadataReader;
        TypeDefinitionHandle outer = reader.GetTypeDefinition(handle).GetDeclaringType();
        int extra = CompiledParameters.Count(reader, genericParameterHandles, outer.IsNil ? 0 : reader.GetTypeDefinition(outer).GetGenericParameters().Count);
        if (extra > 0)
        {
            arity -= (ushort)extra;
            Calculations.Exist = true;
        }
    }

    /// <summary>
    /// C# would take the last ones, but these are the extra ones. It would do so in <c>TypeParameters</c>, which is so small that an editor
    /// can have copies of it (<see cref="InlinedCopies"/>). So they're here before anyone asks.
    /// </summary>
    private static void LoadTypeParameters(PENamedTypeSymbol __result)
    {
        if (CompiledParameters.CountIn(__result) is > 0 and int extra)
        {
            var type = (PEGenericType)__result;
            int first = type.MetadataArity - extra - type.Arity;
            ImmutableInterlocked.InterlockedInitialize(
                ref type._lazyTypeParameters,
                [.. type._genericParameterHandles.Skip(first).Take(type.Arity).Select((handle, i) => (TypeParameterSymbol)new PETypeParameterSymbol(type.ContainingPEModule, type, (ushort)i, handle))]);
        }
    }

    /// <summary>C# compares all type parameters of a type with those of the types around it. There can be extra ones between them.</summary>
    private static bool AcceptTypeParameters(PEGenericType __instance, ref bool __result)
    {
        for (var type = __instance.ContainingSymbol as PENamedTypeSymbol; type is not null; type = type.ContainingSymbol as PENamedTypeSymbol)
        {
            if (CompiledParameters.CountIn(type) > 0)
            {
                __result = true;
                return false;
            }
        }

        return true;
    }

    private static void LoadMethodParameters(PEMethodSymbol __instance, ref ImmutableArray<TypeParameterSymbol> __result)
    {
        var module = (PEModuleSymbol)__instance.ContainingModule;
        if (__result.IsEmpty || !CanHaveExtraParameters(module))
        {
            return;
        }

        int extra = CompiledParameters.Count(module.Module.MetadataReader, module.Module.GetGenericParametersForMethodOrThrow(__instance.Handle));
        if (extra > 0)
        {
            __result = [.. __result.Take(__result.Length - extra)];
            Calculations.Exist = true;
        }
    }

    /// <summary>C# reads the number of type parameters from the signature, where the extra ones count too.</summary>
    private static void CountMethodParameters(PEMethodSymbol __instance, ref int __result)
    {
        if (__result > 0 && CanHaveExtraParameters((PEModuleSymbol)__instance.ContainingModule))
        {
            __result = __instance.TypeParameters.Length;
        }
    }

    /// <summary>The type at a place in all type parameters of a type and those around it. For an extra one, that's the calculation.</summary>
    private static bool FindTypeParameter(MetadataDecoder __instance, int position, ref TypeSymbol __result)
    {
        for (PENamedTypeSymbol? type = __instance._typeContextOpt; type is not null; type = type.ContainingSymbol as PENamedTypeSymbol)
        {
            int extra = CompiledParameters.CountIn(type), own = position - (type.MetadataArity - extra - type.Arity);
            if (extra > 0 && own >= 0 && position < type.MetadataArity)
            {
                __result = own < type.Arity ? type.TypeParameters[own] : ExtraParameters.Find(type)[own - type.Arity].Calculation;
                return false;
            }
        }

        return true;
    }

    private static bool FindMethodParameter(MetadataDecoder __instance, int position, ref TypeSymbol __result)
    {
        if (__instance._methodContextOpt is not { } method || position < method.TypeParameters.Length || ExtraParameters.Find(method) is var extra && position - method.Arity >= extra.Length)
        {
            return true;
        }

        __result = extra[position - method.Arity].Calculation;
        return false;
    }

    /// <summary>The <c>Longer&lt;5, 6></c> of another type is <c>Longer&lt;5></c>.</summary>
    private static void LeaveOutExtraArguments(TypeSymbol genericTypeDef, ref ImmutableArray<KeyValuePair<TypeSymbol, ImmutableArray<ModifierInfo<TypeSymbol>>>> arguments, ref ImmutableArray<bool> refersToNoPiaLocalType, out ImmutableArray<TypeSymbol> __state)
    {
        __state = default;
        if (genericTypeDef is not PENamedTypeSymbol definition || !HasExtra(definition))
        {
            return;
        }

        // For each type around it, its own parameters come first and then its extra ones.
        var types = new Stack<PENamedTypeSymbol>();
        for (PENamedTypeSymbol? type = definition; type is not null; type = type.ContainingSymbol as PENamedTypeSymbol)
        {
            types.Push(type);
        }

        var places = new List<int>();
        int next = 0;
        foreach (PENamedTypeSymbol type in types)
        {
            places.AddRange(Enumerable.Range(next, type.Arity));
            next += type.Arity + CompiledParameters.CountIn(type);
        }

        if (next == arguments.Length)
        {
            ImmutableArray<KeyValuePair<TypeSymbol, ImmutableArray<ModifierInfo<TypeSymbol>>>> all = arguments;
            ImmutableArray<bool> refers = refersToNoPiaLocalType;
            arguments = [.. places.Select(place => all[place])];
            refersToNoPiaLocalType = [.. places.Select(place => refers[place])];
            __state = [.. all.Skip(next - CompiledParameters.CountIn(definition)).Select(argument => argument.Key)];
        }

        static bool HasExtra(PENamedTypeSymbol? type) => type is not null && (CompiledParameters.CountIn(type) > 0 || HasExtra(type.ContainingSymbol as PENamedTypeSymbol));
    }

    /// <summary>For <c>class Five : IMake&lt;5></c>, the modifier in a signature has <c>5 + 1</c>. A method that overrides this one needs the same.</summary>
    private static void KeepExtraArguments(ref TypeSymbol __result, ImmutableArray<TypeSymbol> __state)
    {
        if (!__state.IsDefaultOrEmpty && __state.All(Calculations.IsCalculation) && __result is NamedTypeSymbol type
            && !ExtraParameters.FindArguments(type).SequenceEqual(__state, static (left, right) => TypeSymbol.Equals(left, right, TypeCompareKind.AllIgnoreOptions)))
        {
            __result = ExtraParameters.Mark(type, __state);
        }
    }

    private static bool CanHaveExtraParameters(PEModuleSymbol module) =>
        UsesConstGenerics.GetValue(module, static m => new StrongBox<bool>(m.Module.ReferencedAssemblies.Any(static assembly => assembly.Name == Names.Namespace))).Value;
}

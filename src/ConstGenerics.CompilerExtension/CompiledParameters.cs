using System.Collections.Immutable;
using System.Linq;
using System.Reflection.Metadata;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Symbols;
using Microsoft.CodeAnalysis.CSharp.Symbols.Metadata.PE;
using PEGenericType = Microsoft.CodeAnalysis.CSharp.Symbols.Metadata.PE.PENamedTypeSymbol.PENamedTypeSymbolGeneric;

namespace ConstGenerics;

/// <summary>
/// The extra parameters in a compiled library. Their names are such as <c>&lt;N + 1></c>, and their constraint <c>IConst&lt;int></c> has the
/// calculation in a modifier.
/// </summary>
internal static class CompiledParameters
{
    private const int MaxNameLength = 200;

    public static string MakeName(string calculation) => $"<{(calculation.Length > MaxNameLength ? calculation.Substring(0, MaxNameLength) + "…" : calculation)}>";

    /// <summary>How many a compiled type has. The other type parameters are before them.</summary>
    public static int CountIn(PENamedTypeSymbol type) =>
        type is PEGenericType generic ? generic.MetadataArity - generic.Arity - ((generic.ContainingSymbol as PENamedTypeSymbol)?.MetadataArity ?? 0) : 0;

    /// <summary>How many of the type parameters are extra ones.</summary>
    /// <param name="inherited">How many are those of the type around it.</param>
    public static int Count(MetadataReader reader, GenericParameterHandleCollection parameters, int inherited = 0)
    {
        int count = 0;
        while (count < parameters.Count - inherited && IsExtra(parameters[parameters.Count - 1 - count]))
        {
            count++;
        }

        return count;

        bool IsExtra(GenericParameterHandle handle)
        {
            StringHandle name = reader.GetGenericParameter(handle).Name;
            return reader.StringComparer.StartsWith(name, "<") && reader.GetString(name).EndsWith(">", System.StringComparison.Ordinal);
        }
    }

    public static bool Exist(Symbol symbol) => symbol switch
    {
        PENamedTypeSymbol type => CountIn(type) > 0,
        PEMethodSymbol { Arity: > 0 } method => GetHandles(method).Count > method.Arity,
        _ => false,
    };

    public static ImmutableArray<ExtraParameter> Read(Symbol symbol)
    {
        var module = (PEModuleSymbol)symbol.ContainingModule;
        MetadataReader reader = module.Module.MetadataReader;
        (GenericParameterHandleCollection handles, int arity, MetadataDecoder decoder) = symbol is PEMethodSymbol method
            ? (GetHandles(method), method.Arity, new MetadataDecoder(module, method))
            : (((PEGenericType)symbol)._genericParameterHandles, ((PEGenericType)symbol).Arity, new MetadataDecoder(module, (PENamedTypeSymbol)symbol));
        int count = symbol is PENamedTypeSymbol type ? CountIn(type) : handles.Count - arity;
        var result = ImmutableArray.CreateBuilder<ExtraParameter>(count);
        foreach (GenericParameterHandle handle in handles.Skip(handles.Count - count))
        {
            foreach (GenericParameterConstraintHandle constraint in reader.GetGenericParameter(handle).GetConstraints())
            {
                decoder.DecodeGenericParameterConstraint(reader.GetGenericParameterConstraint(constraint).Type, out ImmutableArray<ModifierInfo<TypeSymbol>> modifiers);
                if (!modifiers.IsDefaultOrEmpty && Signatures.Read(modifiers[0].Modifier) is { } real)
                {
                    TypeSymbol calculation = Signatures.Simplify(real);
                    result.Add(new ExtraParameter(symbol, arity + result.Count, Calculations.Read(calculation, Calculations.TypeOf(calculation))!.Key, calculation, Kept.Keep(real)));
                }
            }
        }

        return result.ToImmutable();
    }

    private static GenericParameterHandleCollection GetHandles(PEMethodSymbol method) => ((PEModuleSymbol)method.ContainingModule).Module.GetGenericParametersForMethodOrThrow(method.Handle);
}

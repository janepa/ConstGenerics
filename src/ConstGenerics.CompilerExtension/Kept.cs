using System;
using System.Collections.Immutable;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Symbols;

namespace ConstGenerics;

/// <summary>
/// The types in the modifiers of compiled signatures. .NET compares these between a method and the one that overrides it, but it can't
/// calculate. So for <c>5 + 1</c>, they have the calculation and not <c>6</c>, and they have no <see cref="ExtraParameter"/>.
/// </summary>
internal static class Kept
{
    /// <summary>The same type, but all that is calculated in it is written as a calculation.</summary>
    public static TypeSymbol Keep(TypeSymbol type)
    {
        if (!Calculations.Any(type, static part => Calculations.IsCalculation(part) || HasCalculatedArguments(part)))
        {
            return type;
        }

        return Change(type, static result =>
        {
            if (Calculations.IsCalculation(result))
            {
                ImmutableArray<TypeWithAnnotations> arguments = result.TypeArgumentsWithAnnotationsNoUseSiteDiagnostics;
                CustomModifier marker = CSharpCustomModifier.CreateOptional(Constants.Find(result.ContainingAssembly, "End"));
                return result.ConstructedFrom.Construct(arguments.SetItem(0, arguments[0].WithTypeAndModifiers(arguments[0].Type, [marker])), unbound: false);
            }

            return HasCalculatedArguments(result) ? ExtraParameters.Mark(result, ExtraParameters.FindArguments(result).Select(Keep)) : result;
        });
    }

    /// <summary>The type for C#, from one that has been kept.</summary>
    public static TypeSymbol Restore(TypeSymbol type) => !Calculations.Any(type, static part => part is NamedTypeSymbol named && ExtraParameters.IsMarked(named)) ? type : Change(type, static result =>
        ExtraParameters.IsMarked(result) ? result.ConstructedFrom.Construct([.. result.TypeArgumentsWithAnnotationsNoUseSiteDiagnostics.Select(argument => argument.WithTypeAndModifiers(argument.Type, ImmutableArray<CustomModifier>.Empty))], unbound: false) : result);

    /// <summary>Whether a calculation is from <see cref="Keep"/>. These have a modifier at the first type argument.</summary>
    public static bool Is(TypeSymbol type) =>
        Calculations.IsCalculation(type) && !((NamedTypeSymbol)type).TypeArgumentsWithAnnotationsNoUseSiteDiagnostics[0].CustomModifiers.IsDefaultOrEmpty;

    private static bool HasCalculatedArguments(TypeSymbol type) =>
        type is NamedTypeSymbol { IsUnboundGenericType: false } named && ExtraParameters.FindArguments(named).Any(Calculations.IsCalculation);

    /// <summary>Changes the types in a type, and then itself.</summary>
    private static TypeSymbol Change(TypeSymbol type, Func<NamedTypeSymbol, NamedTypeSymbol> change)
    {
        switch (type)
        {
            case ArrayTypeSymbol array:
                return array.WithElementType(ChangeArgument(array.ElementTypeWithAnnotations));
            case PointerTypeSymbol pointer:
                return new PointerTypeSymbol(ChangeArgument(pointer.PointedAtTypeWithAnnotations));
            case NamedTypeSymbol { IsUnboundGenericType: false } named:
                NamedTypeSymbol result = named.ContainingType is { } outer && Change(outer, change) is NamedTypeSymbol other && !ReferenceEquals(other, outer) ? named.OriginalDefinition.AsMember(other) : named.ConstructedFrom;
                if (named.Arity > 0)
                {
                    result = result.Construct([.. named.TypeArgumentsWithAnnotationsNoUseSiteDiagnostics.Select(ChangeArgument)], unbound: false);
                }

                return change(result);
            default:
                return type;
        }

        TypeWithAnnotations ChangeArgument(TypeWithAnnotations argument) => argument.WithTypeAndModifiers(Change(argument.Type, change), argument.CustomModifiers);
    }
}

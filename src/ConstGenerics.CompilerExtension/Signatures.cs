using System;
using System.Collections.Immutable;
using System.Linq;
using System.Runtime.CompilerServices;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Emit;
using Microsoft.CodeAnalysis.CSharp.Symbols;
using Microsoft.CodeAnalysis.CSharp.Symbols.Metadata.PE;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Emit;

namespace ConstGenerics;

/// <summary>
/// What is in the compiled signature of <c>Matrix&lt;Rows + 1&gt; AddRow()</c>: <c>object</c>, with the real type in a modifier,
/// <c>Calculated&lt;Matrix&lt;Binary&lt;…&gt;&gt;&gt;</c>. All that .NET does with modifiers is to compare them, so both sides must have the same one.
/// </summary>
internal static class Signatures
{
    /// <summary>While this is set, <c>5 + 1</c> stays a calculation.</summary>
    [ThreadStatic]
    private static bool s_keepsCalculations;

    /// <summary>For parameters, return values and fields of a compiled library: the type in its modifier.</summary>
    private static readonly ConditionalWeakTable<Symbol, TypeSymbol> FromMetadata = new();

    public static bool KeepsCalculations => s_keepsCalculations;

    /// <summary>The type in the modifier for a return value, or null if there is none.</summary>
    public static TypeSymbol? FindForReturn(MethodSymbol method) => Find(method, -1);

    public static TypeSymbol? FindForParameter(ParameterSymbol parameter) => parameter.ContainingSymbol switch
    {
        MethodSymbol method => Find(method, parameter.Ordinal),
        PropertySymbol property => Find(property.GetMethod ?? property.SetMethod, parameter.Ordinal),
        _ => null,
    };

    public static TypeSymbol? FindForProperty(PropertySymbol property) =>
        property.GetMethod is { } get ? FindForReturn(get)
        : property.SetMethod is { } set ? Find(set, set.ParameterCount - 1)
        : null;

    /// <summary>Also for a <c>const</c> such as <c>N + 1</c>, whose value isn't known.</summary>
    public static TypeSymbol? FindForField(FieldSymbol field)
    {
        field = field.OriginalDefinition;
        return FromMetadata.TryGetValue(field, out TypeSymbol? found) ? found
            : field.IsConst ? Patches.FindUnknownConstant(field)
            : Calculations.IsIn(field.Type) ? field.Type
            : null;
    }

    /// <summary>Whether an argument or a result has to be converted from or to <c>object</c>.</summary>
    public static bool IsBoxed(TypeSymbol? inModifier, RefKind refKind) => inModifier is not null && refKind == RefKind.None && !inModifier.IsReferenceType;

    /// <summary><c>object</c> with the real type in a modifier.</summary>
    /// <param name="isRequired">A compiler that doesn't know this modifier must not use it at all.</param>
    public static Microsoft.Cci.ITypeReference Write(EmitContext context, TypeSymbol real, Microsoft.Cci.ITypeReference? instead = null, bool isRequired = false)
    {
        var module = (PEModuleBuilder)context.Module;
        CSharpCompilation compilation = module.Compilation;
        NamedTypeSymbol marker = Constants.Make(Constants.FindLibrary(compilation)!, "Calculated", real);
        CustomModifier modifier = isRequired ? CSharpCustomModifier.CreateRequired(marker) : CSharpCustomModifier.CreateOptional(marker);
        return new Microsoft.Cci.ModifiedTypeReference(
            instead ?? module.Translate(compilation.GetSpecialType(SpecialType.System_Object), (CSharpSyntaxNode?)context.SyntaxNode, context.Diagnostics),
            [modifier]);
    }

    /// <summary>The type in such a modifier.</summary>
    public static TypeSymbol? Read(TypeSymbol? modifier) =>
        modifier is NamedTypeSymbol { Name: "Calculated", Arity: 1 } marker && Constants.IsInLibrary(marker) ? Calculations.Arguments(marker)[0] : null;

    public static TypeSymbol? Read(ImmutableArray<CustomModifier> modifiers) =>
        modifiers.IsDefaultOrEmpty ? null : modifiers.Select(modifier => Read(((CSharpCustomModifier)modifier).ModifierSymbol)).FirstOrDefault(type => type is not null);

    /// <summary>Remembers what a modifier says.</summary>
    /// <returns>The type for C#.</returns>
    public static TypeSymbol Add(Symbol symbol, TypeSymbol real)
    {
        FromMetadata.GetValue(symbol, _ => real);
        return Simplify(real);
    }

    /// <summary>A compiled <c>class Six : IGrow&lt;5&gt;</c> has <c>5 + 1</c> there.</summary>
    public static TypeSymbol Simplify(TypeSymbol type)
    {
        Calculations.Exist = true;
        return Kept.Restore(TypeMap.Empty.SubstituteType(type).Type);
    }

    private static TypeSymbol? Find(MethodSymbol? method, int parameter)
    {
        if (method is null || !Calculations.Exist)
        {
            return null;
        }

        method = method.OriginalDefinition;
        if (method is PEMethodSymbol compiled)
        {
            return FromMetadata.TryGetValue(parameter < 0 ? compiled.ReturnTypeParameter : compiled.Parameters[parameter], out TypeSymbol? found) ? found : null;
        }

        // It has to be the same as in the method that it overrides. For 'class Six : Shape<5>', that says 5 + 1.
        MethodSymbol? overridden = method.ExplicitInterfaceImplementations.FirstOrDefault() ?? (method.IsOverride ? method.OverriddenMethod : null);
        if (overridden is not null)
        {
            return Find(overridden, parameter) is { } original ? Replace(original, overridden, method) : null;
        }

        TypeSymbol type = parameter < 0 ? method.ReturnType : method.Parameters[parameter].Type;
        return Calculations.IsIn(type) ? type : null;
    }

    /// <summary>Whether .NET sees the same signature in both, so that one implements the other without help.</summary>
    public static bool AreSame(MethodSymbol implementation, MethodSymbol interfaceMethod)
    {
        for (int i = -1; i < interfaceMethod.ParameterCount; i++)
        {
            TypeSymbol? expected = Find(interfaceMethod, i) is { } original ? Replace(original, interfaceMethod, implementation.OriginalDefinition) : null;
            TypeSymbol? actual = Find(implementation, i) is { } own ? Replace(own, implementation, implementation.OriginalDefinition) : null;
            if (!(expected is null ? actual is null : actual is not null && TypeSymbol.Equals(expected, actual, TypeCompareKind.AllIgnoreOptions & ~TypeCompareKind.IgnoreCustomModifiersAndArraySizesAndLowerBounds)))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>The same type for the type arguments with which <paramref name="user"/> sees that method.</summary>
    public static TypeSymbol Replace(TypeSymbol type, MethodSymbol method, MethodSymbol user)
    {
        s_keepsCalculations = true;
        try
        {
            type = Kept.Keep(type);
            if (method.ContainingType.TypeSubstitution is { } map)
            {
                type = map.SubstituteType(type).Type;
            }

            if (method.Arity > 0 && method.Arity == user.Arity)
            {
                type = new TypeMap(method.OriginalDefinition.TypeParameters, user.TypeParameters).SubstituteType(type).Type;
            }

            return type;
        }
        finally
        {
            s_keepsCalculations = false;
        }
    }
}

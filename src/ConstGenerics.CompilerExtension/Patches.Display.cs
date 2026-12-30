using System;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Symbols;

namespace ConstGenerics;

// How types look in tooltips, messages, the debugger and so on: as they're written, without the types that stand for constants.
internal static partial class Patches
{
    /// <summary>The type or method whose type arguments are being shown.</summary>
    [ThreadStatic]
    private static ISymbol? s_shownOwner;

    /// <summary>Shows the <c>256</c> of <c>Buffer&lt;byte, 256&gt;</c>.</summary>
    private static bool DisplayConstant(SymbolDisplayVisitor __instance, INamedTypeSymbol symbol)
    {
        try
        {
            if (symbol.ContainingNamespace?.Name != Names.Namespace
                || symbol is not Microsoft.CodeAnalysis.CSharp.Symbols.PublicModel.Symbol { UnderlyingSymbol: TypeSymbol type }
                || Constants.Display(type) is not var (kind, text))
            {
                return true;
            }

            __instance.Builder.Add(new SymbolDisplayPart(kind, null, text));
            return false;
        }
        catch (Exception e) when (CompilerExtension.IsSwallowed(e))
        {
            return true;
        }
    }

    // ---- class Buffer<T, int Size>, where C# would show: class Buffer<T, Size> where Size : struct, IConst<int>

    private static void BeforeTypeArguments(ISymbol owner, out ISymbol? __state) => (__state, s_shownOwner) = (s_shownOwner, owner);

    private static void AfterTypeArguments(ISymbol? __state) => s_shownOwner = __state;

    /// <summary>The <c>int</c> goes where C# shows <c>in</c> or <c>out</c>. Not in <c>Buffer&lt;T, Size&gt;</c> as the type of something.</summary>
    private static void DisplayParameterType(SymbolDisplayVisitor __instance, ITypeParameterSymbol symbol)
    {
        try
        {
            // Texts without constraints, such as error messages, only have the name. The compiler may need them before it knows the constraints.
            if (Microsoft.CodeAnalysis.SymbolEqualityComparer.Default.Equals(symbol.ContainingSymbol, s_shownOwner)
                && __instance.Format.GenericsOptions.HasFlag(SymbolDisplayGenericsOptions.IncludeTypeConstraints)
                && FindShownType(symbol) is { } type)
            {
                __instance.Builder.AddRange(SymbolDisplay.ToDisplayParts(type, SymbolDisplayFormat.MinimallyQualifiedFormat));
                __instance.Builder.Add(new SymbolDisplayPart(SymbolDisplayPartKind.Space, null, " "));
            }
        }
        catch (Exception e) when (CompilerExtension.IsSwallowed(e))
        {
        }
    }

    /// <summary>The name of a constant is coloured as one, also in tooltips.</summary>
    private static void DisplayParameterName(SymbolDisplayVisitor __instance, ITypeParameterSymbol symbol)
    {
        try
        {
            int last = __instance.Builder.Count - 1;
            if (last >= 0 && __instance.Builder[last].Kind == SymbolDisplayPartKind.TypeParameterName
                && __instance.Format.GenericsOptions.HasFlag(SymbolDisplayGenericsOptions.IncludeTypeConstraints)
                && FindShownType(symbol) is not null)
            {
                __instance.Builder[last] = new SymbolDisplayPart(SymbolDisplayPartKind.ConstantName, symbol, __instance.Builder[last].ToString());
            }
        }
        catch (Exception e) when (CompilerExtension.IsSwallowed(e))
        {
        }
    }

    private static void HideConstraint(ITypeParameterSymbol typeParam, ref bool __result)
    {
        try
        {
            __result = __result && FindShownType(typeParam) is null;
        }
        catch (Exception e) when (CompilerExtension.IsSwallowed(e))
        {
        }
    }

    private static ISymbol? FindShownType(ITypeParameterSymbol parameter) =>
        parameter is Microsoft.CodeAnalysis.CSharp.Symbols.PublicModel.Symbol { UnderlyingSymbol: TypeParameterSymbol symbol } && FindConstraint(symbol) is { } type
            ? type.GetPublicSymbol()
            : null;
}

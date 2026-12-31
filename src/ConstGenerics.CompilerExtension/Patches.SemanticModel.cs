using System;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace ConstGenerics;

// What editors find out about Buffer<byte, Max> and Buffer<byte, 2 * Max>. To the compiler, both arguments are types. But for
// Rename, Find All References, Go to Definition and colours, 'Max' has to be the constant that it names.
internal static partial class Patches
{
    private static void FindSymbol(CSharpSemanticModel __instance, ExpressionSyntax expression, ref SymbolInfo __result)
    {
        try
        {
            if (!IsEnabled(expression.SyntaxTree.Options))
            {
                return;
            }

            if (expression is IdentifierNameSyntax { Identifier: var name } && IsLiteral(name.Kind()))
            {
                __result = SymbolInfo.None; // like any other literal
            }
            else if (IsConstant(__result.Symbol) ? expression is NameSyntax : IsUnknown(expression, __result))
            {
                __result = __instance.GetSpeculativeSymbolInfo(expression.SpanStart, WithoutContext(expression), SpeculativeBindingOption.BindAsExpression);
            }
        }
        catch (Exception e) when (CompilerExtension.IsSwallowed(e))
        {
        }

        static bool IsUnknown(ExpressionSyntax expression, SymbolInfo result) => result.Symbol is null && result.CandidateSymbols.IsEmpty && IsInConstant(expression);
    }

    private static void FindType(CSharpSemanticModel __instance, ExpressionSyntax expression, ref TypeInfo __result)
    {
        try
        {
            if (IsEnabled(expression.SyntaxTree.Options) && (IsConstant(__result.Type) ? expression is NameSyntax : __result.Type is null && IsInConstant(expression)))
            {
                __result = __instance.GetSpeculativeTypeInfo(expression.SpanStart, WithoutContext(expression), SpeculativeBindingOption.BindAsExpression);
            }
        }
        catch (Exception e) when (CompilerExtension.IsSwallowed(e))
        {
        }
    }

    /// <summary>In <c>class A&lt;Color Tint&gt;</c>, the node of the parameter stands for the type <c>Color</c>, which has none of its own.</summary>
    private static void FindSymbolOfParameter(CSharpSemanticModel __instance, SyntaxNode node, ref SymbolInfo __result)
    {
        if (FindTypeOfConstant(__instance, node) is { } type)
        {
            __result = new SymbolInfo(type);
        }
    }

    private static void FindTypeOfParameter(CSharpSemanticModel __instance, SyntaxNode node, ref TypeInfo __result)
    {
        if (FindTypeOfConstant(__instance, node) is ITypeSymbol type)
        {
            __result = new TypeInfo(type, type, default, default);
        }
    }

    private static ISymbol? FindTypeOfConstant(CSharpSemanticModel model, SyntaxNode node)
    {
        try
        {
            return node is TypeParameterSyntax parameter && IsConstant(parameter) && model.GetDeclaredSymbol(parameter) is ITypeParameterSymbol symbol
                ? FindShownType(symbol)
                : null;
        }
        catch (Exception e) when (CompilerExtension.IsSwallowed(e))
        {
            return null;
        }
    }

    private static bool IsConstant(ISymbol? symbol) =>
        symbol is Microsoft.CodeAnalysis.CSharp.Symbols.PublicModel.Symbol { UnderlyingSymbol: Microsoft.CodeAnalysis.CSharp.Symbols.TypeSymbol type } && Constants.IsConstant(type);

    /// <summary>Whether this is in an expression such as <c>2 * Max</c> between the <c>&lt;&gt;</c>.</summary>
    /// <remarks>The compiler only knows those in the body of a method, not in the type of a field or a parameter.</remarks>
    private static bool IsInConstant(ExpressionSyntax expression)
    {
        for (SyntaxNode? node = expression; node is ExpressionSyntax or ArgumentSyntax or ArgumentListSyntax; node = node.Parent)
        {
            if (node.Parent is ArrayRankSpecifierSyntax { Parent: ArrayTypeSyntax array } && FindExpression(array) == node)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>The same expression in no file. For the <c>Max</c> of <c>Limits.Max</c>, that is all of it.</summary>
    private static ExpressionSyntax WithoutContext(ExpressionSyntax expression)
    {
        while (expression.Parent is MemberAccessExpressionSyntax access && access.Name == expression || expression.Parent is QualifiedNameSyntax qualified && qualified.Right == expression)
        {
            expression = (ExpressionSyntax)expression.Parent;
        }

        return ParseAgain(expression);
    }
}

using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Internal = Microsoft.CodeAnalysis.CSharp.Syntax.InternalSyntax;

namespace ConstGenerics;

internal static partial class Patches
{
    private static IEnumerable<Patch> EditorPatches()
    {
        // Editors create nodes anew when they format or complete code. SyntaxFactory would refuse ours.
        yield return new(typeof(SyntaxFactory), nameof(SyntaxFactory.TypeParameter), prefix: nameof(CreateParameter), overload: m => m.GetParameters().Length == 3);
        yield return new(typeof(SyntaxFactory), nameof(SyntaxFactory.IdentifierName), prefix: nameof(CreateIdentifierName), overload: m => m.GetParameters()[0].ParameterType == typeof(SyntaxToken));

        // Patches.SemanticModel.cs
        yield return new(typeof(CSharpSemanticModel), nameof(CSharpSemanticModel.GetSymbolInfo), postfix: nameof(FindSymbol), overload: IsForExpressions);
        yield return new(typeof(CSharpSemanticModel), nameof(CSharpSemanticModel.GetTypeInfo), postfix: nameof(FindType), overload: IsForExpressions);
        yield return new(typeof(CSharpSemanticModel), nameof(CSharpSemanticModel.GetSymbolInfoFromNode), postfix: nameof(FindSymbolOfParameter));
        yield return new(typeof(CSharpSemanticModel), nameof(CSharpSemanticModel.GetTypeInfoFromNode), postfix: nameof(FindTypeOfParameter));
        static bool IsForExpressions(MethodInfo method) => method.GetParameters()[0].ParameterType == typeof(ExpressionSyntax);

        // Only editors have this assembly.
        foreach (Assembly assembly in AppDomain.CurrentDomain.GetAssemblies().Where(a => a.GetName().Name == "Microsoft.CodeAnalysis.CSharp.Workspaces"))
        {
            yield return new(Find("Microsoft.CodeAnalysis.CSharp.LanguageService.CSharpSyntaxFacts"), "TryGetBindableParent", postfix: nameof(SkipNameOfParameter));

            // Colours
            Type names = Find("Microsoft.CodeAnalysis.CSharp.Classification.Classifiers.NameSyntaxClassifier");
            yield return new(names, "AddClassifications", prefix: nameof(SkipLiteral));
            yield return new(names, "TryClassifySymbol", postfix: nameof(ColourUse), overload: m => m.GetParameters()[1].ParameterType == typeof(ISymbol));
            yield return new(Find("Microsoft.CodeAnalysis.CSharp.Classification.ClassificationHelpers"), "GetClassification", postfix: nameof(ColourDeclaration));

            Type Find(string name) => assembly.GetType(name) ?? throw new MissingMethodException($"it has no type '{name}'");
        }
    }

    // ---- Colours. The names are those of ClassificationTypeNames, which only editors have.

    private const string ConstantName = "constant name", TypeParameterName = "type parameter name", EnumName = "enum name";

    /// <summary>A literal has its own colour, not that of a type.</summary>
    private static bool SkipLiteral(object[] __args) => !__args.Any(static a => a is IdentifierNameSyntax { Identifier: var token } && IsLiteral(token.Kind()));

    /// <summary>In <c>class Setting&lt;T, T Value&gt;</c>, <c>Value</c> is a constant, and the second <c>T</c> is the type parameter before it.</summary>
    private static void ColourDeclaration(SyntaxToken token, ref string? __result)
    {
        if (token.Parent is not TypeParameterSyntax parameter || !IsConstant(parameter))
        {
            return;
        }

        if (token == parameter.Identifier)
        {
            __result = ConstantName;
        }
        else if (token.IsKind(SyntaxKind.IdentifierToken))
        {
            // Apart from keywords such as 'int', the type of a constant is a type parameter or an enum.
            bool isParameter = parameter.Ancestors().SelectMany(static node => node.ChildNodes().OfType<TypeParameterListSyntax>())
                .SelectMany(static list => list.Parameters).Any(p => p.Identifier.ValueText == token.ValueText);
            __result = isParameter ? TypeParameterName : EnumName;
        }
    }

    /// <summary>The <c>Value</c> in <c>return Value;</c>.</summary>
    /// <param name="__args">The name, its symbol, and the result: a ClassifiedSpan.</param>
    private static void ColourUse(object?[] __args, bool __result)
    {
        try
        {
            if (__result && __args[0] is SimpleNameSyntax name && __args[1] is ITypeParameterSymbol symbol && FindShownType(symbol) is not null)
            {
                __args[2] = Activator.CreateInstance(__args[2]!.GetType(), ConstantName, name.Identifier.Span);
            }
        }
        catch (Exception e) when (CompilerExtension.IsSwallowed(e))
        {
        }
    }

    // ---- Symbols

    /// <summary>
    /// Editors look up the node around a word. In <c>class A&lt;Color Tint&gt;</c> it's the same for both words, and
    /// <see cref="FindSymbolOfParameter"/> finds <c>Color</c>. <c>Tint</c> is a declaration, which they look up in another way,
    /// so it gets the node of the list, which has no symbol.
    /// </summary>
    private static void SkipNameOfParameter(SyntaxToken token, ref SyntaxNode? __result)
    {
        if (__result is TypeParameterSyntax parameter && IsConstant(parameter) && token == parameter.Identifier)
        {
            __result = parameter.Parent;
        }
    }

    // ---- Nodes

    private static bool CreateParameter(SyntaxList<AttributeListSyntax> attributeLists, SyntaxToken varianceKeyword, SyntaxToken identifier, ref TypeParameterSyntax __result)
    {
        if (varianceKeyword.Kind() is SyntaxKind.None or SyntaxKind.InKeyword or SyntaxKind.OutKeyword)
        {
            return true;
        }

        __result = (TypeParameterSyntax)new Internal.TypeParameterSyntax(
            SyntaxKind.TypeParameter, attributeLists.Node?.Green, (Internal.SyntaxToken)varianceKeyword.Node!, (Internal.SyntaxToken)identifier.Node!).CreateRed();
        return false;
    }

    private static bool CreateIdentifierName(SyntaxToken identifier, ref IdentifierNameSyntax __result)
    {
        if (!IsLiteral(identifier.Kind()))
        {
            return true;
        }

        __result = (IdentifierNameSyntax)new Internal.IdentifierNameSyntax(SyntaxKind.IdentifierName, (Internal.SyntaxToken)identifier.Node!).CreateRed();
        return false;
    }
}

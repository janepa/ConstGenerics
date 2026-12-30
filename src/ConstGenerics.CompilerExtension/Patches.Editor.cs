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
        static bool IsForExpressions(MethodInfo method) => method.GetParameters()[0].ParameterType == typeof(ExpressionSyntax);

        // Only editors have this assembly.
        const string Classifier = "Microsoft.CodeAnalysis.CSharp.Classification.Classifiers.NameSyntaxClassifier";
        foreach (Assembly assembly in AppDomain.CurrentDomain.GetAssemblies().Where(a => a.GetName().Name == "Microsoft.CodeAnalysis.CSharp.Workspaces"))
        {
            Type type = assembly.GetType(Classifier) ?? throw new MissingMethodException($"it has no type '{Classifier}'");
            foreach (MethodInfo method in type.GetMethods(All).Where(m => m.Name == "AddClassifications"))
            {
                yield return new(type, method.Name, prefix: nameof(Classify), overload: m => m == method);
            }
        }
    }

    /// <summary>A literal has its own colour, not that of a type.</summary>
    private static bool Classify(object[] __args) => !__args.Any(static a => a is IdentifierNameSyntax { Identifier: var token } && IsLiteral(token.Kind()));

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

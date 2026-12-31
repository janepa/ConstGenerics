using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Symbols;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Roslyn.Utilities;
using Binder = Microsoft.CodeAnalysis.CSharp.Binder;
using BoundType = Microsoft.CodeAnalysis.CSharp.Binder.NamespaceOrTypeOrAliasSymbolWithAnnotations;
using SyntaxFactory = Microsoft.CodeAnalysis.CSharp.SyntaxFactory;

namespace ConstGenerics;

// Buffer<byte, 256> compiles as Buffer<byte, Int<Hex<D1, Hex<D0, Hex<D0, End>>>>>
internal static partial class Patches
{
    /// <summary>The name that <see cref="BindConstant"/> is asking C# itself about.</summary>
    [ThreadStatic]
    private static SyntaxNode? s_boundName;

    /// <summary>Whether C# is binding an expression between the <c>&lt;&gt;</c>.</summary>
    [ThreadStatic]
    private static bool s_isInArgument;

    // ---- A constant becomes a type

    /// <summary>The <c>256</c> of <c>Buffer&lt;byte, 256&gt;</c>.</summary>
    private static bool BindLiteral(Binder __instance, IdentifierNameSyntax node, BindingDiagnosticBag diagnostics, ref BoundType __result)
    {
        SyntaxKind kind = node.Identifier.Kind();
        if (!IsLiteral(kind))
        {
            return true;
        }

        object? value = kind switch
        {
            SyntaxKind.NullKeyword => Constants.Null,
            SyntaxKind.DefaultKeyword => Constants.Default,
            SyntaxKind.TrueKeyword => true,
            SyntaxKind.FalseKeyword => false,
            _ => node.Identifier.Value,
        };
        return value is null || !SetConstant(__instance, value, null, node, diagnostics, ref __result);
    }

    /// <summary>
    /// The <c>2 * Max</c> of <c>Buffer&lt;byte, 2 * Max&gt;</c>, or a name that is no type but a constant.
    /// </summary>
    private static bool BindConstant(Binder __instance, ExpressionSyntax syntax, BindingDiagnosticBag diagnostics, ConsList<TypeSymbol> basesBeingResolved, ref BoundType __result)
    {
        if (IsOwnConstant(__instance, syntax))
        {
            diagnostics.DiagnosticBag?.Add(Diagnostic.Create(Diagnostics.Unsupported, syntax.Location, $"The primary constructor of '{__instance.ContainingType!.Name}' can't use a constant of '{__instance.ContainingType.Name}' here. Move the constant to another class"));
            __result = BoundType.CreateUnannotated(false, new ExtendedErrorTypeSymbol(__instance.Compilation, syntax.ToString(), 0, null, unreported: false));
            return false;
        }

        if (FindExpression(syntax) is { } expression)
        {
            // As C# does it for default values: nameof(…) needs a binder of its own.
            var binder = new ExecutableCodeBinder(expression, __instance.ContainingMemberOrLambda, __instance);
            bool wasInArgument = s_isInArgument;
            s_isInArgument = true;
            BoundExpression bound;
            try
            {
                bound = binder.BindRValueWithoutTargetType(expression, diagnostics);
            }
            finally
            {
                s_isInArgument = wasInArgument;
            }

            if (bound.ConstantValueOpt is { IsBad: false } constant && SetConstant(__instance, constant.Value ?? Constants.Null, bound.Type, expression, diagnostics, ref __result)
                || SetCalculation(__instance, bound, diagnostics, ref __result))
            {
                return false;
            }

            if (!bound.HasAnyErrors)
            {
                diagnostics.Add(ErrorCode.ERR_ConstantExpected, expression.Location);
            }

            __result = BoundType.CreateUnannotated(false, __instance.CreateErrorType(expression.ToString()));
            return false;
        }

        if (IsValueAfterIs(__instance, syntax, diagnostics, ref __result))
        {
            return false;
        }

        if (s_boundName == syntax
            || syntax.Parent is not TypeArgumentListSyntax
            || syntax is not (IdentifierNameSyntax or QualifiedNameSyntax)
            || syntax is IdentifierNameSyntax { Identifier: var name } && IsLiteral(name.Kind())
            || !IsEnabled(syntax.SyntaxTree.Options))
        {
            return true;
        }

        SyntaxNode? before = s_boundName; // syntax can be in another one: A<Max>.Size
        s_boundName = syntax;
        try
        {
            // A type comes first: the code may be ordinary C#.
            if (__instance.BindNamespaceOrTypeOrAliasSymbol(syntax, BindingDiagnosticBag.Discarded, basesBeingResolved, suppressUseSiteDiagnostics: false).Symbol is not ErrorTypeSymbol)
            {
                return true;
            }

            BoundExpression bound = __instance.BindExpression(ParseAgain(syntax), BindingDiagnosticBag.Discarded);
            if (!(bound.ConstantValueOpt is { IsBad: false } constant && SetConstant(__instance, constant.Value ?? Constants.Null, bound.Type, syntax, diagnostics, ref __result))
                && !SetCalculation(__instance, bound, diagnostics, ref __result))
            {
                return true;
            }

            if (bound is BoundLocal { LocalSymbol: var local })
            {
                MarkAsUsed(local);
            }

            return false;
        }
        finally
        {
            s_boundName = before;
        }
    }

    /// <summary>
    /// <c>class A(Buffer&lt;byte, A.Size> buffer) { const int Size = 5; }</c>: C# needs the parameters to find the members of <c>A</c>, and
    /// the members to find the parameters.
    /// </summary>
    private static bool IsOwnConstant(Binder binder, SyntaxNode syntax)
    {
        if (syntax.Parent is not TypeArgumentListSyntax || syntax.FirstAncestorOrSelf<ParameterListSyntax>() is not { Parent: TypeDeclarationSyntax } || binder.ContainingType is not { } type)
        {
            return false;
        }

        HashSet<string> constants = [.. type.DeclaringSyntaxReferences
            .Select(reference => reference.GetSyntax())
            .OfType<TypeDeclarationSyntax>()
            .SelectMany(declaration => declaration.Members)
            .OfType<FieldDeclarationSyntax>()
            .Where(field => field.Modifiers.Any(SyntaxKind.ConstKeyword))
            .SelectMany(field => field.Declaration.Variables)
            .Select(variable => variable.Identifier.ValueText)];
        return constants.Count > 0 && syntax.DescendantNodesAndSelf().OfType<IdentifierNameSyntax>().Any(name => constants.Contains(name.Identifier.ValueText) && name.Parent switch
        {
            QualifiedNameSyntax qualified when qualified.Right == name => IsType(qualified.Left),
            MemberAccessExpressionSyntax access when access.Name == name => IsType(access.Expression),
            _ => true,
        });

        bool IsType(SyntaxNode qualifier) => qualifier switch
        {
            SimpleNameSyntax name => name.Identifier.ValueText == type.Name,
            QualifiedNameSyntax { Right: var name } => name.Identifier.ValueText == type.Name,
            MemberAccessExpressionSyntax { Name: var name } => name.Identifier.ValueText == type.Name,
            _ => false,
        };
    }

    /// <summary>The same code as an expression, in no file.</summary>
    private static ExpressionSyntax ParseAgain(SyntaxNode syntax) =>
        SyntaxFactory.ParseExpression(syntax.ToString(), options: (CSharpParseOptions)syntax.SyntaxTree.Options);

    /// <summary>Where a file first uses const generics: <c>int Size</c> or <c>256</c>.</summary>
    internal static Location? FindConstGenerics(SyntaxNode root) => root.DescendantNodes().FirstOrDefault(node => node switch
    {
        TypeParameterSyntax parameter => IsConstant(parameter),
        IdentifierNameSyntax { Parent: TypeArgumentListSyntax } name => IsLiteral(name.Identifier.Kind()),
        _ => FindExpression(node) is not null,
    })?.GetLocation();

    /// <summary>The expression that <see cref="ParseArgument"/> has put into an array type without an element type.</summary>
    private static ExpressionSyntax? FindExpression(SyntaxNode syntax) =>
        syntax is ArrayTypeSyntax { ElementType.IsMissing: true, RankSpecifiers: [{ OpenBracketToken.IsMissing: true, Sizes: [var expression] }] } ? expression : null;

    /// <summary>Editors ask about the expression by itself, and C# would check whether it's the size of an array.</summary>
    private static bool BindDimension(Binder __instance, object[] __args, ref BoundExpression __result)
    {
        if (__args[0] is not ExpressionSyntax { Parent.Parent: { } parent } expression || FindExpression(parent) is null)
        {
            return true;
        }

        __result = __instance.BindExpression(expression, BindingDiagnosticBag.Discarded);
        return false;
    }

    private static bool SetConstant(Binder binder, object value, TypeSymbol? type, SyntaxNode syntax, BindingDiagnosticBag diagnostics, ref BoundType result)
    {
        if (Constants.FindLibrary(binder.Compilation) is { } library)
        {
            result = BoundType.CreateUnannotated(false, Constants.Encode(library, value, type));
            return true;
        }

        if (MissingLibrary.Check(binder.Compilation, diagnostics, syntax.Location))
        {
            result = BoundType.CreateUnannotated(false, new ExtendedErrorTypeSymbol(binder.Compilation, syntax.ToString(), 0, null, unreported: false));
            return true;
        }

        return false;
    }

    /// <summary>The <c>Rows + 1</c> of <c>Matrix&lt;Rows + 1, Columns&gt;</c>, or a <c>const</c> with such a value.</summary>
    private static bool SetCalculation(Binder binder, BoundExpression bound, BindingDiagnosticBag diagnostics, ref BoundType result)
    {
        if (bound.HasAnyErrors || Constants.FindLibrary(binder.Compilation) is not { } library || Calculations.FromExpression(library, bound, FindConstant) is not { } calculation)
        {
            return false;
        }

        if (calculation.IsImpossible)
        {
            diagnostics.DiagnosticBag?.Add(Diagnostic.Create(Diagnostics.WrongConstant, bound.Syntax.Location, Recursion.Explain(calculation.ToString()!)));
            result = BoundType.CreateUnannotated(false, new ExtendedErrorTypeSymbol(binder.Compilation, bound.Syntax.ToString(), 0, null, unreported: false));
            return true;
        }

        result = BoundType.CreateUnannotated(false, Calculations.Write(library, calculation));
        return true;
    }

    /// <summary>
    /// Wherever C# replaces type parameters, <c>Rows + 1</c> becomes a constant or a simpler calculation: <c>Rows + 1 + 1</c> is <c>Rows + 2</c>.
    /// </summary>
    private static bool Substitute(AbstractTypeMap __instance, TypeSymbol? previous, ref TypeWithAnnotations __result)
    {
        if (!Calculations.IsCalculation(previous) || Signatures.KeepsCalculations)
        {
            return true;
        }

        if (Calculations.Substitute(previous!, __instance) is not { } result)
        {
            return true;
        }

        __result = TypeWithAnnotations.Create(result);
        return false;
    }

    // ---- The constant is converted to the type of the parameter

    private static void ConvertTypeArguments(Binder __instance, NamedTypeSymbol type, SyntaxNode? typeSyntax, BindingDiagnosticBag? diagnostics, ref ImmutableArray<TypeWithAnnotations> typeArguments)
    {
        try
        {
            if (!HasConstants(typeArguments) || Constants.FindLibrary(__instance.Compilation) is not { } library)
            {
                return;
            }

            ImmutableArray<TypeParameterSymbol> parameters = type.OriginalDefinition.TypeParameters;
            for (int i = 0; i < parameters.Length && i < typeArguments.Length; i++)
            {
                TypeSymbol argument = typeArguments[i].Type;
                TypeSymbol? target = FindTarget(parameters, i, typeArguments);
                if (Constants.IsConstant(argument))
                {
                    Constants.TryDecode(argument, out object? value, out _);
                    CheckConstant(type, parameters[i], argument, value, target, typeSyntax, i, diagnostics);
                }

                if (target is not null && Constants.ConvertTo(library, argument, target) is { } converted)
                {
                    typeArguments = typeArguments.SetItem(i, TypeWithAnnotations.Create(converted));
                }
            }
        }
        catch (Exception e) when (CompilerExtension.IsSwallowed(e))
        {
        }

        // The constraint would say the same. But C# may be asking for this very type to find out the constraints.
        static TypeSymbol? FindTarget(ImmutableArray<TypeParameterSymbol> parameters, int i, ImmutableArray<TypeWithAnnotations> arguments)
        {
            if (parameters[i].DeclaringCompilation is { } compilation)
            {
                if (FindDeclaration(parameters[i]) is not { } declaration)
                {
                    return null;
                }

                int other = FindSibling(parameters, declaration);
                return other >= 0 ? arguments[other].Type : BindParameterType(compilation.GetBinder(declaration), declaration);
            }

            TypeSymbol? constraint = FindConstraint(parameters[i]);
            return constraint is TypeParameterSymbol p && parameters.IndexOf(p) is >= 0 and int index ? arguments[index].Type : constraint;
        }
    }

    private static void ConvertMethodArguments(MethodSymbol __instance, ref ImmutableArray<TypeWithAnnotations> typeArguments) =>
        ConvertArguments(__instance.TypeParameters, ref typeArguments);

    /// <summary>
    /// In <c>static void Fill&lt;int N&gt;(Buffer&lt;int, N&gt; buffer)</c>, <c>N</c> is also in the type of a parameter. To choose an
    /// overload, C# replaces it there before it calls <c>Construct</c>.
    /// </summary>
    private static void ConvertMappedArguments(ImmutableArray<TypeParameterSymbol> from, ref ImmutableArray<TypeWithAnnotations> to) => ConvertArguments(from, ref to);

    private static void ConvertArguments(ImmutableArray<TypeParameterSymbol> parameters, ref ImmutableArray<TypeWithAnnotations> typeArguments)
    {
        try
        {
            if (!HasConstants(typeArguments))
            {
                return;
            }

            for (int i = 0; i < parameters.Length && i < typeArguments.Length; i++)
            {
                // ConvertTypeArguments has done it for types. C# may be asking for one to find out its constraints.
                if (parameters[i].ContainingSymbol is not (MethodSymbol or NamedTypeSymbol { IsExtension: true }))
                {
                    continue;
                }

                TypeSymbol argument = typeArguments[i].Type;
                TypeSymbol? target = FindConstraint(parameters[i]);
                if (target is TypeParameterSymbol p && parameters.IndexOf(p) is >= 0 and int other)
                {
                    target = typeArguments[other].Type;
                }

                if (target is not null && Constants.IsConstant(argument) && Constants.ConvertTo(argument.ContainingAssembly, argument, target) is { } converted)
                {
                    // The modifiers can have the arguments for ExtraParameters.
                    typeArguments = typeArguments.SetItem(i, TypeWithAnnotations.Create(converted, customModifiers: typeArguments[i].CustomModifiers));
                }
            }
        }
        catch (Exception e) when (CompilerExtension.IsSwallowed(e))
        {
        }
    }

    private static bool HasConstants(ImmutableArray<TypeWithAnnotations> arguments) =>
        !arguments.IsDefault && arguments.Any(static argument => argument.HasType && Constants.IsConstant(argument.Type));
}

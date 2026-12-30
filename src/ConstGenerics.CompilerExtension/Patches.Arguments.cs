using System;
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
        if (FindExpression(syntax) is { } expression)
        {
            // As C# does it for default values: nameof(…) needs a binder of its own.
            var binder = new ExecutableCodeBinder(expression, __instance.ContainingMemberOrLambda, __instance);
            BoundExpression bound = binder.BindExpression(expression, diagnostics);
            if (bound.ConstantValueOpt is { IsBad: false } constant && SetConstant(__instance, constant.Value ?? Constants.Null, bound.Type, expression, diagnostics, ref __result))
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
            if (bound.ConstantValueOpt is not { IsBad: false } constant || !SetConstant(__instance, constant.Value ?? Constants.Null, bound.Type, syntax, diagnostics, ref __result))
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
                if (Constants.TryDecode(argument, out object value, out _))
                {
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
                    typeArguments = typeArguments.SetItem(i, TypeWithAnnotations.Create(converted));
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

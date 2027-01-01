using System;
using System.Collections.Concurrent;
using System.Linq;
using System.Runtime.CompilerServices;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Symbols;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Text;

namespace ConstGenerics;

internal static partial class Patches
{
    /// <summary>The declarations of local constants that are used as type arguments, for each file.</summary>
    private static readonly ConditionalWeakTable<SyntaxTree, ConcurrentDictionary<TextSpan, bool>> UsedLocals = new();

    private static void MarkAsUsed(LocalSymbol local)
    {
        if (local.GetFirstLocation() is { SourceTree: { } tree, SourceSpan: var span })
        {
            UsedLocals.GetValue(tree, static _ => new())[span] = true;
        }
    }

    /// <summary>Changes the errors and warnings of C# that would talk about our types, and leaves out those that are wrong.</summary>
    /// <returns>Whether to report it.</returns>
    private static bool ChangeMessage(ref Diagnostic diag)
    {
        // C# has postponed what this message says, because finding out now could need the attributes that it is just reading. To ask
        // for the code would do that anyway, without end. None of the messages below are like that.
        if (diag is DiagnosticWithInfo { HasLazyInfo: true })
        {
            return true;
        }

        try
        {
            switch ((ErrorCode)diag.Code)
            {
                case ErrorCode.WRN_SwitchExpressionNotExhaustive or ErrorCode.WRN_SwitchExpressionNotExhaustiveWithWhen
                    or ErrorCode.WRN_SwitchExpressionNotExhaustiveForNull or ErrorCode.WRN_SwitchExpressionNotExhaustiveForNullWithWhen
                    when diag is DiagnosticWithInfo { Info.Arguments: [string pattern] } && MatchProperty.Describe(pattern) is var text && text != pattern:
                    diag = new CSDiagnostic(new CSDiagnosticInfo((ErrorCode)diag.Code, text), diag.Location);
                    return true;

                // The type in 'int N' is where C# expects 'in' or 'out'.
                case ErrorCode.ERR_IllegalVarianceSyntax when diag.Location.SourceTree is { } tree && IsEnabled(tree.Options):
                    return tree.GetRoot().FindToken(diag.Location.SourceSpan.Start).Kind() is SyntaxKind.InKeyword or SyntaxKind.OutKeyword;

                // partial class Buffer<int Size> and partial class Buffer<Size>
                case ErrorCode.ERR_PartialWrongTypeParamsVariance when diag is DiagnosticWithInfo { Info.Arguments: [var partial] } && Unwrap(partial) is NamedTypeSymbol type:
                    return !OnlyLeaveOutConstants(type);

                case ErrorCode.WRN_UnreferencedVarAssg when diag.Location.SourceTree is { } tree && UsedLocals.TryGetValue(tree, out var used):
                    return !used.ContainsKey(diag.Location.SourceSpan);

                // Setting<object, null>. Only null and default can be null. For all others, 'object' and 'object?' are the same.
                case ErrorCode.WRN_NullabilityMismatchInTypeParameterConstraint
                    when diag is DiagnosticWithInfo { Info.Arguments: [_, var needed, _, var given] } && Constants.IsInterface(Unwrap(needed), out _):
                    if (Unwrap(given) is TypeSymbol nullConstant && Constants.TryDecode(nullConstant, out object? decoded, out _) && (decoded == Constants.Null || decoded == Constants.Default))
                    {
                        diag = new CSDiagnostic(new CSDiagnosticInfo(ErrorCode.WRN_NullAsNonNullable), diag.Location);
                        return true;
                    }

                    return false;

                case ErrorCode.ERR_GenericConstraintNotSatisfiedRefType or ErrorCode.ERR_GenericConstraintNotSatisfiedNullableEnum
                    or ErrorCode.ERR_GenericConstraintNotSatisfiedNullableInterface or ErrorCode.ERR_GenericConstraintNotSatisfiedTyVar
                    or ErrorCode.ERR_GenericConstraintNotSatisfiedValType
                    when diag is DiagnosticWithInfo { Info.Arguments: [_, var constraint, var parameter, var argument] } && Constants.IsInterface(Unwrap(constraint), out TypeSymbol type):
                    diag = Diagnostic.Create(Diagnostics.WrongConstant, diag.Location, Describe(Unwrap(argument), Show(parameter), Show(type)));
                    return true;
            }
        }
        catch (Exception e) when (CompilerExtension.IsSwallowed(e))
        {
        }

        return true;

        static string Describe(object? argument, string parameter, string type) => argument is TypeSymbol constant && Constants.IsConstant(constant)
            ? $"'{parameter}' is a constant of type '{type}', so it can't be {Show(argument)}"
            : $"'{parameter}' needs a constant of type '{type}', but '{Show(argument)}' is a type";
    }

    /// <summary>What C# doesn't report itself: a constant where a type is needed, and a <c>default</c> whose type isn't known.</summary>
    private static void CheckConstant(
        NamedTypeSymbol type, TypeParameterSymbol parameter, TypeSymbol argument, object? value, TypeSymbol? target, SyntaxNode? syntax, int index, BindingDiagnosticBag? diagnostics)
    {
        if (syntax is null || diagnostics?.DiagnosticBag is not { } bag)
        {
            return;
        }

        string? message = target is null ? $"'{parameter.Name}' of '{type.Name}' is a type, so it can't be {Show(argument)}"
            : target is TypeParameterSymbol && value == Constants.Default ? $"'default' needs a known type, and '{target.Name}' isn't known here"
            : null;
        if (message is not null)
        {
            SeparatedSyntaxList<TypeSyntax>? list = syntax.DescendantNodesAndSelf().OfType<TypeArgumentListSyntax>().FirstOrDefault()?.Arguments;
            SyntaxNode at = list is { } arguments && index < arguments.Count ? arguments[index] : syntax;
            bag.Add(Diagnostic.Create(Diagnostics.WrongConstant, at.Location, message));
        }
    }

    /// <summary>The compiler wraps symbols in a message if two of them have the same name.</summary>
    private static object? Unwrap(object? argument) => argument switch
    {
        SymbolDistinguisher.Description description => description.GetSymbol(),
        TypeWithAnnotations type => type.Type,
        _ => argument,
    };

    private static string Show(object? argument) => Unwrap(argument) switch
    {
        TypeSymbol type => type.ToDisplayString(SymbolDisplayFormat.CSharpErrorMessageFormat),
        Symbol symbol => symbol.Name,
        var other => other?.ToString() ?? "",
    };
}

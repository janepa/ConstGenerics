using System;
using JetBrains.ReSharper.Daemon.Specific.NamingConsistencyCheck;
using JetBrains.ReSharper.Daemon.CSharp.Errors;
using JetBrains.ReSharper.Feature.Services.Daemon;
using JetBrains.ReSharper.Psi;
using JetBrains.ReSharper.Psi.CSharp.Tree;
using JetBrains.ReSharper.Psi.Tree;

namespace ConstGenerics.Rider;

internal static partial class EnginePatches
{
    /// <summary>Drops errors and warnings that are wrong with const generics.</summary>
    private static bool ConsumePrefix(HighlightingInfo highlightingInfo)
    {
        try
        {
            return !IsFalse(highlightingInfo.Highlighting);
        }
        catch (Exception e) when (IsSwallowed(e))
        {
            return true;
        }
    }

    private static bool IsFalse(IHighlighting highlighting) => highlighting switch
    {
        // int Length => Size;
        UnexpectedElementTypeError { Element: ITypeParameter } e => e.Reference.GetTreeNode() is IReferenceExpression expression && FindValueType(expression) is not null,

        // Name.Length
        NonStaticElementInStaticContextError { Reference: { } reference } => (reference.GetTreeNode() as IReferenceExpression)?.QualifierExpression is IReferenceExpression qualifier && FindValueType(qualifier) is not null,

        // Buffer<byte, Limits.Max>, Container<int, default>
        TypeExpectedError { Reference: { } reference } => IsConstant(reference.Resolve().DeclaredElement) && reference.GetTreeNode().Parent is IUserTypeUsage { Parent: ITypeArgumentList },
        // case N:, value is N + 1, const int Next = N + 1;
        ConstantPatternExpressionIsNotConstantError e => IsCalculated(e.ConstantExpression),
        ConstantInitializerIsNotConstantError e => IsCalculated(e.Initializer),
        ConstantGotoCaseValueExpectedError e => IsCalculated(e.Statement.ValueExpression),
        PatternAlreadyHandledByPreviousArmError e => HasCalculatedPattern(e.Pattern),
        SwitchCaseAlreadyCoveredByPreviousCaseError e => HasCalculatedPattern(e.Label),
        DefaultLiteralWithNoTargetTypeError e => e.DefaultLiteralExpression.Parent is IUserTypeUsage,

        // WrongConstants has an error of its own for these, which doesn't talk about the types of the runtime library
        TypeArgumentIsNotConvertibleToConstraintError e => IsAboutConstant(e.TypeArgumentTypeUsage, e.TypeParameter),
        TypeArgumentIsNotValueTypeError e => IsAboutConstant(e.TypeArgumentTypeUsage, e.TypeParameter),
        TypeArgumentIsNotReferenceTypeError e => IsAboutConstant(e.TypeArgumentTypeUsage, e.TypeParameter),
        TypeArgumentIsNotUnmanagedTypeError e => IsAboutConstant(e.TypeArgumentTypeUsage, e.TypeParameter),
        TypeArgumentHasNoDefaultConstructorError e => IsAboutConstant(e.TypeArgumentTypeUsage, e.TypeParameter),
        // class Buffer<T, int Size>: the rule for type parameters asks for TSize
        InconsistentNamingWarning { DeclaredElement: ITypeParameter parameter } => FindTypeUsage(parameter) is not null,
        // Container<int, (Max > 8 ? 1 : 0)>: without them, the > would be the end of the list
        RemoveRedundantParenthesesWarning e => e.ParenthesizedExpression.Parent is IUserTypeUsage,
        _ => false,
    };

    /// <summary>The code style <c>String</c> or <c>string</c>. For a constant, the patched method fails.</summary>
    private static bool StylePrefix(ITreeNode node) => node is not ITypeUsage usage || FindExpression(usage) is null;

    /// <summary>Whether a type may only be used in unsafe code. The same.</summary>
    private static bool UnsafePrefix(IUserTypeUsage userTypeUsage) => FindExpression(userTypeUsage) is null;

    /// <summary>
    /// In a file with <c>using Bytes = Buffer&lt;byte, 256&gt;;</c>, Rider looks up the names in each type to suggest the alias. A constant
    /// has none, and the patched method fails.
    /// </summary>
    private static bool AliasPrefix(IReferenceName? referenceName) => referenceName is not null;

    private static bool IsAboutConstant(ITypeUsage? argument, ITypeParameter parameter) =>
        argument is not null && (FindType(parameter) is not null || FindConstant(argument) is not null);
}

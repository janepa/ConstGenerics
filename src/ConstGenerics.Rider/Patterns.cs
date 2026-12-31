using System;
using System.Linq;
using JetBrains.Metadata.Reader.API;
using JetBrains.Metadata.Reader.Impl;
using JetBrains.ReSharper.Psi;
using JetBrains.ReSharper.Psi.CSharp.Tree;
using JetBrains.ReSharper.Psi.Impl.Reflection2;
using JetBrains.ReSharper.Psi.Resolve;
using JetBrains.ReSharper.Psi.Tree;
using JetBrains.ReSharper.Psi.Util;

namespace ConstGenerics.Rider;

// Matrix<Rows + 1, Columns>, case N: and value is N
internal static partial class EnginePatches
{
    /// <summary>Wherever Rider's engine replaces type parameters, <c>Rows + 1</c> becomes a constant or a simpler calculation.</summary>
    private static void SubstitutePostfix(ref IType __result)
    {
        try
        {
            if (Calculations.IsCalculation(__result) && Calculations.Read(__result, Calculations.TypeOf(__result)) is { } calculation && Calculations.Write(__result.Module, calculation) is { } simple)
            {
                __result = simple;
            }
        }
        catch (Exception e) when (IsSwallowed(e))
        {
        }
    }

    /// <summary><c>N</c> is the name of a type for Rider's engine, but here the value is meant.</summary>
    private static bool PatternKindPrefix(IConstantOrTypePattern __instance, ref ConstantOrTypePatternKind __result)
    {
        try
        {
            if (FindPatternValue(__instance) is null)
            {
                return true;
            }

            __result = ConstantOrTypePatternKind.ConstantValueCheck;
            return false;
        }
        catch (Exception e) when (IsSwallowed(e))
        {
            return true;
        }
    }

    private static bool PatternTypePrefix(IConstantOrTypePattern __instance, ref IType __result)
    {
        try
        {
            if (FindPatternValue(__instance) is not { } type)
            {
                return true;
            }

            __result = type;
            return false;
        }
        catch (Exception e) when (IsSwallowed(e))
        {
            return true;
        }
    }

    private static IType? FindPatternValue(IConstantOrTypePattern pattern) =>
        Unwrap(pattern.Expression) is IReferenceExpression expression ? FindValueType(expression) : null;

    private static ICSharpExpression? Unwrap(ICSharpExpression? expression) => expression is IParenthesizedExpression { Expression: var inner } ? Unwrap(inner) : expression;

    /// <summary>Whether an expression is no constant for Rider, but has a value that is known for each <c>N</c>.</summary>
    private static bool IsCalculated(ICSharpExpression? expression) => 
        Unwrap(expression) is IReferenceExpression reference && FindValueType(reference) is not null || Calculations.FromExpression(expression) is not null;

    /// <summary>Whether Rider's engine misjudges which patterns are left, because it takes each unknown constant for the same one.</summary>
    private static bool HasCalculatedPattern(ITreeNode? node) =>
        node?.GetContainingNode<ISwitchExpression>() is { } expression ? expression.Arms.Any(arm => ContainsParameter(arm.Pattern))
        : node?.GetContainingNode<ISwitchStatement>() is { } statement && statement.Sections.SelectMany(section => section.CaseLabels).Any(label => ContainsParameter(label.Pattern));

    private static bool ContainsParameter(ITreeNode? pattern) =>
        pattern?.Descendants<IReferenceExpression>().ToEnumerable().Any(expression => IsCalculated(expression)) ?? false;
}

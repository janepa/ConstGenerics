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
    private const char UnknownParameter = '!';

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

    /// <summary>
    /// Rider reads the type of a modifier without knowing what its type parameters belong to. So in
    /// <c>Calculated&lt;Matrix&lt;Rows + 1, Columns&gt;&gt;</c>, <c>Rows</c> is only the first one of some type. It gets a name that no
    /// other type parameter can have, and <see cref="CompiledParameterPostfix"/> finds it.
    /// </summary>
    private static bool UnknownParameterPrefix(ReflectionTypeBuilder __instance, IMetadataTypeParameterReferenceType typeParameterReferenceType, ref ReflectionType? __result)
    {
        if (typeParameterReferenceType.TypeParameter is not UnresolvedTypeParameter { Kind: TypeParameterKind.Type, TypeOwner: null } parameter)
        {
            return true;
        }

        __result = __instance.myCache.AddType(new ReflectionTypeParameterType($"{UnknownParameter}{parameter.Index}", (int)parameter.Index, null, []));
        return false;
    }

    /// <summary>The type parameter belongs to the type with the member that Rider reads.</summary>
    private static void CompiledParameterPostfix(ReflectionTypeParameterType typeParameterType, ITypeMember? ___myContext, ref ITypeParameter? ___myTypeParameter, ref ITypeParameter? __result)
    {
        if (typeParameterType.Name.StartsWith(UnknownParameter) && (___myContext as ITypeElement ?? ___myContext?.ContainingType) is { } type)
        {
            ___myTypeParameter = __result = type.GetTypeParameterByGlobalIndex(typeParameterType.Index);
        }
    }

    /// <summary>
    /// In compiled code, a type with a calculation is an <c>object</c> with the modifier <c>Calculated&lt;the real type&gt;</c>.
    /// </summary>
    private static void CompiledTypePrefix(ref IMetadataType type)
    {
        try
        {
            foreach (IMetadataTypeModifier modifier in type.TypeModifiers)
            {
                if (modifier is { Kind: MetadataModifierKind.Optional, Type: IMetadataClassType { Arguments: [{ } real], Type: { NamespaceName: "ConstGenerics", TypeName: "Calculated`1" } } })
                {
                    type = real;
                    return;
                }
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

using System;
using System.Collections.Generic;
using System.Linq;
using JetBrains.ReSharper.Psi;
using JetBrains.ReSharper.Psi.CSharp;
using JetBrains.ReSharper.Psi.CSharp.Impl.Tree;
using JetBrains.ReSharper.Psi.CSharp.Resolve;
using JetBrains.ReSharper.Psi.CSharp.Tree;
using JetBrains.ReSharper.Psi.ExtensionsAPI.Caches2;
using JetBrains.ReSharper.Psi.ExtensionsAPI.Resolve;
using JetBrains.ReSharper.Psi.Resolve;
using JetBrains.ReSharper.Psi.Resolve.Managed;
using JetBrains.ReSharper.Psi.Tree;
using JetBrains.ReSharper.Psi.Util;

namespace ConstGenerics.Rider;

// class Buffer<T, int Size> { int Length => Size; }  is for Rider's engine
// class Buffer<T, Size> where Size : struct, IConst<int> { … }, where 'Size' in an expression is an int
internal static partial class EnginePatches
{
    /// <summary>The <c>int</c> of <c>int N</c>, which <see cref="ParseParameter"/> has put into the declaration.</summary>
    public static ITypeUsage? FindTypeUsage(ITreeNode? declaration) => declaration?.Children().OfType<ITypeUsage>().FirstOrDefault();

    /// <summary>The same for a parameter, or null if it's an ordinary one, or in a compiled library.</summary>
    private static ITypeUsage? FindTypeUsage(ITypeParameter parameter) =>
        parameter.GetDeclarations().Select(d => FindTypeUsage((ITreeNode)d)).FirstOrDefault(usage => usage is not null);

    /// <summary>The type <c>int</c> of <c>int N</c>. This also works for a compiled library.</summary>
    public static IType? FindType(ITypeParameter parameter)
    {
        if (FindTypeUsage(parameter) is { } usage)
        {
            return TypeOf(usage);
        }

        if (parameter.GetDeclarations().Count == 0)
        {
            foreach (IType constraint in parameter.TypeConstraints)
            {
                if (Constants.IsInterface(constraint, out IType type))
                {
                    return type;
                }
            }
        }

        return null;
    }

    /// <summary>
    /// The type that the declaration of a constant names. In <c>class Pixel&lt;Color Color&gt;</c>, the parameter itself comes first,
    /// as for any other name. But a constant isn't a type, so the one outside of the declaration is meant.
    /// </summary>
    private static IType TypeOf(ITypeUsage usage)
    {
        IType type = CSharpTypeFactory.CreateType(usage);
        ITreeNode? before = null;
        while (type.GetTypeElement() is ITypeParameter parameter && FindTypeUsage(parameter) is { } own && own != before && own.Parent?.Parent?.Parent?.Parent is { } outside)
        {
            before = own;
            type = CSharpTypeFactory.CreateType(usage.GetText(), outside);
        }

        return type;
    }

    // ---- The constraint: where N : struct, IConst<int>

    private static void AddConstraint(ITypeParameter parameter, ref IList<IType> types)
    {
        if (FindTypeUsage(parameter) is { } usage && Constants.MakeInterface(parameter.Module, TypeOf(usage)) is { } constraint)
        {
            types = [.. types, constraint];
        }
    }

    private static void SuperTypesPostfix(TypeElement __instance, int index, ref IList<IType> __result)
    {
        try
        {
            AddConstraint(__instance.TypeParameters[index], ref __result);
        }
        catch (Exception e) when (IsSwallowed(e))
        {
        }
    }

    private static void HasSuperTypesPostfix(TypeElement __instance, int index, ref bool __result)
    {
        try
        {
            __result = __result || FindTypeUsage(__instance.TypeParameters[index]) is not null;
        }
        catch (Exception e) when (IsSwallowed(e))
        {
        }
    }

    private static void FlagsPostfix(TypeElement __instance, int index, ref TypeParameterConstraintFlags __result)
    {
        try
        {
            if (FindTypeUsage(__instance.TypeParameters[index]) is not null)
            {
                __result |= TypeParameterConstraintFlags.ValueType;
            }
        }
        catch (Exception e) when (IsSwallowed(e))
        {
        }
    }

    private static void HasFlagsPostfix(TypeElement __instance, int index, TypeParameterConstraintFlags flags, ref bool __result)
    {
        try
        {
            __result = __result || (flags & TypeParameterConstraintFlags.ValueType) != 0 && FindTypeUsage(__instance.TypeParameters[index]) is not null;
        }
        catch (Exception e) when (IsSwallowed(e))
        {
        }
    }

    private static void TypeConstraintsPostfix(ITypeParameter __instance, ref IList<IType> __result)
    {
        try
        {
            AddConstraint(__instance, ref __result);
        }
        catch (Exception e) when (IsSwallowed(e))
        {
        }
    }

    private static void HasTypeConstraintsPostfix(ITypeParameter __instance, ref bool __result)
    {
        try
        {
            __result = __result || FindTypeUsage(__instance) is not null;
        }
        catch (Exception e) when (IsSwallowed(e))
        {
        }
    }

    private static void ConstraintsPostfix(ITypeParameter __instance, ref TypeParameterConstraintFlags __result)
    {
        try
        {
            if (FindTypeUsage(__instance) is not null)
            {
                __result |= TypeParameterConstraintFlags.ValueType;
            }
        }
        catch (Exception e) when (IsSwallowed(e))
        {
        }
    }

    // ---- The value: N in an expression

    /// <summary>The type of <c>N</c> in an expression, or null if the name isn't a parameter <c>int N</c>.</summary>
    public static IType? FindValueType(IReferenceExpression expression) =>
        FindVisible(expression) is { } usage && expression.Reference.Resolve().DeclaredElement is ITypeParameter ? TypeOf(usage) : null;

    /// <summary>
    /// The <c>int</c> of a parameter <c>int N</c> with this name around an expression. This only looks at the code, because Rider
    /// asks for the type of an expression while it finds out what its name means. Something closer can hide the parameter.
    /// </summary>
    private static ITypeUsage? FindVisible(IReferenceExpression expression) => FindDeclaration(expression) is { } parameter
        ? FindTypeUsage(parameter) ?? (parameter.DeclaredElement is { } element ? FindTypeUsage(element) : null) // another part of the class can have it
        : null;

    private static ITypeParameterDeclaration? FindDeclaration(IReferenceExpression expression)
    {
        if (expression.QualifierExpression is not null || expression.TypeArgumentList is not null)
        {
            return null;
        }

        string name = expression.NameIdentifier?.Name ?? "";
        for (ITreeNode? node = expression.Parent; node is not null; node = node.Parent ?? (node as ISandBox)?.GetParentNode())
        {
            IEnumerable<ITypeParameterDeclaration>? parameters = node switch
            {
                IMethodDeclaration method => method.TypeParameterDeclarationsEnumerable,
                ILocalFunctionDeclaration function => function.TypeParameterDeclarationsEnumerable,
                ICSharpTypeDeclaration type => type.TypeParametersEnumerable,
                _ => null,
            };
            if (parameters?.FirstOrDefault(p => p.DeclaredName == name) is { } parameter)
            {
                return parameter;
            }
        }

        return null;
    }

    /// <summary>
    /// <c>void Take&lt;int A&gt;(Box&lt;A + 1&gt; box)</c>: for Rider, an expression in the signature of a method can't use the
    /// parameters of the method.
    /// </summary>
    private static void PreResolvePostfix(object __instance, ref ResolveResultWithInfo __result)
    {
        try
        {
            if (__result.ResolveErrorType == CSharpResolveErrorType.PARAMETER_NOT_VALID_HERE && ((IReference)__instance).GetTreeNode() is IReferenceExpression expression
                && FindVisible(expression) is not null)
            {
                __result = new ResolveResultWithInfo(__result.Result, ResolveErrorType.OK);
            }
        }
        catch (Exception e) when (IsSwallowed(e))
        {
        }
    }

    private static void ExpressionTypePostfix(object __instance, ref IExpressionType __result)
    {
        try
        {
            if (FindVisible((IReferenceExpression)__instance) is { } usage && (__result?.ToIType()?.IsUnknown ?? true))
            {
                __result = TypeOf(usage);
            }
        }
        catch (Exception e) when (IsSwallowed(e))
        {
        }
    }

    /// <summary><c>N.ToString()</c>: a member of the value, and not a static member of the type parameter.</summary>
    private static void QualifierPostfix(object __instance, IResolveContext resolveContext, ref IQualifierWithTypeElement __result)
    {
        try
        {
            if (FindValueType((IReferenceExpression)__instance) is not null)
            {
                __result = new ExpressionQualifier((IReferenceExpression)__instance, resolveContext);
            }
        }
        catch (Exception e) when (IsSwallowed(e))
        {
        }
    }
}

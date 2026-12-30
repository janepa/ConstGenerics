using System;
using System.Collections.Generic;
using System.Linq;
using JetBrains.ReSharper.Feature.Services.CodeCompletion.Infrastructure;
using JetBrains.ReSharper.Feature.Services.CodeCompletion.Infrastructure.LookupItems;
using JetBrains.ReSharper.Feature.Services.CSharp.CodeCompletion.Infrastructure;
using JetBrains.ReSharper.Psi;
using JetBrains.ReSharper.Psi.CSharp;
using JetBrains.ReSharper.Psi.CSharp.Impl.Tree;
using JetBrains.ReSharper.Psi.CSharp.DeclaredElements;
using JetBrains.ReSharper.Psi.CSharp.Tree;
using JetBrains.ReSharper.Psi.ExtensionsAPI.Resolve;
using JetBrains.ReSharper.Psi.Resolve;
using JetBrains.ReSharper.Psi.Tree;
using JetBrains.ReSharper.Psi.Util;

namespace ConstGenerics.Rider;

// Buffer<byte, 256> is the type Buffer<byte, Int<Hex<D1, Hex<D0, Hex<D0, End>>>>>, as for the compiler
internal static partial class EnginePatches
{
    /// <summary>The expression that <see cref="ArgumentListPrefix"/> has put into the usage of a type.</summary>
    public static ICSharpExpression? FindExpression(ITypeUsage usage) => (usage as IUserTypeUsage)?.FirstChild as ICSharpExpression;

    /// <summary>
    /// The type that stands for a constant. It is converted to the type of the parameter here, because the constant knows its
    /// place in the list: all types in Rider's engine that contain it then have the right one.
    /// </summary>
    private static bool TypeUsagePrefix(ITypeUsage typeUsage, ref IType __result)
    {
        if (typeUsage is not IUserTypeUsage || typeUsage.Parent is not ITypeArgumentList list)
        {
            return true;
        }

        try
        {
            if (FindConstant(typeUsage) is not { } constant)
            {
                if (FindExpression(typeUsage) is null)
                {
                    return true;
                }

                __result = TypeFactory.CreateUnknownType(typeUsage);
                return false;
            }

            __result = FindTarget(list, list.TypeArgumentNodes.IndexOf(typeUsage)) is { } target && Constants.ConvertTo(typeUsage.GetPsiModule(), constant, target) is { } converted
                ? converted
                : constant;
            return false;
        }
        catch (Exception e) when (IsSwallowed(e))
        {
            return true;
        }
    }

    /// <summary>The type that stands for the constant that is written here, before its conversion. Null if it isn't a constant.</summary>
    public static IType? FindConstant(ITypeUsage usage)
    {
        ConstantValue? value;
        if (FindExpression(usage) is { } expression)
        {
            switch (expression.GetText())
            {
                case "null":
                    return Constants.Encode(usage.GetPsiModule(), Constants.Null);
                case "default":
                    return Constants.Encode(usage.GetPsiModule(), Constants.Default);
            }

            value = expression.ConstantValue;
        }
        else
        {
            value = usage is IUserTypeUsage { ScalarTypeName: { } name } ? ValueOf(name.Reference.Resolve().DeclaredElement) : null;
        }

        return value is null || value.IsErrorOrNonCompileTimeConstantValue() ? null
            : Constants.Encode(usage.GetPsiModule(), value.Value ?? Constants.Null, value.Type);
    }

    private static bool IsConstant(IDeclaredElement? element) => element is IField { IsConstant: true } or IField { IsEnumMember: true } or ILocalVariable { IsConstant: true };

    private static ConstantValue? ValueOf(IDeclaredElement? element) => element switch
    {
        IField { IsConstant: true } or IField { IsEnumMember: true } => ((IField)element).ConstantValue,
        ILocalVariable { IsConstant: true } local => local.ConstantValue,
        _ => null,
    };

    /// <summary>
    /// <c>Buffer&lt;byte, Limits.Max&gt;</c>: a name that is no type can be a constant. A type comes first, as for the compiler.
    /// </summary>
    private static void NamePostfix(object __instance, ref ResolveResultWithInfo __result)
    {
        try
        {
            if (__result.DeclaredElement is null && FindAsExpression(((IReference)__instance).GetTreeNode()) is { } expression)
            {
                ResolveResultWithInfo found = expression.Reference.Resolve();
                if (IsConstant(found.DeclaredElement))
                {
                    __result = found;
                }
            }
        }
        catch (Exception e) when (IsSwallowed(e))
        {
        }
    }

    /// <summary>The name of a type argument as if it were in an expression at the same place, or null if it can't be a constant.</summary>
    private static IReferenceExpression? FindAsExpression(ITreeNode node)
    {
        if (node is not IReferenceName { TypeArgumentList: null, Parent: IUserTypeUsage { Parent: ITypeArgumentList } } name
            || !Package.IsUsedBy(name.GetPsiModule())
            || CSharpElementFactory.GetInstance(name, applyCodeFormatter: false).CreateExpressionAsIs(name.GetText()) is not IReferenceExpression expression)
        {
            return null;
        }

        ITreeNode? context = name;
        while (context is IReferenceName or IReferenceExpression or ITypeUsage or ITypeArgumentList)
        {
            context = context.Parent;
        }

        expression.SetResolveContextForSandBox(context ?? name, SandBoxContextType.Child);
        return expression;
    }

    /// <summary>Completion after <c>Buffer&lt;byte, </c> and <c>Buffer&lt;byte, Limits.</c> also lists constants, except where only a type fits.</summary>
    private static void CompletionPostfix(IReference __instance, ref ISymbolTable __result)
    {
        try
        {
            if (__instance.GetTreeNode() is { Parent: ITypeUsage { Parent: ITypeArgumentList list } usage } name
                && (FindParameter(list, list.TypeArgumentNodes.IndexOf(usage)) is not { } parameter || FindType(parameter) is not null)
                && FindAsExpression(name) is { Reference: ICompletableReference reference })
            {
                __result = __result.Merge(reference.GetCompletionSymbolTable().Filter(new ConstantFilter()));
            }
        }
        catch (Exception e) when (IsSwallowed(e))
        {
        }
    }

    /// <summary>Two of Rider's rules take everything out of the list there that isn't a type.</summary>
    private static bool KeepConstantsPrefix(CSharpCodeCompletionContext context, IItemsCollector collector)
    {
        try
        {
            if (context.UnterminatedContext.TreeNode is not { } node || node.GetContainingNode<ITypeArgumentList>() is null || !Package.IsUsedBy(node.GetPsiModule()))
            {
                return true;
            }

            foreach (ILookupItem item in collector.Items.ToList())
            {
                if (item.GetPreferredDeclaredElement()?.Element is { } element and (ITypeOwner or IMethod or IEvent or ILocalFunction) && !IsConstant(element))
                {
                    collector.Remove(item);
                }
            }

            return false;
        }
        catch (Exception e) when (IsSwallowed(e))
        {
            return true;
        }
    }

    private sealed class ConstantFilter : SimpleSymbolInfoFilter
    {
        public override ResolveErrorType ErrorType => ResolveErrorType.NOT_RESOLVED;

        public override bool Accepts(ISymbolInfo info) => IsConstant(info.GetDeclaredElement());
    }

    /// <summary>
    /// The same for <c>Max</c>, which Rider resolves in another way. It also does this with <c>Limits.Max</c>, to find out whether
    /// the <c>Limits</c> is needed.
    /// </summary>
    private static void SimpleNamePostfix(IReference __instance, ref ResolveResultWithInfo __result)
    {
        if (__instance.GetTreeNode() is IReferenceName { Qualifier: null })
        {
            NamePostfix(__instance, ref __result);
        }
    }

    /// <summary>The type <c>int</c> of the parameter <c>int N</c> that an argument is for, or null if that is an ordinary one, or not known.</summary>
    public static IType? FindTarget(ITypeArgumentList list, int index) => FindParameter(list, index) is { } parameter ? FindTarget(list, parameter) : null;

    public static IType? FindTarget(ITypeArgumentList list, ITypeParameter parameter)
    {
        // class Container<T, T Value>: the type is another argument
        IType? type = FindType(parameter);
        return type?.GetTypeElement() is ITypeParameter other && Equals(other.Owner, parameter.Owner) && other.Index < list.TypeArgumentNodes.Count
            ? CSharpTypeFactory.CreateType(list.TypeArgumentNodes[other.Index])
            : type;
    }

    /// <summary>
    /// The parameter that an argument is for. It only looks at names and the number of arguments: Rider asks for the arguments
    /// while it finds out which type or method the name means.
    /// </summary>
    public static ITypeParameter? FindParameter(ITypeArgumentList list, int index)
    {
        int count = list.TypeArgumentNodes.Count;
        (string? name, ISymbolTable? symbols) = list.Parent switch
        {
            IReferenceName { Reference: ReferenceNameStub.ReferenceNameReference reference } => (reference.GetName(), reference.GetReferenceSymbolTable(useReferenceName: true)),
            IReferenceExpression { Reference: ReferenceExpressionReference reference } => (reference.GetName(), reference.GetReferenceSymbolTable(useReferenceName: true)),
            _ => default((string?, ISymbolTable?)),
        };
        if (name is null || symbols is null || index < 0)
        {
            return null;
        }

        IEnumerable<ITypeParameter> parameters = symbols.GetSymbolInfos(name).Select(symbol => symbol.GetDeclaredElement()).OfType<ITypeParametersOwner>()
            .Where(owner => owner.TypeParameters.Count == count).Select(owner => owner.TypeParameters[index]);
        ITypeParameter? first = null;
        foreach (ITypeParameter parameter in parameters)
        {
            first ??= parameter;
            if (FindType(parameter) is not null)
            {
                return parameter; // of several methods with the same name, one that takes a constant
            }
        }

        return first;
    }
}

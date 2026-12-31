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

            __result = FindTarget(list, list.TypeArgumentNodes.IndexOf(typeUsage), constant) is { } target && Constants.ConvertTo(typeUsage.GetPsiModule(), constant, target) is { } converted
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
            if (value.IsErrorOrNonCompileTimeConstantValue())
            {
                return Calculations.FromExpression(expression) is { } calculation ? Calculations.Write(usage.GetPsiModule(), calculation) : null;
            }
        }
        else if (usage is IUserTypeUsage { ScalarTypeName: { } name })
        {
            IDeclaredElement? element = FindInBaseList(name);
            ISubstitution substitution = EmptySubstitution.INSTANCE;
            if (element is null)
            {
                (element, substitution) = name.Reference.Resolve().Result;
            }

            value = ValueOf(element);
            if (value is not null && value.IsErrorOrNonCompileTimeConstantValue())
            {
                return Calculations.FromConstant(element, substitution, usage.GetPsiModule()) is { } calculation ? Calculations.Write(usage.GetPsiModule(), calculation) : null;
            }
        }
        else
        {
            return null;
        }

        return value is null ? null
            : Constants.Encode(usage.GetPsiModule(), value.Value ?? Constants.Null, value.Type);
    }

    /// <summary>
    /// The constant in <c>class A : Buffer&lt;int, A.K&gt;</c>. Rider would look for <c>K</c> in the base types of <c>A</c> too, which
    /// it's just finding out, and then <c>A</c> would have none.
    /// </summary>
    private static IField? FindInBaseList(IReferenceName name) =>
        name.Qualifier is { } qualifier && name.GetContainingNode<IExtendsList>() is not null && qualifier.Reference.Resolve().DeclaredElement is ITypeElement type
            ? type.GetMembers().OfType<IField>().FirstOrDefault(field => field.ShortName == name.ShortName && IsConstant(field))
            : null;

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
            if (__result.DeclaredElement is not null)
            {
                return;
            }

            ITreeNode node = ((IReference)__instance).GetTreeNode();
            if (node is IReferenceName { Parent: IUserTypeUsage { Parent: ITypeArgumentList } } name && Package.IsUsedBy(name.GetPsiModule()) && FindInBaseList(name) is { } constant)
            {
                __result = new ResolveResultWithInfo(new SimpleResolveResult(constant), ResolveErrorType.OK);
            }
            else if (FindAsExpression(node) is { } expression)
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
            || ParseExpression(name) is not IReferenceExpression expression)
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

    /// <summary>The same code as an expression. It isn't in the file, so the parser wouldn't know that it can have constants: <c>Buffer&lt;byte, 5&gt;.Max</c>.</summary>
    private static ICSharpExpression ParseExpression(ITreeNode name)
    {
        bool before = _isParsingAgain;
        _isParsingAgain = true;
        try
        {
            return CSharpElementFactory.GetInstance(name, applyCodeFormatter: false).CreateExpressionAsIs(name.GetText());
        }
        finally
        {
            _isParsingAgain = before;
        }
    }

    /// <summary>Completion after <c>Buffer&lt;byte, </c> and <c>Buffer&lt;byte, Limits.</c> also lists constants, except where only a type fits.</summary>
    private static void CompletionPostfix(IReference __instance, ref ISymbolTable __result)
    {
        try
        {
            if (__instance.GetTreeNode() is { Parent: ITypeUsage { Parent: ITypeArgumentList list } usage } name
                && (FindParameter(list, list.TypeArgumentNodes.IndexOf(usage), null) is not { } parameter || FindType(parameter.Parameter) is not null)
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
    public static IType? FindTarget(ITypeArgumentList list, int index, IType constant) =>
        FindParameter(list, index, constant) is { } found ? FindTarget(list, found.Parameter, found.Substitution) : null;

    /// <param name="substitution">For a member of <c>Container&lt;int&gt;</c>, what its <c>T</c> is.</param>
    public static IType? FindTarget(ITypeArgumentList list, ITypeParameter parameter, ISubstitution substitution)
    {
        // class Container<T, T Value>: the type is another argument
        IType? type = FindType(parameter);
        return type?.GetTypeElement() is ITypeParameter other && FindTypeUsage(other) is null && Equals(other.Owner, parameter.Owner) && other.Index < list.TypeArgumentNodes.Count
            ? CSharpTypeFactory.CreateType(list.TypeArgumentNodes[other.Index])
            : type is null ? null : substitution.Apply(type);
    }

    /// <summary>
    /// The parameter that an argument is for. It only looks at names and the number of arguments: Rider asks for the arguments
    /// while it finds out which type or method the name means.
    /// </summary>
    /// <param name="constant">The argument, if it is one. Of several methods with the same name, it is for one that it fits.</param>
    public static (ITypeParameter Parameter, ISubstitution Substitution)? FindParameter(ITypeArgumentList list, int index, IType? constant)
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

        (ITypeParameter, ISubstitution)? first = null, firstConstant = null;
        foreach (ISymbolInfo symbol in symbols.GetSymbolInfos(name))
        {
            if (symbol.GetDeclaredElement() is not ITypeParametersOwner { TypeParameters: { } parameters } || parameters.Count != count)
            {
                continue;
            }

            (ITypeParameter Parameter, ISubstitution Substitution) found = (parameters[index], symbol.GetSubstitution());
            first ??= found;
            if (FindTarget(list, found.Parameter, found.Substitution) is { } target)
            {
                firstConstant ??= found;
                if (constant is null || Constants.ConvertTo(list.GetPsiModule(), constant, target) is not null)
                {
                    return found;
                }
            }
        }

        return firstConstant ?? first;
    }
}

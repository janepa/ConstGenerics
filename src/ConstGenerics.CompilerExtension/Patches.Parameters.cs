using System;
using System.Collections.Immutable;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Symbols;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Binder = Microsoft.CodeAnalysis.CSharp.Binder;
using SyntaxFactory = Microsoft.CodeAnalysis.CSharp.SyntaxFactory;

namespace ConstGenerics;

// class Buffer<T, int Size> { int Length => Size; }  compiles as
// class Buffer<T, Size> where Size : struct, IConst<int> { int Length => Size.Value; }
internal static partial class Patches
{
    /// <summary>Whether a type parameter is declared as <c>int N</c>.</summary>
    private static bool IsConstant(TypeParameterSyntax syntax) =>
        syntax.VarianceKeyword.Kind() is not (SyntaxKind.None or SyntaxKind.InKeyword or SyntaxKind.OutKeyword);

    /// <summary>The declaration <c>int N</c> of a type parameter, or null if it's an ordinary one, or in a compiled library.</summary>
    private static TypeParameterSyntax? FindDeclaration(TypeParameterSymbol parameter) =>
        parameter.DeclaringSyntaxReferences.Select(reference => reference.GetSyntax()).OfType<TypeParameterSyntax>().FirstOrDefault(IsConstant);

    /// <summary>For a parameter <c>int N</c>, the type <c>int</c> of its constraint. This also works for a compiled library.</summary>
    private static TypeSymbol? FindConstraint(TypeParameterSymbol parameter)
    {
        foreach (TypeWithAnnotations constraint in parameter.ConstraintTypesNoUseSiteDiagnostics)
        {
            if (Constants.IsInterface(constraint.Type, out TypeSymbol type))
            {
                return type;
            }
        }

        return null;
    }

    /// <summary>The type <c>int</c> of <c>int N</c>. It may be another type parameter: <c>class Container&lt;T, T Value&gt;</c>.</summary>
    private static TypeSymbol BindParameterType(Binder binder, TypeParameterSyntax syntax) =>
        binder.BindType(SyntaxFactory.ParseTypeName(syntax.VarianceKeyword.Text), BindingDiagnosticBag.Discarded, basesBeingResolved: null, suppressUseSiteDiagnostics: false).Type;

    private static TypeWithAnnotations MakeConstraint(AssemblySymbol library, Binder binder, TypeParameterSyntax syntax) =>
        TypeWithAnnotations.Create(Constants.MakeInterface(library, BindParameterType(binder, syntax)));

    // ---- The constraint: where N : struct, IConst<int>

    private static void AddConstraints(Binder __instance, TypeParameterListSyntax typeParameterList, ref ImmutableArray<TypeParameterConstraintClause> __result)
    {
        SeparatedSyntaxList<TypeParameterSyntax> parameters = typeParameterList.Parameters;
        if (!parameters.Any(IsConstant) || Constants.FindLibrary(__instance.Compilation) is not { } library)
        {
            return;
        }

        for (int i = 0; i < parameters.Count && i < __result.Length; i++)
        {
            TypeParameterConstraintClause clause = __result[i];
            if (IsConstant(parameters[i]) && !clause.ConstraintTypes.Any(type => Constants.IsInterface(type.Type, out _)))
            {
                __result = __result.SetItem(i, TypeParameterConstraintClause.Create(
                    clause.Constraints | TypeParameterConstraintKind.ValueType,
                    clause.ConstraintTypes.Add(MakeConstraint(library, __instance, parameters[i]))));
            }
        }
    }

    private static void AddMethodConstraintTypes(Binder withTypeParametersBinder, TypeParameterListSyntax? typeParameterList, ref ImmutableArray<ImmutableArray<TypeWithAnnotations>> __result)
    {
        if (typeParameterList is not { Parameters: var parameters } || !parameters.Any(IsConstant) || Constants.FindLibrary(withTypeParametersBinder.Compilation) is not { } library)
        {
            return;
        }

        ImmutableArray<TypeWithAnnotations>[] types = __result.IsDefaultOrEmpty
            ? Enumerable.Repeat(ImmutableArray<TypeWithAnnotations>.Empty, parameters.Count).ToArray()
            : __result.ToArray();
        for (int i = 0; i < parameters.Count; i++)
        {
            if (IsConstant(parameters[i]) && !types[i].Any(type => Constants.IsInterface(type.Type, out _)))
            {
                types[i] = types[i].Add(MakeConstraint(library, withTypeParametersBinder, parameters[i]));
            }
        }

        __result = types.ToImmutableArray();
    }

    private static void AddMethodConstraintKinds(TypeParameterListSyntax? typeParameterList, ref ImmutableArray<TypeParameterConstraintKind> __result)
    {
        if (typeParameterList is not { Parameters: var parameters } || !parameters.Any(IsConstant))
        {
            return;
        }

        TypeParameterConstraintKind[] kinds = __result.IsDefaultOrEmpty ? new TypeParameterConstraintKind[parameters.Count] : __result.ToArray();
        for (int i = 0; i < parameters.Count; i++)
        {
            if (IsConstant(parameters[i]))
            {
                kinds[i] |= TypeParameterConstraintKind.ValueType;
            }
        }

        __result = kinds.ToImmutableArray();
    }

    // ---- The value: N in an expression is N.Value

    private static void ReadParameter(Binder __instance, SimpleNameSyntax node, BindingDiagnosticBag diagnostics, ref BoundExpression __result)
    {
        if (__result is not BoundTypeExpression { Type: TypeParameterSymbol parameter } || FindDeclaration(parameter) is null)
        {
            return;
        }

        foreach (TypeWithAnnotations constraint in parameter.ConstraintTypesNoUseSiteDiagnostics)
        {
            if (Constants.IsInterface(constraint.Type, out _))
            {
                var value = (PropertySymbol)((NamedTypeSymbol)constraint.Type).GetMembers("Value").Single();
                __result = __instance.BindPropertyAccess(node, __result, value, diagnostics, LookupResultKind.Viable, hasErrors: false);
                return;
            }
        }

        if (MissingLibrary.Check(__instance.Compilation, diagnostics, node.Location))
        {
            __result = new BoundBadExpression(node, LookupResultKind.Empty, ImmutableArray<Symbol?>.Empty, ImmutableArray<BoundExpression>.Empty, __instance.CreateErrorType());
        }
    }
}

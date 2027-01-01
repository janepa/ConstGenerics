using System;
using System.Collections.Generic;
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
    /// <summary>
    /// The parameters whose type is being looked for. In <c>class Next&lt;Color C&gt; : Paint&lt;C + 1&gt;</c>, C# looks for <c>Color</c> in the
    /// base class too, and to find that one it needs the type of <c>C</c>. The second time, it's only looked for outside of the class.
    /// </summary>
    [ThreadStatic]
    private static HashSet<TypeParameterSyntax>? s_boundParameters;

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
    private static TypeSymbol BindParameterType(Binder binder, TypeParameterSyntax syntax, BindingDiagnosticBag? diagnostics = null)
    {
        TypeSyntax name = SyntaxFactory.ParseTypeName(syntax.VarianceKeyword.Text);
        while (true)
        {
            TypeSymbol type = Bind(BindingDiagnosticBag.Discarded);
            if (type is TypeParameterSymbol parameter && FindDeclaration(parameter) is not null && binder.Next is { } next)
            {
                binder = next; // class Pixel<Color Color>: a constant isn't a type, so it can't be this one
                continue;
            }

            return diagnostics is null ? type : Bind(diagnostics);
        }

        TypeSymbol Bind(BindingDiagnosticBag found)
        {
            HashSet<TypeParameterSyntax> parameters = s_boundParameters ??= [];
            if (!parameters.Add(syntax))
            {
                return FindOuterBinder().BindType(name, found, basesBeingResolved: null, suppressUseSiteDiagnostics: false).Type;
            }

            try
            {
                return binder.BindType(name, found, basesBeingResolved: null, suppressUseSiteDiagnostics: false).Type;
            }
            finally
            {
                parameters.Remove(syntax);
            }
        }

        Binder FindOuterBinder()
        {
            Binder outer = binder;
            while (binder.ContainingType is { } owner && outer.Next is { } next && ReferenceEquals(outer.ContainingType, owner))
            {
                outer = next;
            }

            return outer;
        }
    }

    /// <summary>For <c>T Value</c>, the place of the type parameter <c>T</c> in the same list, or -1.</summary>
    private static int FindSibling(ImmutableArray<TypeParameterSymbol> parameters, TypeParameterSyntax declaration)
    {
        for (int i = 0; i < parameters.Length; i++)
        {
            if (parameters[i].Name == declaration.VarianceKeyword.ValueText && FindDeclaration(parameters[i]) is null)
            {
                return i;
            }
        }

        return -1;
    }

    /// <summary><c>IConst&lt;T&gt;</c>. That of <c>null</c> is <c>IConst&lt;T?&gt;</c>, so C# finds out by itself when there has to be a warning.</summary>
    private static TypeWithAnnotations MakeConstraint(AssemblySymbol library, Binder binder, TypeParameterSyntax syntax)
    {
        Calculations.Exist = true;
        bool isNullableEnabled = binder.AreNullableAnnotationsEnabled(syntax.VarianceKeyword);
        return TypeWithAnnotations.Create(isNullableEnabled, Constants.Make(library, "IConst", TypeWithAnnotations.Create(isNullableEnabled, BindParameterType(binder, syntax))));
    }

    // ---- The constraint: where N : struct, IConst<int>

    private static void AddConstraints(Binder __instance, TypeParameterListSyntax typeParameterList, ref ImmutableArray<TypeParameterConstraintClause> __result)
    {
        TypeParameterSyntax?[] constants = FindConstants(__instance, typeParameterList);
        if (constants.All(static constant => constant is null) || Constants.FindLibrary(__instance.Compilation) is not { } library)
        {
            return;
        }

        for (int i = 0; i < constants.Length && i < __result.Length; i++)
        {
            TypeParameterConstraintClause clause = __result[i];
            if (constants[i] is { } constant && !clause.ConstraintTypes.Any(type => Constants.IsInterface(type.Type, out _)))
            {
                // Another part of the class may be in a file with other using directives.
                Binder binder = constant.Parent == typeParameterList ? __instance : __instance.Compilation.GetBinder(constant);
                __result = __result.SetItem(i, TypeParameterConstraintClause.Create(
                    clause.Constraints | TypeParameterConstraintKind.ValueType,
                    clause.ConstraintTypes.Add(MakeConstraint(library, binder, constant))));
            }
        }
    }

    /// <summary>
    /// The declarations <c>int N</c> in a list, and null for other parameters. One part of a partial class is enough to say that <c>N</c> is
    /// an <c>int</c>, as with other constraints. A source generator that doesn't know constants writes <c>partial class Buffer&lt;T, Size&gt;</c>.
    /// </summary>
    private static TypeParameterSyntax?[] FindConstants(Binder binder, TypeParameterListSyntax list)
    {
        TypeParameterSyntax?[] constants = [.. list.Parameters.Select(parameter => IsConstant(parameter) ? parameter : null)];
        if (list.Parent is TypeDeclarationSyntax && binder.ContainingMemberOrLambda is NamedTypeSymbol { DeclaringSyntaxReferences: { Length: > 1 } parts })
        {
            foreach (TypeParameterListSyntax other in FindParameterLists(parts))
            {
                for (int i = 0; i < constants.Length && i < other.Parameters.Count; i++)
                {
                    constants[i] ??= IsConstant(other.Parameters[i]) && other.Parameters[i].Identifier.ValueText == list.Parameters[i].Identifier.ValueText ? other.Parameters[i] : null;
                }
            }
        }

        return constants;
    }

    private static IEnumerable<TypeParameterListSyntax> FindParameterLists(ImmutableArray<SyntaxReference> parts) =>
        parts.Select(part => (part.GetSyntax() as TypeDeclarationSyntax)?.TypeParameterList).OfType<TypeParameterListSyntax>();

    /// <summary>Whether the parts of a partial class only differ in that some say <c>int N</c> and others <c>N</c>.</summary>
    private static bool OnlyLeaveOutConstants(NamedTypeSymbol type)
    {
        TypeParameterListSyntax[] lists = [.. FindParameterLists(type.DeclaringSyntaxReferences)];
        return Enumerable.Range(0, type.Arity).All(i =>
        {
            TypeParameterSyntax[] parameters = [.. lists.Select(list => list.Parameters[i])];
            string[] keywords = [.. parameters.Select(parameter => parameter.VarianceKeyword.ValueText).Distinct()];
            return parameters.All(parameter => parameter.Identifier.ValueText == parameters[0].Identifier.ValueText)
                && (keywords.Length == 1 || (keywords.Length == 2 && keywords.Contains("") && parameters.All(parameter => IsConstant(parameter) || parameter.VarianceKeyword.IsKind(SyntaxKind.None))));
        });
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

    /// <summary>Reports a type that doesn't exist, and one that isn't that of the method which this one overrides or implements.</summary>
    private static void CheckParameter(SourceTypeParameterSymbol __instance, BindingDiagnosticBag diagnostics)
    {
        try
        {
            if (diagnostics.DiagnosticBag is not { } bag)
            {
                return;
            }

            if (FindDeclaration(__instance) is not { } declaration)
            {
                return;
            }

            ImmutableArray<TypeParameterSymbol> parameters = __instance.ContainingSymbol is MethodSymbol method ? method.TypeParameters : ((NamedTypeSymbol)__instance.ContainingSymbol).TypeParameters;
            int sibling = FindSibling(parameters, declaration);
            var found = BindingDiagnosticBag.GetInstance(withDiagnostics: true, withDependencies: false);
            TypeSymbol type = sibling >= 0 ? parameters[sibling] : BindParameterType(__instance.ContainingSymbol is LocalFunctionSymbol function ? function.ScopeBinder : __instance.DeclaringCompilation.GetBinder(declaration), declaration, found);
            Location location = declaration.VarianceKeyword.GetLocation();
            foreach (Diagnostic diagnostic in found.DiagnosticBag!.AsEnumerable())
            {
                bag.Add(diagnostic.WithLocation(location));
            }

            found.Free();
            if (__instance.ContainingSymbol is MethodSymbol { IsOverride: true } or MethodSymbol { ExplicitInterfaceImplementations.IsDefaultOrEmpty: false }
                && Constants.FindLibrary(__instance.DeclaringCompilation) is not null)
            {
                TypeSymbol? original = FindConstraint(__instance);
                if (original is null || !type.IsErrorType() && !TypeSymbol.Equals(type, original, TypeCompareKind.AllIgnoreOptions))
                {
                    bag.Add(Diagnostic.Create(Diagnostics.WrongConstant, location, $"'{__instance.Name}' is {(original is null ? "a type" : $"a constant of type '{Show(original)}'")} in the method that this one overrides or implements"));
                }
            }
        }
        catch (Exception e) when (CompilerExtension.IsSwallowed(e))
        {
        }
    }

    // ---- The value: N in an expression is N.Value

    /// <summary>
    /// The <c>N</c> of <c>Buffer&lt;int, N + 1&gt; Grow&lt;int N&gt;()</c>. In expressions outside of a body, C# doesn't look for the type parameters of
    /// methods, and it needs to know the parameters of a primary constructor already.
    /// </summary>
    private static bool FindParameter(Binder __instance, SimpleNameSyntax node, ref BoundExpression __result)
    {
        if (!s_isInArgument || node is not IdentifierNameSyntax || __instance.IsInMethodBody
            || __instance.BindNamespaceOrTypeOrAliasSymbol(node, BindingDiagnosticBag.Discarded, basesBeingResolved: null!, suppressUseSiteDiagnostics: true).Symbol is not TypeParameterSymbol parameter
            || FindDeclaration(parameter) is null)
        {
            return true;
        }

        for (NamedTypeSymbol? type = __instance.ContainingType; type is not null && parameter.ContainingSymbol is NamedTypeSymbol owner && !ReferenceEquals(type, owner); type = type.ContainingType)
        {
            if (!type.GetMembers(node.Identifier.ValueText).IsEmpty)
            {
                return true;
            }
        }

        __result = BoundNodes.Make<BoundTypeExpression>(node, /* aliasOpt: */ null, parameter);
        return false;
    }

    private static void ReadParameter(Binder __instance, SimpleNameSyntax node, BindingDiagnosticBag diagnostics, ref BoundExpression __result)
    {
        if (__result is not BoundTypeExpression { Type: TypeParameterSymbol parameter } || FindDeclaration(parameter) is not { } declaration)
        {
            return;
        }

        if (FindInterface() is { } constraint)
        {
            var value = (PropertySymbol)constraint.GetMembers("Value").Single();
            __result = __instance.BindPropertyAccess(node, __result, value, diagnostics, LookupResultKind.Viable, hasErrors: false);
            return;
        }

        if (MissingLibrary.Check(__instance.Compilation, diagnostics, node.Location))
        {
            __result = __instance.BadExpression(node);
        }

        NamedTypeSymbol? FindInterface()
        {
            // In where T : Matrix<N + 1>, C# is just finding out the constraints. To ask for them here would never end.
            var function = parameter.ContainingSymbol as LocalFunctionSymbol;
            if (s_isInArgument && (function is not null || !__instance.IsInMethodBody))
            {
                if (Constants.FindLibrary(__instance.Compilation) is not { } library)
                {
                    return null; // an editor adds the libraries one after another
                }

                if (function is not null)
                {
                    int sibling = FindSibling(function.TypeParameters, declaration);
                    return Constants.Make(library, "IConst", sibling >= 0 ? function.TypeParameters[sibling] : BindParameterType(function.ScopeBinder, declaration));
                }

                return (NamedTypeSymbol)MakeConstraint(library, __instance.Compilation.GetBinder(declaration), declaration).Type;
            }

            return parameter.ConstraintTypesNoUseSiteDiagnostics.Select(type => type.Type).FirstOrDefault(type => Constants.IsInterface(type, out _)) as NamedTypeSymbol;
        }
    }

    // ---- In an expression tree: q.Where(x => x.Status == N)

    /// <summary>Whether this is the <c>N.Value</c> that <see cref="ReadParameter"/> has made of an <c>N</c>.</summary>
    internal static bool IsParameterValue(BoundPropertyAccess node) =>
        node is { ReceiverOpt: BoundTypeExpression { Type: TypeParameterSymbol }, PropertySymbol.ContainingType: { } type } && Constants.IsInterface(type, out _);

    /// <summary>C# doesn't allow static abstract members there. But <see cref="ReadInExpressionTree"/> will use another one.</summary>
    private static bool CheckPropertyAccess(DiagnosticsPass __instance, BoundPropertyAccess node, ref BoundNode? __result)
    {
        if (!__instance._inExpressionLambda || !IsParameterValue(node))
        {
            return true;
        }

        __result = null;
        return false;
    }

    /// <summary>Reads <c>N</c> as <c>Reader&lt;int, N&gt;.Value</c>, an ordinary static property.</summary>
    private static void ReadInExpressionTree(ref BoundPropertyAccess node)
    {
        if (!IsParameterValue(node))
        {
            return;
        }

        NamedTypeSymbol reader = Constants.MakeReader(node.PropertySymbol.ContainingAssembly, node.Type, node.ReceiverOpt!.Type!);
        node = node.Update(
            receiverOpt: null, node.InitialBindingReceiverIsSubjectToCloning, (PropertySymbol)reader.GetMembers("Value").Single(),
            node.AutoPropertyAccessorKind, node.ResultKind, node.Type);
    }
}

using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using JetBrains.Metadata.Reader.API;
using JetBrains.Metadata.Reader.Impl;
using JetBrains.ReSharper.Psi;
using JetBrains.ReSharper.Psi.Impl.Reflection2;
using CompiledParameter = JetBrains.ReSharper.Psi.Impl.reflection2.elements.Compiled.TypeParameter;

namespace ConstGenerics.Rider;

/// <summary>
/// Reads compiled libraries. There, a type with a calculation is an <c>object</c> with the modifier <c>Calculated&lt;the real type&gt;</c>,
/// and <c>class Longer&lt;int N> : Row&lt;N + 1></c> is <c>class Longer&lt;N, X> : Row&lt;X></c>. The compiled name of <c>X</c> is <c>&lt;N + 1></c>, and
/// its constraint has the calculation in a modifier. See <c>ExtraParameters.cs</c> of the compiler extension.
/// </summary>
internal static partial class EnginePatches
{
    private const char UnknownParameter = '!';

    /// <summary>How many extra parameters a compiled type has.</summary>
    private static readonly ConditionalWeakTable<ITypeElement, StrongBox<int>> ExtraParameters = new();

    // ---- The parameters of a type or a method

    /// <summary>The name <c>Longer`1</c> doesn't count the extra parameters.</summary>
    private static void CompiledNamePrefix(string shortName, ref int expectedTypeParametersCount)
    {
        if (shortName.LastIndexOf('`') is > 0 and var at && int.TryParse(shortName[(at + 1)..], out int count) && count < expectedTypeParametersCount)
        {
            expectedTypeParametersCount = count;
        }
    }

    private static void CompiledTypeConstructorPostfix(CompiledTypeElement __instance, ref IList<ITypeParameter> ___myTypeParameters)
    {
        int extra = ___myTypeParameters.Count(parameter => IsExtra(parameter.ShortName));
        if (extra > 0)
        {
            ___myTypeParameters = [.. ___myTypeParameters.Where(parameter => !IsExtra(parameter.ShortName))];
            ExtraParameters.Add(__instance, new StrongBox<int>(extra));
        }
    }

    private static void CompiledMethodConstructorPostfix(ref CompiledParameter[] ___myTypeParameters)
    {
        if (___myTypeParameters.Any(parameter => IsExtra(parameter.ShortName)))
        {
            ___myTypeParameters = [.. ___myTypeParameters.Where(parameter => !IsExtra(parameter.ShortName))];
        }
    }

    /// <summary>Rider keeps how many parameters each part of a name has: the type itself first, then the types around it.</summary>
    private static void CompiledTypeNamePrefix(ref IList<int>? typeParameterNumberFromReflection, IMetadataTypeInfo? typeHint)
    {
        try
        {
            if (typeParameterNumberFromReflection is null || typeHint is null || !HasExtra(typeHint))
            {
                return;
            }

            var numbers = new List<int>();
            for (IMetadataTypeInfo? type = typeHint; type is not null; type = type.DeclaringType)
            {
                numbers.Add(type.TypeParameters.Skip(type.DeclaringType?.TypeParameters.Length ?? 0).Count(parameter => !IsExtra(parameter.Name)));
            }

            typeParameterNumberFromReflection = numbers;
        }
        catch (Exception e) when (IsSwallowed(e))
        {
        }
    }

    // ---- Uses

    /// <summary><c>Longer&lt;5, 6></c> is <c>Longer&lt;5></c>.</summary>
    private static void CompiledArgumentsPrefix(ref IMetadataClassType classType)
    {
        try
        {
            IMetadataType[] arguments = classType.Arguments;
            IMetadataTypeParameter[] parameters = classType.Type.TypeParameters;
            IMetadataType[] own = parameters.Length == arguments.Length
                ? HasExtra(classType.Type) ? [.. arguments.Where((_, i) => !IsExtra(parameters[i].Name))] : arguments
                : parameters.Length > 0 && parameters.Length < arguments.Length ? arguments[..parameters.Length] : arguments; // Rider only has the name of the type
            if (own.Length < arguments.Length)
            {
                classType = MetadataTypeFactory.CreateClassType(classType.Type, own, classType.TypeModifiers, classType.Pinned);
            }
        }
        catch (Exception e) when (IsSwallowed(e))
        {
        }
    }

    /// <summary>The real type instead of the <c>object</c>, and <c>N + 1</c> instead of the extra parameter.</summary>
    private static void CompiledTypePrefix(ref IMetadataType type)
    {
        try
        {
            if (type is IMetadataTypeParameterReferenceType { TypeParameter: { } parameter } && IsExtra(parameter.Name))
            {
                type = parameter.TypeConstraints.Select(constraint => FindReal(constraint.Constraint)).FirstOrDefault(real => real is not null) ?? type;
            }
            else
            {
                type = FindReal(type) ?? type;
            }
        }
        catch (Exception e) when (IsSwallowed(e))
        {
        }

        static IMetadataType? FindReal(IMetadataType type) => type.TypeModifiers
            .Select(modifier => modifier is { Kind: MetadataModifierKind.Optional, Type: IMetadataClassType { Arguments: [{ } real], Type: { NamespaceName: "ConstGenerics", TypeName: "Calculated`1" } } } ? real : null)
            .FirstOrDefault(real => real is not null);
    }

    // ---- Which parameter is meant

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

    /// <summary>In a type inside of one with extra parameters, these come before its own.</summary>
    private static void ParameterIndexPostfix(ReflectionTypeBuilder __instance, IMetadataTypeParameterReferenceType typeParameterReferenceType, ref ReflectionType? __result)
    {
        try
        {
            if (typeParameterReferenceType.TypeParameter is { TypeOwner: { } owner } parameter && __result is ReflectionTypeParameterType found
                && owner.TypeParameters.Take(found.Index).Count(other => IsExtra(other.Name)) is > 0 and var before)
            {
                __result = __instance.myCache.AddType(new ReflectionTypeParameterType(found.Name, found.Index - before, found.Owner, __instance.BuildTypeModifiers(typeParameterReferenceType)));
            }
        }
        catch (Exception e) when (IsSwallowed(e))
        {
        }
    }

    /// <summary>The type parameter belongs to the type with the member that Rider reads.</summary>
    private static void CompiledParameterPostfix(ReflectionTypeParameterType typeParameterType, ITypeMember? ___myContext, ref ITypeParameter? ___myTypeParameter, ref ITypeParameter? __result)
    {
        if (typeParameterType.Name.StartsWith(UnknownParameter) && (___myContext as ITypeElement ?? ___myContext?.ContainingType) is { } type)
        {
            ___myTypeParameter = __result = type.GetTypeParameterByGlobalIndex(WithoutExtra(type, typeParameterType.Index));
        }
    }

    private static int WithoutExtra(ITypeElement type, int index)
    {
        var types = new Stack<ITypeElement>();
        for (ITypeElement? container = type; container is not null; container = container.GetContainingType())
        {
            types.Push(container);
        }

        int before = 0, extra = 0;
        foreach (ITypeElement container in types)
        {
            before += container.TypeParametersCount;
            if (index < before + extra)
            {
                break;
            }

            extra += ExtraParameters.TryGetValue(container, out StrongBox<int>? count) ? count.Value : 0;
        }

        return index - extra;
    }

    private static bool IsExtra(string name) => name.StartsWith('<') && name.EndsWith('>');

    private static bool HasExtra(IMetadataTypeInfo type) => type.TypeParameters.Any(parameter => IsExtra(parameter.Name));
}

using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Runtime.CompilerServices;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Emit;
using Microsoft.CodeAnalysis.CSharp.Symbols;
using Microsoft.CodeAnalysis.Emit;

namespace ConstGenerics;

// class Longer<int N> : Row<N + 1> is written as class Longer<N, X> : Row<X>. See ExtraParameters.
internal static partial class Emission
{
    private static readonly ConditionalWeakTable<ExtraParameter, AddedTypeParameter> TypeParameters = new();

    private static IEnumerable<Patches.Patch> GetExtraParameterPatches() =>
    [
        new(typeof(NamedTypeSymbol), "Microsoft.Cci.ITypeDefinition.get_GenericParameters", postfix: nameof(AddTypeParameters), from: typeof(Emission)),
        new(typeof(NamedTypeSymbol), "Microsoft.Cci.ITypeDefinition.get_GenericParameterCount", postfix: nameof(CountTypeParameters), from: typeof(Emission)),
        new(typeof(NamedTypeSymbol), "Microsoft.Cci.INamedTypeReference.get_GenericParameterCount", postfix: nameof(CountTypeParameters), from: typeof(Emission)),
        new(typeof(NamedTypeSymbol), "Microsoft.Cci.INamedTypeReference.get_MangleName", postfix: nameof(HasNoSuffix), from: typeof(Emission)),
        new(typeof(NamedTypeSymbol), "Microsoft.Cci.INamedTypeReference.get_AssociatedFileIdentifier", postfix: nameof(HasNoFileIdentifier), from: typeof(Emission)),
        new(typeof(NamedTypeSymbol), "Microsoft.Cci.INamedEntity.get_Name", postfix: nameof(WriteName), from: typeof(Emission)),
        new(typeof(NamedTypeSymbol), "Microsoft.Cci.IGenericTypeInstanceReference.GetGenericArguments", prefix: nameof(WriteArguments), from: typeof(Emission)),
        new(typeof(GenericTypeInstanceReference), "Microsoft.Cci.IGenericTypeInstanceReference.GetGenericArguments", prefix: nameof(WriteReferenceArguments), from: typeof(Emission)),
        new(typeof(SpecializedGenericNestedTypeInstanceReference), "Microsoft.Cci.IGenericTypeInstanceReference.GetGenericArguments", prefix: nameof(WriteReferenceArguments), from: typeof(Emission)),
        new(typeof(MethodSymbol), "Microsoft.Cci.IMethodDefinition.get_GenericParameters", postfix: nameof(AddMethodParameters), from: typeof(Emission)),
        new(typeof(MethodSymbol), "Microsoft.Cci.IMethodReference.get_GenericParameterCount", postfix: nameof(CountMethodParameters), from: typeof(Emission)),
        new(typeof(MethodReference), "Microsoft.Cci.IMethodReference.get_GenericParameterCount", postfix: nameof(CountReferenceParameters), from: typeof(Emission)),
        new(typeof(MethodSymbol), "Microsoft.Cci.IGenericMethodInstanceReference.GetGenericArguments", prefix: nameof(WriteMethodArguments), from: typeof(Emission)),
        new(typeof(GenericMethodInstanceReference), "Microsoft.Cci.IGenericMethodInstanceReference.GetGenericArguments", prefix: nameof(WriteMethodReferenceArguments), from: typeof(Emission)),
        new(typeof(SpecializedGenericMethodInstanceReference), "Microsoft.Cci.IGenericMethodInstanceReference.GetGenericArguments", prefix: nameof(WriteMethodReferenceArguments), from: typeof(Emission)),
        new(typeof(TypeParameterSymbol), "Microsoft.Cci.IGenericParameter.GetConstraints", postfix: nameof(WriteCalculation), from: typeof(Emission)),
        new(typeof(PEModuleBuilder), nameof(PEModuleBuilder.Translate), prefix: nameof(WriteExtraParameter), overload: m => m.GetParameters()[0].ParameterType == typeof(TypeSymbol), from: typeof(Emission)),
        new(typeof(AbstractTypeMap), nameof(AbstractTypeMap.SubstituteNamedType), postfix: nameof(MarkInHiddenMethod), overload: m => m.GetParameters().Length == 1, from: typeof(Emission)),
    ];

    // ---- Declarations

    private static AddedTypeParameter MakeTypeParameter(ExtraParameter parameter) => TypeParameters.GetValue(parameter, static parameter => new AddedTypeParameter(
        parameter.Owner, parameter.Ordinal, CompiledParameters.MakeName(Calculations.Display(parameter.Calculation)!),
        Constants.Make(parameter.Calculation.ContainingAssembly, "IConst", Calculations.TypeOf(parameter.Calculation))));

    private static void AddTypeParameters(NamedTypeSymbol __instance, ref IEnumerable<Microsoft.Cci.IGenericTypeParameter> __result)
    {
        if (ExtraParameters.Find(__instance) is { IsEmpty: false } extra)
        {
            __result = [.. __result, .. extra.Select(parameter => MakeTypeParameter(parameter).GetCciAdapter())];
        }
    }

    private static void AddMethodParameters(MethodSymbol __instance, ref IEnumerable<Microsoft.Cci.IGenericMethodParameter> __result)
    {
        if (__instance.Arity > 0 && ExtraParameters.Find(__instance) is { IsEmpty: false } extra)
        {
            __result = [.. __result, .. extra.Select(parameter => MakeTypeParameter(parameter).GetCciAdapter())];
        }
    }

    private static void CountTypeParameters(NamedTypeSymbol __instance, ref ushort __result)
    {
        if (__result > 0)
        {
            __result += (ushort)ExtraParameters.Find(__instance).Length;
        }
    }

    private static void CountMethodParameters(MethodSymbol __instance, ref ushort __result)
    {
        if (__result > 0)
        {
            __result += (ushort)ExtraParameters.Find(__instance).Length;
        }
    }

    private static void CountReferenceParameters(MethodReference __instance, ref ushort __result) => CountMethodParameters(__instance.UnderlyingMethod, ref __result);

    /// <summary>The compiled name stays <c>Longer`1</c>. So there can also be a <c>Longer&lt;N, M></c>, and other compilers can't use the type by mistake.</summary>
    private static void WriteName(NamedTypeSymbol __instance, ref string __result)
    {
        if (!ExtraParameters.Find(__instance).IsEmpty)
        {
            __result = MetadataHelpers.ComposeAritySuffixedMetadataName(__instance.Name, __instance.Arity, __instance.GetFileLocalTypeMetadataNamePrefix());
        }
    }

    private static void HasNoSuffix(NamedTypeSymbol __instance, ref bool __result) => __result = __result && ExtraParameters.Find(__instance).IsEmpty;

    private static void HasNoFileIdentifier(NamedTypeSymbol __instance, ref string? __result)
    {
        if (__result is not null && !ExtraParameters.Find(__instance).IsEmpty)
        {
            __result = null;
        }
    }

    /// <summary>The constraint <c>IConst&lt;int></c> has the calculation in a modifier, for the compiler that uses the library.</summary>
    private static void WriteCalculation(TypeParameterSymbol __instance, EmitContext context, ref IEnumerable<Microsoft.Cci.TypeReferenceWithAttributes> __result)
    {
        if (__instance is AddedTypeParameter { ContainingSymbol: not HiddenMethod } && ExtraParameters.Find(__instance.ContainingSymbol).FirstOrDefault(parameter => parameter.Ordinal == __instance.Ordinal) is { } extra)
        {
            Microsoft.Cci.TypeReferenceWithAttributes[] constraints = [.. __result];
            constraints[0] = new Microsoft.Cci.TypeReferenceWithAttributes(Signatures.Write(context, extra.KeptCalculation, constraints[0].TypeRef));
            __result = constraints;
        }
    }

    // ---- Uses

    private static bool WriteArguments(NamedTypeSymbol __instance, EmitContext context, ref ImmutableArray<Microsoft.Cci.ITypeReference> __result)
    {
        if (Constants.IsInLibrary(__instance) && (__instance.Name == "Calculated" || Kept.Is(__instance)))
        {
            // What is in a modifier has to be the same everywhere, so there are no extra parameters in it.
            __result = [.. Calculations.Arguments(__instance).Select(argument => Write(__instance.Name == "Calculated" ? Kept.Keep(argument) : argument))];
            return false;
        }

        if (__instance.Arity == 0 || ExtraParameters.Find(__instance).IsEmpty)
        {
            return true;
        }

        __result = [.. Calculations.Arguments(__instance).Concat(ExtraParameters.FindArguments(__instance)).Select(Write)];
        return false;

        Microsoft.Cci.ITypeReference Write(TypeSymbol type) => Translate(type, context);
    }

    private static bool WriteReferenceArguments(NamedTypeReference __instance, EmitContext context, ref ImmutableArray<Microsoft.Cci.ITypeReference> __result) =>
        WriteArguments(__instance.UnderlyingNamedType, context, ref __result);

    private static bool WriteMethodArguments(MethodSymbol __instance, EmitContext context, ref IEnumerable<Microsoft.Cci.ITypeReference> __result)
    {
        if (ExtraParameters.Find(__instance).IsEmpty)
        {
            return true;
        }

        __result = [.. __instance.TypeArgumentsWithAnnotations.Select(argument => argument.Type).Concat(ExtraParameters.FindArguments(__instance)).Select(type => Translate(type, context))];
        return false;
    }

    private static bool WriteMethodReferenceArguments(MethodReference __instance, EmitContext context, ref IEnumerable<Microsoft.Cci.ITypeReference> __result) =>
        WriteMethodArguments(__instance.UnderlyingMethod, context, ref __result);

    private static Microsoft.Cci.ITypeReference Translate(TypeSymbol type, EmitContext context) =>
        ((PEModuleBuilder)context.Module).Translate(type, (CSharpSyntaxNode?)context.SyntaxNode, context.Diagnostics);

    /// <summary>In <c>class Longer&lt;N, X></c>, <c>N + 1</c> is <c>X</c>.</summary>
    private static bool WriteExtraParameter(TypeSymbol typeSymbol, ref Microsoft.Cci.ITypeReference __result)
    {
        if (!Calculations.IsCalculation(typeSymbol) || Kept.Is(typeSymbol) || ExtraParameters.FindFor(typeSymbol) is not { } parameter)
        {
            return true;
        }

        __result = MakeTypeParameter(parameter).GetCciAdapter();
        return false;
    }

    // ---- Hidden methods

    /// <summary>
    /// In a <see cref="HiddenMethod"/>, a type such as <c>Longer&lt;M></c> needs a type parameter of that method for <c>M + 1</c>.
    /// </summary>
    private static void MarkInHiddenMethod(AbstractTypeMap __instance, ref NamedTypeSymbol? __result)
    {
        if (__result is { IsUnboundGenericType: false } && Calculations.Exist && HiddenMethod.Find(__instance) is not null)
        {
            __result = AddParametersOfHiddenMethod(__result, __instance);
        }
    }

    public static T AddParametersOfHiddenMethod<T>(T symbol, AbstractTypeMap map)
        where T : Symbol
    {
        // Longer<X1> can have found the parameter for X1 + 1 already. But it only finds it here: C# replaces X1 with a parameter of the class for a lambda later.
        return !ExtraParameters.Find(symbol).IsEmpty && !ExtraParameters.IsMarked(symbol)
            && (ExtraParameters.HasUnknown(symbol) || ExtraParameters.FindArguments(symbol).Any(static argument => HiddenMethod.Find(argument) is not null))
                ? ExtraParameters.Mark(symbol, ExtraParameters.FindArguments(symbol).Select(argument => map.SubstituteType(argument).Type))
                : symbol;
    }
}

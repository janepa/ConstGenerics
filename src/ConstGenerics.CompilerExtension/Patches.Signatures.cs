using System.Collections.Immutable;
using System.Linq;
using System.Reflection;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Symbols;
using Microsoft.CodeAnalysis.CSharp.Symbols.Metadata.PE;

namespace ConstGenerics;

// Compiled libraries: Matrix<Rows + 1> AddRow() has the return type 'object' there, with the real type in a modifier.
internal static partial class Patches
{
    private static readonly FieldInfo PropertyTypeField = typeof(PEPropertySymbol).GetField("_propertyTypeWithAnnotations", All)!;

    private static void BeforeReadingParameter(ref TypeSymbol type, ref ImmutableArray<ModifierInfo<TypeSymbol>> customModifiers, out TypeSymbol? __state)
    {
        __state = customModifiers.IsDefaultOrEmpty ? null : customModifiers.Select(modifier => Signatures.Read(modifier.Modifier)).FirstOrDefault(real => real is not null);
        if (__state is not null)
        {
            type = Signatures.Simplify(__state);
            customModifiers = default;
        }
    }

    private static void AfterReadingParameter(PEParameterSymbol __result, TypeSymbol? __state)
    {
        if (__state is not null)
        {
            Signatures.Add(__result, __state);
        }
    }

    private static void ReadPropertyType(PEPropertySymbol __result)
    {
        if (Signatures.Read(__result.TypeWithAnnotations.CustomModifiers) is { } real)
        {
            // The nullable annotations are the same as those of its getter.
            TypeWithAnnotations type = __result.GetMethod is { } get ? get.ReturnTypeWithAnnotations
                : __result.SetMethod is { } set ? set.Parameters[set.ParameterCount - 1].TypeWithAnnotations
                : TypeWithAnnotations.Create(Signatures.Simplify(real));
            PropertyTypeField.SetValue(__result, type);
        }
    }

    /// <summary>An event only works if its methods have the same type. Here, that is in their modifiers.</summary>
    private static bool CompareEventType(TypeSymbol eventType, PEMethodSymbol addMethod, PEMethodSymbol removeMethod, ref bool __result)
    {
        if (eventType.VisitType(static (part, _, _) => part is NamedTypeSymbol { Name: "Binary" or "Cast" or "Choice" } named && Constants.IsInLibrary(named), 0) is null)
        {
            return true;
        }

        Calculations.Exist = true;
        __result = IsMatch(addMethod) && IsMatch(removeMethod);
        return false;

        bool IsMatch(PEMethodSymbol method) => method.ParameterCount == 1 && TypeSymbol.Equals(method.Parameters[0].Type, eventType, TypeCompareKind.AllIgnoreOptions);
    }

    /// <summary>The type of a field, before the compiler reads which parts of it can be null.</summary>
    private static void ReadFieldType(ref TypeWithAnnotations metadataType, Symbol accessSymbol)
    {
        if (accessSymbol is PEFieldSymbol field && Signatures.Read(metadataType.CustomModifiers) is { } real)
        {
            if ((field._flags & FieldAttributes.Literal) != 0)
            {
                UnknownConstants.GetValue(field, _ => Signatures.Simplify(real));
                metadataType = metadataType.WithTypeAndModifiers(metadataType.Type, ImmutableArray<CustomModifier>.Empty);
            }
            else
            {
                metadataType = TypeWithAnnotations.Create(Signatures.Add(field, real), Microsoft.CodeAnalysis.CSharp.NullableAnnotation.Oblivious);
            }
        }
    }

    /// <summary>The value of a <c>const</c> such as <c>N + 1</c> isn't known. What is there is only for .NET.</summary>
    private static bool ReadFieldValue(PEFieldSymbol __instance, ref ConstantValue? __result)
    {
        if ((__instance._flags & FieldAttributes.Literal) == 0 || __instance.TypeWithAnnotations is var _ && !UnknownConstants.TryGetValue(__instance, out _))
        {
            return true;
        }

        __result = null;
        return false;
    }
}

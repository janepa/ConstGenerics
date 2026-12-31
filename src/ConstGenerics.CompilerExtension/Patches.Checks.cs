using System;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Symbols;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace ConstGenerics;

// Where Matrix<Rows + 1> can't be, because .NET has to know the type before any code runs
internal static partial class Patches
{
    private static void CheckDeclaration(SourceMemberContainerTypeSymbol __instance, BindingDiagnosticBag diagnostics)
    {
        if (!Calculations.Exist || diagnostics.DiagnosticBag is not { } bag)
        {
            return;
        }

        try
        {
            foreach (NamedTypeSymbol type in __instance.InterfacesNoUseSiteDiagnostics().Prepend(__instance.BaseTypeNoUseSiteDiagnostics))
            {
                if (Calculations.IsIn(type))
                {
                    ReportCalculation(bag, FindBase(type), type, "a base class or an interface");
                }
            }

            foreach (FieldSymbol field in __instance.GetMembers().OfType<FieldSymbol>())
            {
                if (IsUnknownStruct(field.Type))
                {
                    ReportCalculation(bag, field.AssociatedSymbol?.GetFirstLocation() ?? field.GetFirstLocation(), field.Type, "the type of a field or an auto-property, because it's a struct");
                }
            }
        }
        catch (Exception e) when (CompilerExtension.IsSwallowed(e))
        {
        }

        Location FindBase(NamedTypeSymbol type) => __instance.DeclaringSyntaxReferences
            .Select(reference => (reference.GetSyntax() as BaseTypeDeclarationSyntax)?.BaseList)
            .SelectMany(list => list?.Types ?? default)
            .FirstOrDefault(item => item.Type.DescendantNodesAndSelf().OfType<SimpleNameSyntax>().Any(name => name.Identifier.ValueText == type.Name))?
            .GetLocation() ?? __instance.GetFirstLocation();
    }

    private static void CheckCalls(CSharpCompilation compilation, BoundNode node, BindingDiagnosticBag diagnostics, MethodSymbol containingSymbol)
    {
        try
        {
            if (diagnostics.DiagnosticBag is { } bag && !node.HasErrors)
            {
                Recursion.Check(compilation, node, containingSymbol, bag);
            }
        }
        catch (Exception e) when (CompilerExtension.IsSwallowed(e))
        {
        }
    }

    private static void CheckConstraints(SourceTypeParameterSymbol parameter, DiagnosticBag bag)
    {
        foreach (TypeWithAnnotations constraint in parameter.ConstraintTypesNoUseSiteDiagnostics)
        {
            if (Calculations.IsIn(constraint.Type))
            {
                ReportCalculation(bag, parameter.GetFirstLocation(), constraint.Type, "a constraint");
            }
        }
    }

    /// <summary>The parameters of a primary constructor that the members use are fields. C# only knows which ones after it has compiled these.</summary>
    internal static void CheckCapturedParameters(MethodSymbol method, BindingDiagnosticBag diagnostics)
    {
        if (method is not SynthesizedPrimaryConstructor constructor || diagnostics.DiagnosticBag is not { } bag)
        {
            return;
        }

        foreach (ParameterSymbol parameter in constructor.GetCapturedParameters().Keys.Where(parameter => IsUnknownStruct(parameter.Type)))
        {
            ReportCalculation(bag, parameter.GetFirstLocation(), parameter.Type, "the type of a parameter that is used in the members of the type, because it's a struct");
        }
    }

    /// <summary>A field has to be as large as the struct, so .NET must know which one it is. For a class, it's always a reference.</summary>
    private static bool IsUnknownStruct(TypeSymbol type) => Calculations.IsIn(type) && !type.IsReferenceType;

    private static void ReportCalculation(DiagnosticBag bag, Location location, TypeSymbol type, string place) =>
        bag.Add(Diagnostic.Create(Diagnostics.Unsupported, location, $"'{type.ToDisplayString()}' has a calculated constant, so it can't be {place}"));
}

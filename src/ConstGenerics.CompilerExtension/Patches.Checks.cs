using System;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Symbols;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace ConstGenerics;

// What can't work with calculated constants in base classes and constraints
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
            if (ExtraParameters.IsEndless(__instance))
            {
                bag.Add(Diagnostic.Create(
                    Diagnostics.Endless, __instance.GetFirstLocation(),
                    $"'{__instance.ToDisplayString()}' never ends: its base types, constraints or fields use it again with other constants, and so on"));
            }

            foreach (MethodSymbol method in __instance.GetMembers().OfType<MethodSymbol>().Where(method => method.Arity > 0))
            {
                if (ExtraParameters.FindDifferent(method) is { } overridden)
                {
                    ReportDifference(bag, method, overridden);
                }
            }

            foreach (MethodSymbol method in __instance.AllInterfacesNoUseSiteDiagnostics.SelectMany(type => type.GetMembers()).OfType<MethodSymbol>().Where(method => method.Arity > 0 && !ExtraParameters.Find(method).IsEmpty))
            {
                if (__instance.FindImplementationForInterfaceMember(method) is MethodSymbol implementation && !implementation.IsExplicitInterfaceImplementation
                    && ReferenceEquals(implementation.ContainingType, __instance) && !ExtraParameters.CanImplement(implementation, method))
                {
                    ReportDifference(bag, implementation, method);
                }
            }
        }
        catch (Exception e) when (CompilerExtension.IsSwallowed(e))
        {
        }
    }

    /// <summary>In .NET, both must have the same number of type parameters, also of those that are only in the compiled code.</summary>
    private static void ReportDifference(DiagnosticBag bag, MethodSymbol method, MethodSymbol original) => bag.Add(Diagnostic.Create(
        Diagnostics.Unsupported, method.GetFirstLocation(),
        $"'{method.ToDisplayString()}' can't override or implement '{original.ToDisplayString()}': with these constants, there are fewer calculations in the constraints than there"));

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
}

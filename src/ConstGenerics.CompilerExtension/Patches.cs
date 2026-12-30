using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using HarmonyLib;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Symbols;
using Binder = Microsoft.CodeAnalysis.CSharp.Binder;
using LanguageParser = Microsoft.CodeAnalysis.CSharp.Syntax.InternalSyntax.LanguageParser;

namespace ConstGenerics;

/// <summary>
/// The patches, applied by <see cref="Apply"/>. Each file has those for one topic:
/// <list type="bullet">
/// <item><c>Patches.Parser.cs</c>: <c>int N</c> between the <c>&lt;&gt;</c> of a declaration, and constants between those of a use;</item>
/// <item><c>Patches.Parameters.cs</c>: <c>int N</c> is a type parameter with a constraint, and using it reads its value;</item>
/// <item><c>Patches.Arguments.cs</c>: a constant becomes a type that stands for it, converted to the parameter's type;</item>
/// <item><c>Patches.Messages.cs</c>: errors that talk about constants, not about those types;</item>
/// <item><c>Patches.Display.cs</c>: how types are shown;</item>
/// <item><c>Patches.SemanticModel.cs</c>: what editors find out about the code;</item>
/// <item><c>Patches.Editor.cs</c>: other things that editors do with it.</item>
/// </list>
/// </summary>
internal static partial class Patches
{
    internal const BindingFlags All = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly;

    internal const string HarmonyId = "ConstGenerics";

    /// <summary>Extends the compiler, or throws and leaves it as it was.</summary>
    /// <exception cref="MissingMethodException">This version of the compiler doesn't have a method that is patched.</exception>
    [MethodImpl(MethodImplOptions.NoInlining)] // so that Harmony is only needed once HarmonyLoader can supply it
    public static void Apply()
    {
        // Finds all methods before it patches the first one.
        List<Patch> binder = [.. ParameterPatches(), .. ArgumentPatches(), .. MessagePatches(), .. DisplayPatches(), .. EditorPatches()], parser = [.. ParserPatches()];

        CheckMembers();
        var harmony = new Harmony(HarmonyId);
        try
        {
            var inlined = new InlinedCopies(harmony);

            // The parser comes last: code that it accepts must never meet a binder that is not patched yet.
            foreach (List<Patch> patches in new[] { binder, parser })
            {
                patches.ForEach(patch => patch.Apply(harmony));
                if (CompilerExtension.InEditor)
                {
                    inlined.Remove(patches.Select(patch => patch.Target));
                }
            }
        }
        catch
        {
            harmony.UnpatchAll(HarmonyId);
            throw;
        }

        StaleFiles.StartWatching();
    }

    /// <summary>
    /// The patches use members of the compiler that another version may not have. The runtime only finds that out when it
    /// compiles a method, which would be while the compiler is at work. So this has it compile all of them now.
    /// </summary>
    /// <exception cref="MissingMemberException">A member is missing.</exception>
    private static void CheckMembers()
    {
        foreach (Type type in new[] { typeof(Patches), typeof(Constants), typeof(LoadingProjects), typeof(MissingLibrary), typeof(StaleFiles) }.SelectMany(t => t.GetNestedTypes(All).Prepend(t)))
        {
            foreach (MethodInfo method in type.GetMethods(All).Where(m => !m.ContainsGenericParameters && !type.ContainsGenericParameters))
            {
                RuntimeHelpers.PrepareMethod(method.MethodHandle);
            }
        }
    }

    private static IEnumerable<Patch> ParserPatches() =>
    [
        new(typeof(LanguageParser), nameof(LanguageParser.ParseCompilationUnit), prefix: nameof(BeforeFile), postfix: nameof(AfterFile)),
        new(typeof(LanguageParser), nameof(LanguageParser.IsStartOfTypeParameter), postfix: nameof(IsStartOfParameter)),
        new(typeof(LanguageParser), nameof(LanguageParser.ParseTypeParameter), prefix: nameof(ParseParameter)),
        new(typeof(LanguageParser), nameof(LanguageParser.ParseTypeArgument), prefix: nameof(ParseArgument)),
        new(typeof(LanguageParser), nameof(LanguageParser.ScanPossibleTypeArgumentList), prefix: nameof(BeforeScanningArguments), finalizer: nameof(AfterScanningArguments)),
        new(typeof(LanguageParser), nameof(LanguageParser.ScanType), prefix: nameof(ScanArgument), overload: m => m.GetParameters()[0].Name == "mode"),
    ];

    private static IEnumerable<Patch> ParameterPatches() =>
    [
        new(typeof(Binder), nameof(Binder.BindTypeParameterConstraintClauses), postfix: nameof(AddConstraints)),
        new(typeof(Binder), nameof(Binder.GetDefaultTypeParameterConstraintClauses), postfix: nameof(AddConstraints)),
        new(typeof(ConstraintsHelper), nameof(ConstraintsHelper.MakeTypeParameterConstraintTypes), postfix: nameof(AddMethodConstraintTypes)),
        new(typeof(ConstraintsHelper), nameof(ConstraintsHelper.MakeTypeParameterConstraintKinds), postfix: nameof(AddMethodConstraintKinds)),
        new(typeof(SourceTypeParameterSymbol), nameof(SourceTypeParameterSymbol.CheckConstraintTypeConstraints), postfix: nameof(CheckParameter)),
        new(typeof(Binder), nameof(Binder.BindIdentifier), postfix: nameof(ReadParameter)),
        new(typeof(DiagnosticsPass), nameof(DiagnosticsPass.VisitPropertyAccess), prefix: nameof(CheckPropertyAccess)),
        new(typeof(ExpressionLambdaRewriter), nameof(ExpressionLambdaRewriter.VisitPropertyAccess), prefix: nameof(ReadInExpressionTree)),
    ];

    private static IEnumerable<Patch> ArgumentPatches() =>
    [
        new(typeof(Binder), nameof(Binder.BindNonGenericSimpleNamespaceOrTypeOrAliasSymbol), prefix: nameof(BindLiteral)),
        new(typeof(Binder), nameof(Binder.BindNamespaceOrTypeOrAliasSymbol), prefix: nameof(BindConstant)),
        new(typeof(Binder), nameof(Binder.BindArrayDimension), prefix: nameof(BindDimension)),
        new(typeof(Binder), nameof(Binder.ConstructNamedType), prefix: nameof(ConvertTypeArguments)),
        new(typeof(MethodSymbol), nameof(MethodSymbol.Construct), prefix: nameof(ConvertMethodArguments), overload: m => m.GetParameters()[0].ParameterType == typeof(ImmutableArray<TypeWithAnnotations>)),
        new(typeof(TypeMap), nameof(TypeMap.ConstructMapping), prefix: nameof(ConvertMappedArguments)),
    ];

    private static IEnumerable<Patch> MessagePatches() =>
    [
        new(typeof(DiagnosticBag), nameof(DiagnosticBag.Add), prefix: nameof(ChangeMessage), overload: m => m.GetParameters() is [{ } only] && only.ParameterType == typeof(Diagnostic)),
    ];

    private static IEnumerable<Patch> DisplayPatches() =>
    [
        new(typeof(SymbolDisplayVisitor), nameof(SymbolDisplayVisitor.VisitNamedType), prefix: nameof(DisplayConstant), overload: m => m.GetParameters().Length == 1),
        new(typeof(SymbolDisplayVisitor), nameof(SymbolDisplayVisitor.AddTypeArguments), prefix: nameof(BeforeTypeArguments), finalizer: nameof(AfterTypeArguments)),
        new(typeof(SymbolDisplayVisitor), nameof(SymbolDisplayVisitor.AddTypeParameterVarianceIfNeeded), postfix: nameof(DisplayParameterType)),
        new(typeof(SymbolDisplayVisitor), nameof(SymbolDisplayVisitor.VisitTypeParameter), postfix: nameof(DisplayParameterName)),
        new(typeof(SymbolDisplayVisitor), nameof(SymbolDisplayVisitor.TypeParameterHasConstraints), postfix: nameof(HideConstraint)),
    ];

    /// <summary>A method of the compiler, and the methods of this class that run before or after it.</summary>
    private sealed class Patch
    {
        private readonly HarmonyMethod? _prefix, _postfix, _finalizer;

        public Patch(Type type, string name, string? prefix = null, string? postfix = null, string? finalizer = null, Func<MethodInfo, bool>? overload = null)
        {
            MethodInfo[] found = type.GetMethods(All).Where(m => m.Name == name && overload?.Invoke(m) != false).ToArray();
            Target = found is [{ } only] ? only : throw new MissingMethodException($"it has {found.Length} methods '{type.Name}.{name}' instead of one");
            (_prefix, _postfix, _finalizer) = (Own(prefix), Own(postfix), Own(finalizer));

            static HarmonyMethod? Own(string? name) => name is null ? null : new HarmonyMethod(typeof(Patches).GetMethod(name, All));
        }

        public MethodInfo Target { get; }

        public void Apply(Harmony harmony) => harmony.Patch(Target, _prefix, _postfix, finalizer: _finalizer);
    }
}

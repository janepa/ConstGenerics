using System;
using System.Collections.Immutable;
using System.IO;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;

namespace ConstGenerics;

/// <summary>
/// Extends the compiler of an editor, if <c>ConstGenerics.StartupHook</c> didn't do it before. Loading generators and
/// analyzers is the first time that an editor runs code of a package by itself.
/// </summary>
[Generator(LanguageNames.CSharp)]
public sealed class ExtensionLoader : IIncrementalGenerator
{
    public ExtensionLoader() => LoadInEditor();

    public void Initialize(IncrementalGeneratorInitializationContext context)
    {
    }

    /// <summary>In a build it would be too late: the files are parsed already. There, only the startup hook extends the compiler.</summary>
    internal static void LoadInEditor()
    {
        if (!IsBuild)
        {
            CompilerExtension.Apply(inEditor: true);
        }
    }

    internal static bool IsBuild { get; } = Path.GetFileNameWithoutExtension(Environment.GetCommandLineArgs()[0]) is "csc" or "VBCSCompiler";
}

/// <summary>Reports CG0001 and CG0005, and finds files that an editor parsed before its compiler was extended.</summary>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class ExtensionAnalyzer : DiagnosticAnalyzer
{
    public ExtensionAnalyzer() => ExtensionLoader.LoadInEditor();

    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics => [Diagnostics.NotExtended, Diagnostics.WrongConstant, Diagnostics.Unsupported, Diagnostics.Endless, Diagnostics.RiderPluginMissing];

    public override void Initialize(AnalysisContext context)
    {
        context.EnableConcurrentExecution();
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
        context.RegisterCompilationStartAction(static start =>
        {
            StaleFiles.Check(start.Compilation);
            if (CompilerExtension.FindFailure() is not null && start.Options.AdditionalFiles.FirstOrDefault(f => Path.GetFileName(f.Path) == Names.RefreshFile) is { } file)
            {
                EditorSupport.Find()?.TryAgainNextTime(file.Path);
            }
        });
        context.RegisterSyntaxTreeAction(static file =>
        {
            if (file.Options.AnalyzerConfigOptionsProvider.GlobalOptions.TryGetValue("build_property.ConstGenericsRiderPluginMissing", out string? missing) && missing == "true"
                && Patches.FindConstGenerics(file.Tree.GetRoot(file.CancellationToken)) is { } first)
            {
                file.ReportDiagnostic(Diagnostic.Create(Diagnostics.RiderPluginMissing, first));
            }
        });
        context.RegisterCompilationAction(static end =>
        {
            if (CompilerExtension.FindFailure() is { } reason && end.Compilation.SyntaxTrees.FirstOrDefault()?.Options.PreprocessorSymbolNames.Contains(Names.Symbol) == true)
            {
                end.ReportDiagnostic(Diagnostic.Create(Diagnostics.NotExtended, Location.None, reason));
            }
        });
    }
}

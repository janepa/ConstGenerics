using System;
using System.Linq;
using System.Runtime.CompilerServices;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

namespace ConstGenerics;

/// <summary>Finds files that an editor parsed before its compiler was extended, so that they can be parsed again.</summary>
internal static class StaleFiles
{
    // The analyzers may be in another copy of this assembly than the patches, and only the copy with the patches knows the files.
    private const string CheckData = "ConstGenerics.StaleFiles.Check";

    private static readonly ConditionalWeakTable<GreenNode, object> Fresh = new();
    private static readonly ConditionalWeakTable<Compilation, object> Checked = new();
    private static volatile bool s_isWatching;

    /// <summary>Whether the patches are complete.</summary>
    public static bool IsWatching => s_isWatching;

    public static void StartWatching()
    {
        if (CompilerExtension.InEditor)
        {
            s_isWatching = true;
            AppDomain.CurrentDomain.SetData(CheckData, (Action<object>)(compilation => CheckHere((Compilation)compilation)));
        }
    }

    public static void AddFresh(GreenNode file) => Fresh.GetValue(file, static _ => "");

    public static void Check(Compilation compilation) => (AppDomain.CurrentDomain.GetData(CheckData) as Action<object>)?.Invoke(compilation);

    private static void CheckHere(Compilation compilation)
    {
        try
        {
            if (HasStaleFile(compilation))
            {
                Log.Write($"stale files in {compilation.AssemblyName}");
                EditorSupport.Find()?.Repair("stale files");
            }
        }
        catch (Exception e) when (CompilerExtension.IsSwallowed(e))
        {
        }
    }

    private static bool HasStaleFile(Compilation compilation)
    {
        lock (Checked)
        {
            if (Checked.TryGetValue(compilation, out _))
            {
                return false;
            }

            Checked.Add(compilation, "");
        }

        return compilation.SyntaxTrees.Any(IsStale) | compilation.References.OfType<CompilationReference>().Count(r => HasStaleFile(r.Compilation)) > 0;
    }

    private static bool IsStale(SyntaxTree tree) =>
        tree.Options.PreprocessorSymbolNames.Contains(Names.Symbol) && !Fresh.TryGetValue(tree.GetRoot().Green, out _);
}

using System;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax.InternalSyntax;

namespace ConstGenerics;

/// <summary>
/// Visual Studio shows a project to its compiler service with placeholder options first, and with the real ones, such as our
/// symbol, a second later. Until then, nobody can tell whether the project has the package. So a file that isn't valid C#
/// is also parsed with const generics, and errors that go away with them aren't shown yet.
/// </summary>
internal static class LoadingProjects
{
    /// <summary>The editor support adds this to the options to have files parsed again.</summary>
    public const string VersionFeature = "const-generics-version";

    [ThreadStatic]
    private static bool s_isParsingAgain;

    /// <summary>Whether this thread is parsing a file of such a project as if the project had the package.</summary>
    public static bool IsParsingAgain => s_isParsingAgain;

    /// <summary>Whether these are the placeholder options. No real project has them: its target framework or configuration adds symbols.</summary>
    public static bool IsPlaceholder(CSharpParseOptions options) =>
        options.SpecifiedLanguageVersion == LanguageVersion.Preview
        && options.PreprocessorSymbolNames.SequenceEqual(["TRACE"])
        && options.Features.All(feature => feature.Key == VersionFeature);

    public static void ParseAgain(LanguageParser parser, ref CompilationUnitSyntax file)
    {
        if (s_isParsingAgain || !CompilerExtension.InEditor || !file.ContainsDiagnostics || !IsPlaceholder(parser.Options))
        {
            return;
        }

        s_isParsingAgain = true;
        try
        {
            using var lexer = new Lexer(parser.lexer.TextWindow.Text, parser.Options);
            using var second = new LanguageParser(lexer, oldTree: null, changes: null);
            CompilationUnitSyntax again = second.ParseCompilationUnit();
            if (CountErrors(again) < CountErrors(file))
            {
                file = again;
            }
        }
        catch (Exception e) when (CompilerExtension.IsSwallowed(e))
        {
        }
        finally
        {
            s_isParsingAgain = false;
        }
    }

    private static int CountErrors(GreenNode node)
    {
        if (!node.ContainsDiagnostics)
        {
            return 0;
        }

        int count = node.GetDiagnostics().Length;
        for (int i = 0; i < node.SlotCount; i++)
        {
            count += node.GetSlot(i) is { } child ? CountErrors(child) : 0;
        }

        return count;
    }
}

using System;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.Loader;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using ConstGenerics.Tests.Shared;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Xunit;
using Code = ConstGenerics.Tests.Shared.Combinations;

namespace ConstGenerics.Tests.Combinations;

/// <summary>
/// Const generics together with the other features of C#. Each test is a small program, and has <see cref="Code.Prelude"/>.
/// The tests of Visual Studio, VS Code and Rider also open the code of all of them, and no editor may show an error in it.
/// </summary>
public abstract class CombinationTests
{
    private static readonly CSharpParseOptions Preview = Language.Installed.WithLanguageVersion(LanguageVersion.Preview);

    /// <summary>The program compiles, with and without optimizations, and <c>P.Run()</c> returns this.</summary>
    protected static async Task Returns(string expected, [StringSyntax(Language.CSharp)] string code, [CallerMemberName] string name = "")
    {
        foreach (OptimizationLevel level in new[] { OptimizationLevel.Debug, OptimizationLevel.Release })
        {
            Assembly program = Language.Load(Compile(Code.InNamespace(name, code), level));
            Assert.Equal(expected, await Run(program));
        }

        if (CompileWithLibrary(Code.InNamespace(name, code)) is { } withLibrary)
        {
            Assert.Equal(expected, await Run(withLibrary));
        }

        async Task<string?> Run(Assembly program)
        {
            object? result = program.GetType(name + ".P", throwOnError: true)!.GetMethod("Run")!.Invoke(null, null);
            return Convert.ToString((result is Task<object?> task ? await task : result) ?? "null", CultureInfo.InvariantCulture);
        }
    }

    /// <summary>The same program again, with all but <c>P</c> in a compiled library. Null if there is nothing else, or if it's only for the same file.</summary>
    private static Assembly? CompileWithLibrary(string code)
    {
        string name = $"Program{Guid.NewGuid():N}";
        CSharpCompilation all = Compile(code, OptimizationLevel.Debug);
        SyntaxNode root = all.SyntaxTrees[0].GetRoot();
        NamespaceDeclarationSyntax space = root.DescendantNodes().OfType<NamespaceDeclarationSyntax>().First();
        ClassDeclarationSyntax main = space.Members.OfType<ClassDeclarationSyntax>().Single(type => type.Identifier.Text == "P");
        if (space.Members.Count == 1 || space.DescendantTokens().Any(token => token.IsKind(SyntaxKind.FileKeyword)))
        {
            return null;
        }

        CSharpCompilation library = Change(root.ReplaceNode(space, space.RemoveNode(main, SyntaxRemoveOptions.KeepNoTrivia)!), $"Library{name}")
            .AddSyntaxTrees(CSharpSyntaxTree.ParseText($"[assembly: System.Runtime.CompilerServices.InternalsVisibleTo(\"{name}\")]", Preview));
        using var output = new MemoryStream();
        Assert.Empty(library.Emit(output).Diagnostics.Where(d => d.Severity == DiagnosticSeverity.Error));
        AssemblyLoadContext.Default.LoadFromStream(new MemoryStream(output.ToArray()));
        var usings = ((CompilationUnitSyntax)root).WithMembers([space.WithMembers([main])]);
        return Language.Load(Change(usings, name).AddReferences(MetadataReference.CreateFromImage(output.ToArray())));

        CSharpCompilation Change(SyntaxNode changed, string assembly) =>
            all.ReplaceSyntaxTree(all.SyntaxTrees[0], CSharpSyntaxTree.ParseText(changed.ToFullString(), Preview)).WithAssemblyName(assembly);
    }

    protected static Task Compiles([StringSyntax(Language.CSharp)] string code, [CallerMemberName] string name = "")
    {
        Language.Load(Compile(Code.InNamespace(name, code), OptimizationLevel.Debug));
        return Task.CompletedTask;
    }

    protected static CSharpCompilation Compile(string code, OptimizationLevel level)
    {
        CSharpCompilation compilation = Language.Compile(code.StartsWith(Code.Prelude, StringComparison.Ordinal) ? code : Code.Prelude + code, Preview);
        return compilation.WithOptions(compilation.Options.WithOptimizationLevel(level));
    }
}

/// <summary>The file that the editors open.</summary>
public sealed class FileForEditorsTests : CombinationTests
{
    [Fact]
    public void HasAllTestsAndCompiles()
    {
        string code = Code.AsOneFile();
        int facts = typeof(CombinationTests).Assembly.GetTypes().Where(t => t.IsSubclassOf(typeof(CombinationTests)) && t != typeof(FileForEditorsTests))
            .SelectMany(t => t.GetMethods()).Count(m => m.GetCustomAttribute<FactAttribute>() is not null and not TheoryAttribute);
        int rows = typeof(ConstantTests).GetMethod(nameof(ConstantTests.Constants))!.GetCustomAttributes<InlineDataAttribute>().Count();
        Assert.Equal(facts + 1, Regex.Count(code, @"^namespace \w+Tests\b", RegexOptions.Multiline));
        Assert.Contains($"object? _{rows - 1} = ", code);
        Language.Load(Compile(code, OptimizationLevel.Debug));
    }
}

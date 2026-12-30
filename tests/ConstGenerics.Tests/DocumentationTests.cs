using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using ConstGenerics.Tests.Shared;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Xunit;

namespace ConstGenerics.Tests;

public sealed class DocumentationTests
{
    /// <summary>The C# examples of a document compile, together as one program.</summary>
    [Theory]
    [InlineData("README.md")]
    [InlineData("src/ConstGenerics.Package/README.md")]
    public void ExamplesCompile(string file)
    {
        string text = File.ReadAllText(Path.Combine(Repository.Folder, file)).ReplaceLineEndings("\n");
        CompilationUnitSyntax[] examples = [.. Regex.Matches(text, "^```csharp\n(.*?)^```", RegexOptions.Multiline | RegexOptions.Singleline)
            .Select(match => (CompilationUnitSyntax)CSharpSyntaxTree.ParseText(match.Groups[1].Value, Language.Installed).GetRoot())];
        Assert.NotEmpty(examples);

        // Statements have to come before types.
        string program = "using System;\n" + string.Concat(examples.SelectMany(e => e.Members).OrderBy(m => m is GlobalStatementSyntax ? 0 : 1).Select(m => m.ToFullString()));
        CSharpCompilation compilation = Language.Compile(program);
        compilation = compilation.WithOptions(compilation.Options.WithOutputKind(OutputKind.ConsoleApplication));
        Assert.Empty(compilation.GetDiagnostics(TestContext.Current.CancellationToken).Where(d => d.Severity == DiagnosticSeverity.Error));
    }
}

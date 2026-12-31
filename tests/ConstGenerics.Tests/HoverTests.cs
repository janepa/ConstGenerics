using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using ConstGenerics.Tests.Shared;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Host.Mef;
using Microsoft.CodeAnalysis.QuickInfo;
using Xunit;

namespace ConstGenerics.Tests;

/// <summary>What editors show when the mouse is over a word: the code as it's written, and not the types that stand for constants.</summary>
public sealed class HoverTests
{
    // lang=c#-test
    [Theory]
    [InlineData("class $$Response<T, int Status> { }", "class Response<T, int Status>")]
    [InlineData("class Setting<$$T, T Value> { }", "T in Setting<T, T Value>")]
    [InlineData("class A<$$int N> { }", "readonly struct System.Int32")]
    [InlineData("class A<$$string S> { }", "class System.String")]
    [InlineData("using System; class A<$$DayOfWeek Day> { }", "enum System.DayOfWeek")]
    [InlineData("class A<int $$N> { }", "N in A<int N>")]
    [InlineData("class Setting<T, $$T Value> { }", "T in Setting<T, T Value>")]
    [InlineData("class Setting<T, T $$Value> { }", "Value in Setting<T, T Value>")]
    [InlineData("class A<int N> { void M<$$int K>() { } }", "readonly struct System.Int32")]
    [InlineData("class A<T, int N> where T : class { } class B { $$A<string, 5> a; }", "class A<T, int N> where T : class | T is string N is 5")]
    [InlineData("class A<int N> { void $$M<T, char C>(A<N> a) { } }", "void A<int N>.M<T, char C>(A<int N> a)")]
    [InlineData("class A<int N> { int P => $$N; }", "N in A<int N>")]
    [InlineData("class A<int N> { A<$$200> a; }", "readonly struct System.Int32")] // like any other number
    [InlineData("class A<string S> { A<$$\"text\"> a; }", "class System.String")]
    [InlineData("class A<int N> { void M() { $$Tools.Twice<21>(); } }", "class Tools")]
    [InlineData("class A<int N> { void M() { Tools.$$Twice<21>(); } }", "int Tools.Twice<21>()")]
    [InlineData("class A<int N> { A<$$Max> a; const int Max = 5; }", "(constant) int A<N>.Max = 5")]
    [InlineData("class A<int N> { A<2 * $$Max> a; const int Max = 5; }", "(constant) int A<N>.Max = 5")]
    [InlineData("class A<int N> { A<$$N + 1> a; }", "N in A<int N>")]
    [InlineData("class A<int N> { A<N + 1> $$a; }", "(field) A<N + 1> A<N>.a")]
    [InlineData("class A<int N> { A<$$N + 1> M() => new(); }", "N in A<int N>")]
    [InlineData("class A<int N> { A<$$K + 1> M<int K>() => new(); }", "K in A<int N>.M<int K>")]
    [InlineData("class A<int N> { A<N + 1> M() => $$new(); }", "A<N + 1>.A()")]
    [InlineData("class A<int N> { A<N + 1> M() => new(); void K() { new A<5>().$$M(); } }", "A<6> A<5>.M()")]
    [InlineData("class A<int N> { void M(int v) { switch (v) { case $$N: break; } } }", "N in A<int N>")]
    [InlineData("class A<int N> { bool M(int v) => v is $$N; }", "N in A<int N>")]
    [InlineData("class A<int N> { bool M(int v) => v is > $$N; }", "N in A<int N>")]
    [InlineData("class A<int N> { int M(int v) => v switch { $$N => 1, _ => 0 }; }", "N in A<int N>")]
    [InlineData("class A<int N> { bool M(int v) => v is $$Two; const int Two = N * 2; }", "(constant) int A<N>.Two = N * 2")]
    [InlineData("class A<int N> { void M() { const int $$Two = N * 2; } }", "(local constant) int Two = N * 2")]
    [InlineData("class A<int N> { const int Two = N * 2; int M() => A<5>.$$Two; }", "(constant) int A<5>.Two = N * 2")]
    public async Task Shows(string code, string expected)
    {
        int position = code.IndexOf("$$", StringComparison.Ordinal);
        Assert.Equal(expected, await Hover(Open(code.Remove(position, 2), Language.Prelude), position));
    }

    /// <summary>In the samples, wherever the mouse is.</summary>
    [Fact]
    public async Task NeverShowsTheTypesOfConstants()
    {
        string[] files = [.. Directory.GetFiles(Path.Combine(Repository.Folder, "samples", "ConstGenerics.Examples"), "*.cs").Select(File.ReadAllText)];
        int shown = 0;
        foreach (string file in files)
        {
            Document document = Open(file, [.. files.Where(other => other != file)]);
            foreach (SyntaxToken token in (await document.GetSyntaxRootAsync(TestContext.Current.CancellationToken))!.DescendantTokens())
            {
                string text = await Hover(document, token.SpanStart);
                Assert.True(text.Length > 0 || !IsName(token), $"nothing for '{token}' in {token.Parent}");
                Assert.DoesNotMatch(@"ConstGenerics\.(?!Examples)|\b(IConst|IDigits|TDigits|TConst|Hex|End|NullLiteral|DefaultLiteral)\b", text);
                shown += text.Length > 0 ? 1 : 0;
            }
        }

        Assert.True(shown > 200, $"only {shown}");
    }

    /// <summary>Not <c>nameof</c>, which has no hover in C# either.</summary>
    private static bool IsName(SyntaxToken token) =>
        token.IsKind(SyntaxKind.IdentifierToken) && token.ValueText is not ("nameof" or "") || token.IsKind(SyntaxKind.IntKeyword);

    private static async Task<string> Hover(Document document, int position)
    {
        QuickInfoItem? info = await QuickInfoService.GetService(document)!.GetQuickInfoAsync(document, position, TestContext.Current.CancellationToken);
        IEnumerable<string> sections = info?.Sections.Select(section => string.Join(' ', section.Text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries))) ?? [];
        return string.Join(" | ", sections.Where(text => text.Length > 0));
    }

    private static Document Open([StringSyntax(Language.CSharp)] string code, params string[] others)
    {
        var workspace = new AdhocWorkspace(MefHostServices.DefaultHost);
        Project project = workspace.AddProject("Test", LanguageNames.CSharp)
            .WithParseOptions(Language.Installed)
            .WithMetadataReferences(Language.Compile("").References)
            .WithCompilationOptions(new CSharpCompilationOptions(OutputKind.ConsoleApplication, nullableContextOptions: NullableContextOptions.Enable));
        foreach (string other in others)
        {
            project = project.AddDocument($"{Guid.NewGuid()}.cs", other).Project;
        }

        return project.AddDocument("Test.cs", code);
    }
}

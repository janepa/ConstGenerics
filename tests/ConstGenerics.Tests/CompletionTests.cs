using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Completion;
using Microsoft.CodeAnalysis.Host.Mef;
using Xunit;

namespace ConstGenerics.Tests;

/// <summary>The completion list that Roslyn makes with the provider of ConstGenerics.Editor.</summary>
public sealed class CompletionTests
{
    [StringSyntax(Language.CSharp)]
    private const string Declarations = "class Buffer<T, int Size> { } class Limits { public const int Max = 64; public static int NotConst; } enum Color { Red } ";

    // lang=c#-test
    [Theory]
    [InlineData("class A { Buffer<byte, Limits.$$> a; }", "Max")]
    [InlineData("class A { Buffer<byte, Limits.M$$ }", "Max")]
    [InlineData("class A { void M() { new Buffer<byte, Limits.$$ } }", "Max")]
    [InlineData("class A { void M() { var a = new Buffer<byte, Limits.M$$>(); } }", "Max")]
    [InlineData("class A { void M() { object a = new Buffer<List<int>, Limits.M$$\n return; } }", "Max")]
    [InlineData("class A { const int Own = 5; Buffer<byte, $$> a; }", "Own")]
    [InlineData("class A { void M() { const int Local = 5; new Buffer<byte, L$$> } }", "Local")]
    [InlineData("class A { Buffer<Color, Color.$$> a; }", "Red")]
    public async Task OffersConstants(string code, string expected) => Assert.Contains(expected, await Complete(code));

    // lang=c#-test
    [Theory]
    [InlineData("class A { const int Own = 5; O$$ a; }", "Own")] // not between <>
    [InlineData("class A { const int Own = 5; List<int> M(O$$) { } }", "Own")]
    public async Task DoesNotOffer(string code, string unexpected) => Assert.DoesNotContain(unexpected, await Complete(code));

    private static async Task<IEnumerable<string>> Complete([StringSyntax(Language.CSharp)] string code)
    {
        // Without Watch: this process's compiler is extended already.
        code = "using System.Collections.Generic; " + Declarations + code;
        int position = code.IndexOf("$$", System.StringComparison.Ordinal);
        using var workspace = new AdhocWorkspace(MefHostServices.Create(MefHostServices.DefaultAssemblies.Add(typeof(ConstantCompletion).Assembly)));
        Document document = workspace.AddProject("Test", LanguageNames.CSharp).WithParseOptions(Language.Installed)
            .WithMetadataReferences(Language.Compile("").References).AddDocument("a.cs", code.Remove(position, 2));
        CompletionList list = await CompletionService.GetService(document)!.GetCompletionsAsync(document, position, cancellationToken: TestContext.Current.CancellationToken);
        return list.ItemsList.Select(item => item.DisplayText);
    }
}

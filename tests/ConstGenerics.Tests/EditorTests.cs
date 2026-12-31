using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Classification;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Formatting;
using Microsoft.CodeAnalysis.Rename;
using Microsoft.CodeAnalysis.Text;
using Xunit;

namespace ConstGenerics.Tests;

/// <summary>The parts of the compiler and of Roslyn that editors use. The rest is in ConstGenerics.VisualStudio.Tests.</summary>
public sealed class EditorTests
{
    [StringSyntax(Language.CSharp)]
    private const string Code = "class Buffer<T, int Size> { public int Length => Size; } class A { Buffer<byte, 2 * 8> a = new Buffer<byte, 16>(); }";

    [Fact]
    public void NamesAreShownAsTheyAreWritten()
    {
        (SemanticModel model, SyntaxNode root) = Analyze(Code);
        ISymbol field = model.GetDeclaredSymbol(root.DescendantNodes().OfType<VariableDeclaratorSyntax>().Single(), TestContext.Current.CancellationToken)!;
        Assert.Equal("Buffer<byte, 16> A.a", field.ToDisplayString(SymbolDisplayFormat.CSharpErrorMessageFormat.WithMemberOptions(SymbolDisplayMemberOptions.IncludeType | SymbolDisplayMemberOptions.IncludeContainingType)));
    }

    [Fact]
    public void AParameterIsFoundFromItsUse()
    {
        (SemanticModel model, SyntaxNode root) = Analyze(Code);
        IdentifierNameSyntax use = root.DescendantNodes().OfType<IdentifierNameSyntax>().Single(n => n.Identifier.Text == "Size");
        Assert.Equal("Size", model.GetSymbolInfo(use, TestContext.Current.CancellationToken).Symbol?.ToDisplayString());
    }

    /// <summary>In the type of a field, of a parameter, and of a local variable.</summary>
    // lang=c#-test
    [Theory]
    [InlineData("Max")]
    [InlineData("Limits.Max")]
    [InlineData("2 * Max")]
    [InlineData("(Limits.Max + 1)")]
    public async Task ConstantsAreRenamedWhereTheyAreTypeArguments(string constant)
    {
        string code = /*lang=c#-test*/ $"class Buffer<T, int Size> {{ }} class Limits {{ public const int Max = 64; Buffer<byte, {constant}>? a; void M(Buffer<byte, {constant}> p) {{ Buffer<byte, {constant}>? l = null; }} }}";
        string renamed = await Rename(code, "Max", "Largest");
        Assert.Equal(code.Replace("Max", "Largest"), renamed);
    }

    [Fact]
    public async Task ParametersAreRenamed()
    {
        // lang=c#-test
        const string Before = "class Buffer<T, int Size> { int Length => Size; Buffer<T, Size>? Next; int this[int i] => i % Size; }";
        Assert.Equal(Before.Replace("Size", "Count"), await Rename(Before, "Size", "Count"));
    }

    [Fact]
    public async Task ParametersAreRenamedInCalculations()
    {
        // lang=c#-test
        const string Before = "class Buffer<int Size> { Buffer<Size + 1>? Next; const int Two = Size * 2; bool M(int v) => v is Size or > Size; Buffer<Size - 1> P(Buffer<2 * Size>? b) { switch (1) { case Size: break; } return new Buffer<Size - 1>(); } }";
        Assert.Equal(Before.Replace("Size", "Count"), await Rename(Before, "Size", "Count"));
    }

    /// <summary>The type of a constant is a name too: a type parameter or an enum.</summary>
    // lang=c#-test
    [Theory]
    [InlineData("class Setting<T, T Value> { T P => Value; void M<T2, T2 V>() { } }", "T", "TValue", "class Setting<TValue, TValue Value> { TValue P => Value; void M<T2, T2 V>() { } }")]
    [InlineData("class Setting<T, T Value> { void M<K, K V>(K k) { } }", "K", "TKey", "class Setting<T, T Value> { void M<TKey, TKey V>(TKey k) { } }")]
    [InlineData("class Outer<T> { class Inner<T Value> { } }", "T", "TValue", "class Outer<TValue> { class Inner<TValue Value> { } }")]
    [InlineData("enum Color { Red } class A<Color Tint> { Color P => Tint; }", "Color", "Colour", "enum Colour { Red } class A<Colour Tint> { Colour P => Tint; }")]
    [InlineData("enum Color { Red } class A<Color Color> { bool P => Color == default; }", "Color", "Colour", "enum Colour { Red } class A<Colour Color> { bool P => Color == default; }")]
    public async Task TypesOfConstantsAreRenamed(string code, string name, string newName, string expected) =>
        Assert.Equal(expected, await Rename(code, name, newName));

    /// <summary>Renames the thing with a name.</summary>
    private static async Task<string> Rename([StringSyntax(Language.CSharp)] string code, string name, string newName)
    {
        using var workspace = new AdhocWorkspace();
        Document document = Add(workspace, code);
        SemanticModel model = (await document.GetSemanticModelAsync(TestContext.Current.CancellationToken))!;
        SyntaxNode root = (await document.GetSyntaxRootAsync(TestContext.Current.CancellationToken))!;
        ISymbol symbol = root.DescendantNodes().Where(n => n is VariableDeclaratorSyntax or TypeParameterSyntax or EnumDeclarationSyntax).Select(n => model.GetDeclaredSymbol(n)!).First(s => s.Name == name);
        Solution solution = await Renamer.RenameSymbolAsync(document.Project.Solution, symbol, new SymbolRenameOptions(), newName, TestContext.Current.CancellationToken);
        return (await solution.GetDocument(document.Id)!.GetTextAsync(TestContext.Current.CancellationToken)).ToString();
    }

    private static Document Add(AdhocWorkspace workspace, [StringSyntax(Language.CSharp)] string code) => workspace.AddProject("Test", LanguageNames.CSharp)
        .WithParseOptions(Language.Installed).WithMetadataReferences(Language.Compile("").References).AddDocument("a.cs", code);

    [Fact]
    public void FormattingKeepsTheCode()
    {
        using var workspace = new AdhocWorkspace();
        SyntaxNode root = Analyze("class Buffer<T,int   Size>{Buffer<T,16>?a;Buffer<T, -1   +  2>?b;}").Root;
        string formatted = Formatter.Format(root, workspace, cancellationToken: TestContext.Current.CancellationToken).ToFullString();
        Assert.Contains("class Buffer<T, int Size>", formatted);
        Assert.Contains("Buffer<T, 16>? a;", formatted);
        Assert.Contains("Buffer<T, -1 + 2>? b;", formatted);
    }

    [Fact]
    public async Task ConstantsHaveTheirOwnColours()
    {
        using var workspace = new AdhocWorkspace();
        // lang=c#-test
        const string Text = "class Buffer<T, int Size>; class A { Buffer<byte, 16> a; Buffer<string, null> b; } class Setting<K, K Value, Color Tint> { K M() => Value; object N() => Tint; } enum Color { Red }";
        IEnumerable<ClassifiedSpan> spans = await Classifier.GetClassifiedSpansAsync(Add(workspace, Text), new TextSpan(0, Text.Length), TestContext.Current.CancellationToken);
        Dictionary<string, List<string>> colours = spans.GroupBy(s => Text.Substring(s.TextSpan.Start, s.TextSpan.Length)).ToDictionary(g => g.Key, g => g.Select(s => s.ClassificationType).Distinct().ToList());

        Assert.Equal([ClassificationTypeNames.NumericLiteral], colours["16"]);
        Assert.Equal([ClassificationTypeNames.Keyword], colours["null"]);
        Assert.Equal([ClassificationTypeNames.Keyword], colours["int"]);
        Assert.Equal([ClassificationTypeNames.ConstantName], colours["Size"]);
        Assert.Equal([ClassificationTypeNames.ConstantName], colours["Value"]); // where it is declared and where it is used
        Assert.Equal([ClassificationTypeNames.ConstantName], colours["Tint"]);
        Assert.Equal([ClassificationTypeNames.TypeParameterName], colours["K"]);
        Assert.Equal([ClassificationTypeNames.EnumName], colours["Color"]);
    }

    /// <summary>Editors parse only the changed part of a file.</summary>
    [Fact]
    public void AFileCanBeEdited()
    {
        SyntaxTree tree = CSharpSyntaxTree.ParseText(Code, Language.Installed, cancellationToken: TestContext.Current.CancellationToken);
        SourceText text = tree.GetText(TestContext.Current.CancellationToken);
        SyntaxTree edited = tree.WithChangedText(text.Replace(Code.IndexOf("16>", System.StringComparison.Ordinal), 2, "32"));
        Assert.True(edited.GetRoot(TestContext.Current.CancellationToken).IsEquivalentTo(CSharpSyntaxTree.ParseText(edited.ToString(), Language.Installed, cancellationToken: TestContext.Current.CancellationToken).GetRoot(TestContext.Current.CancellationToken)));
        Assert.Empty(edited.GetDiagnostics(TestContext.Current.CancellationToken));
    }

    private static (SemanticModel Model, SyntaxNode Root) Analyze([StringSyntax(Language.CSharp)] string code)
    {
        CSharpCompilation compilation = Language.Compile(code);
        SyntaxTree tree = compilation.SyntaxTrees.Single();
        return (compilation.GetSemanticModel(tree), tree.GetRoot());
    }
}

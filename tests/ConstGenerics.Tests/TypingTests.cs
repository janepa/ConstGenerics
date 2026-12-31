using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Text;
using Xunit;

namespace ConstGenerics.Tests;

/// <summary>While someone types, the code is incomplete most of the time. That must never be an exception, which an editor shows as a crash.</summary>
public sealed class TypingTests
{
    [StringSyntax(Language.CSharp)]
    private const string Code = """
        using System; using System.Collections.Generic;
        class Container<T, T Value> { public T Get() => Value; }
        class Buffer<T, int Size> : Base<Size> where T : struct { public int Length => Size; Buffer<T, Size>? Next; }
        class Base<[Mark] int N>; class MarkAttribute : Attribute;
        delegate int Scale<int Factor>(int x); record Tag<string Name, int N>(int X);
        class Uses
        {
            const int Max = 64; Buffer<byte, 2 * Max>? a; Buffer<byte, (Max + 1)> b = new(); List<Container<string, "s">> c = [];
            static int Twice<int N>() => N * 2;
            int M(object o, int x, int y)
            {
                var d = new Container<int?, null>(); var e = Twice<21>() + Twice<-1>(); Func<int> f = Twice<Max>;
                if (o is Container<int, (Max > 1 ? 7 : 8)> { } g) { return g.Get(); }
                int Local<char C>() => C; bool h = x < 4 && y > (1); var i = (x < 4, y > 1); _ = i;
                return Local<'m'>() + (o switch { Container<Uses?, default> => 1, Buffer<int, 1 << 4 | 1> => 2, _ => 3 });
            }
        }
        """;

    [Fact]
    public void ParsingAsItIsTyped()
    {
        SourceText text = SourceText.From("");
        SyntaxTree tree = CSharpSyntaxTree.ParseText(text, Language.Installed, cancellationToken: TestContext.Current.CancellationToken);
        for (int i = 0; i < Code.Length; i++)
        {
            text = text.WithChanges(new TextChange(new TextSpan(i, 0), Code[i].ToString()));
            tree = tree.WithChangedText(text); // parses only what has changed
            SyntaxTree whole = CSharpSyntaxTree.ParseText(text, Language.Installed, cancellationToken: TestContext.Current.CancellationToken);
            Assert.True(tree.IsEquivalentTo(whole), $"different after {Code[Math.Max(0, i - 60)..(i + 1)]}\n{Tail(tree)}\n{Tail(whole)}");
            Assert.Equal(whole.GetDiagnostics(TestContext.Current.CancellationToken).Select(d => d.ToString()), tree.GetDiagnostics(TestContext.Current.CancellationToken).Select(d => d.ToString()));
        }

        Assert.Empty(tree.GetDiagnostics(TestContext.Current.CancellationToken));
    }

    /// <summary>Without its last part, and without one token somewhere: the errors can be found, and what an editor asks about each name.</summary>
    [Fact]
    public void UnderstandingIncompleteCode()
    {
        SyntaxToken[] tokens = [.. CSharpSyntaxTree.ParseText(Code, Language.Installed, cancellationToken: TestContext.Current.CancellationToken).GetRoot(TestContext.Current.CancellationToken).DescendantTokens()];
        IEnumerable<string> incomplete = tokens.SelectMany(t => new[] { Code[..t.SpanStart], Code.Remove(t.SpanStart, t.Span.Length) }).Append(Code);
        incomplete.AsParallel().ForAll(code =>
        {
            CSharpCompilation compilation = Language.Compile(code);
            _ = compilation.GetDiagnostics();
            SyntaxTree tree = compilation.SyntaxTrees.Single();
            SemanticModel model = compilation.GetSemanticModel(tree);
            foreach (ExpressionSyntax expression in tree.GetRoot().DescendantNodes().OfType<ExpressionSyntax>())
            {
                _ = model.GetSymbolInfo(expression).Symbol?.ToDisplayString();
                _ = model.GetTypeInfo(expression).Type?.ToDisplayString();
                _ = model.GetConstantValue(expression);
            }
        });
        Assert.Null(CompilerExtension.SwallowedException);
        Assert.Empty(Language.Problems(Language.Compile(Code)));
    }
    private static string Tail(SyntaxTree tree) => string.Join(" | ", tree.GetRoot().DescendantNodesAndTokens().TakeLast(45).Select(n => n.Kind() + (n.IsMissing ? "!" : "")));
}

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Text;
using Xunit;

namespace ConstGenerics.Tests;

/// <summary>
/// Random programs find combinations that nobody thought of. A test that fails says the number of the program, which is always
/// the same one: <c>new RandomProgram(number)</c>. Set <c>CONST_GENERICS_PROGRAMS</c> to try more of them.
/// </summary>
public sealed class RandomProgramTests
{
    private const int PerTest = 25;

    private static readonly int Count = int.TryParse(Environment.GetEnvironmentVariable("CONST_GENERICS_PROGRAMS"), NumberStyles.None, CultureInfo.InvariantCulture, out int count) ? count : 100;

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    public static TheoryData<int> Firsts => [.. Enumerable.Range(0, (Count + PerTest - 1) / PerTest).Select(i => i * PerTest)];

    /// <summary>With const generics, a program does the same as the ordinary one with a class for each set of constants.</summary>
    [Theory]
    [MemberData(nameof(Firsts))]
    public void DoTheSameAsOrdinaryPrograms(int first) => ForAll(Enumerable.Range(first, PerTest), number =>
    {
        var program = new RandomProgram(number);
        Assert.Equal(Language.RunProgram(program.Ordinary, Language.Ordinary), Language.RunProgram(program.ConstGenerics, Language.Installed));
    });

    /// <summary>Tries several programs at the same time, and says the numbers of all that fail.</summary>
    private static void ForAll(IEnumerable<int> numbers, Action<int> test) => Assert.Empty(numbers.AsParallel().AsOrdered().Select(number =>
    {
        Exception? error = Record.Exception(() => test(number));
        return error is null ? null : $"Program {number}: {error.InnerException ?? error}";
    }).OfType<string>());

    /// <summary>
    /// An editor parses only what has changed, and mostly sees code that isn't complete. No text may get lost, valid code
    /// must be the same as if all of it was parsed, and nothing may crash.
    /// </summary>
    [Theory]
    [MemberData(nameof(Firsts))]
    public void CanBeEdited(int first) => ForAll(Enumerable.Range(first, PerTest).Where(number => number % 5 == 0), number =>
    {
        string[] pieces = ["<", ">", ",", "(", ")", "int N", "5", "-", "*", "\"", "default", "?", "&", "<<", "[", "{", ";", "K.Five", "$\"{", "checked(", " ", "\n", "/*", "<5>", "::", "[X]"];
        var random = new Random(number);
        SyntaxTree tree = CSharpSyntaxTree.ParseText(new RandomProgram(number).ConstGenerics, Language.Installed, cancellationToken: Cancel);
        for (int change = 0; change < 12; change++)
        {
            SourceText before = tree.GetText(Cancel);
            int at = random.Next(before.Length - 5);
            SourceText after = before.WithChanges(new TextChange(new TextSpan(at, random.Next(5)), random.Next(3) == 0 ? "" : pieces[random.Next(pieces.Length)]));
            tree = tree.WithChangedText(after);
            SyntaxNode root = tree.GetRoot(Cancel), all = CSharpSyntaxTree.ParseText(after, Language.Installed, cancellationToken: Cancel).GetRoot(Cancel);
            Assert.Equal(after.ToString(), root.ToFullString());
            Assert.Equal(after.ToString(), all.ToFullString());
            Assert.True(all.ContainsDiagnostics || root.IsEquivalentTo(all), $"Change {change} is parsed differently.");
            if (change % 4 == 0)
            {
                CSharpCompilation compilation = Language.Compile("").RemoveAllSyntaxTrees().AddSyntaxTrees(tree);
                _ = Language.Problems(compilation).ToList();
                SemanticModel model = compilation.GetSemanticModel(tree);
                foreach (ExpressionSyntax expression in root.DescendantNodes().OfType<ExpressionSyntax>().Where(_ => random.Next(4) == 0))
                {
                    _ = (model.GetSymbolInfo(expression, Cancel), model.GetTypeInfo(expression, Cancel));
                }

                Assert.Null(CompilerExtension.SwallowedException);
            }
        }
    });
}

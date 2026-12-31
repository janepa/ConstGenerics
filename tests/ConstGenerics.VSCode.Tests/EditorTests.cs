using System.Collections.Generic;
using System.Threading.Tasks;
using ConstGenerics.Tests.Shared;
using Xunit;

namespace ConstGenerics.VSCode.Tests;

/// <summary>Typing, completion, navigation and tooltips, which come from the language server of the C# extension.</summary>
public abstract class EditorTests(VSCode code)
{
    private readonly string _file = code.Solution.PathOf(SampleSolution.Edited, "Edited.cs");

    [Theory]
    [InlineData("// more", "var b = new Limited<int, 4096>(); if (b.Limit > 5) { limited = new Limited<string, 2 * Limits.Largest - 120>(); }", false)]
    [InlineData("// inside", "public bool Fits(int n) => n < Capacity; public Limited<T, Capacity>? Next;", false)]
    [InlineData("// more", "Limited<string, \"text\">? wrong = null;", true)]
    [InlineData("// more", "limited = new Limited<string, 9>();", true)]
    public async Task ErrorsWhileTyping(string place, string typed, bool isWrong)
    {
        try
        {
            // A mistake after it shows when the language server has looked at the code.
            int line = await code.Replace(_file, place, typed + "\n    int noSuchThing = noSuchName;");
            List<Problem> expected = [new(SampleSolution.Edited, "Edited.cs", line + 1)];
            if (isWrong)
            {
                expected.Add(new Problem(SampleSolution.Edited, "Edited.cs", line));
            }

            await code.AssertProblems(expected);
        }
        finally
        {
            await code.Revert(_file);
        }
    }

    [Theory]
    [InlineData("// inside", "public int Twice => 2 * Capa", "Capacity")]
    [InlineData("// more", "limited.Lim", "Limit")]
    [InlineData("// more", "new Limited<int, 404>().Lim", "Limit")]
    [InlineData("// more", "new Limited<int, Limits.Lar", "Largest")]
    public async Task Completion(string place, string typed, string expected)
    {
        try
        {
            Assert.Contains(expected, await code.Complete(_file, place, typed, expected));
        }
        finally
        {
            await code.Revert(_file);
        }
    }

    [Theory]
    [InlineData("return limited.Limit", "public int Limit => Capacity;")]
    [InlineData("=> Capacity", "public class Limited<T, int Capacity>")]
    [InlineData("Limited<byte, Limits.Largest", "public static class Limits { public const int Largest = 64; }")]
    public async Task GoToDefinition(string text, string line)
    {
        await code.AssertProblems([]); // the solution is loaded then
        Assert.Equal([("Edited.cs", line)], await code.GoToDefinition(_file, text));
    }

    /// <summary>The code as it is written, and not the types that stand for constants.</summary>
    [Theory]
    [InlineData("public class Limited", "class Limited<T, int Capacity>")]
    [InlineData("class Limited<T, int", "struct System.Int32")]
    [InlineData("class Limited<T, int Capacity", "Capacity in Limited<T, int Capacity>")]
    [InlineData("new Limited<string, 8", "struct System.Int32")]
    [InlineData("return limited", "Limited<string, 8>? limited")]
    public async Task Hover(string text, string expected)
    {
        await code.AssertProblems([]);
        string shown = await code.Hover(_file, text);
        Assert.Contains(expected, shown);
        Assert.DoesNotMatch(@"IConst|Digits|\bHex\b", shown);
    }
}

public sealed class EditorWithCSharpExtension(VSCode code) : EditorTests(code), IClassFixture<VSCode>;

public sealed class EditorWithDevKit(VSCodeWithDevKit code) : EditorTests(code), IClassFixture<VSCodeWithDevKit>;

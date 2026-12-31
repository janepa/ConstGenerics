using System.Collections.Generic;
using System.Linq;
using ConstGenerics.Tests.Shared;
using Xunit;

namespace ConstGenerics.VisualStudio.Tests;

/// <summary>Typing, completion and navigation, which Visual Studio does in its own process and in its compiler service.</summary>
[Collection(nameof(VisualStudio))]
public sealed class EditorTests(VisualStudio visualStudio)
{
    private readonly string _file = visualStudio.Solution.PathOf(SampleSolution.Edited, "Edited.cs");

    [Theory]
    [InlineData("// more", "var b = new Limited<int, 4096>(); if (b.Limit > 5) { limited = new Limited<string, 2 * Limits.Largest - 120>(); }", false)]
    [InlineData("// inside", "public bool Fits(int n) => n < Capacity; public Limited<T, Capacity>? Next;", false)]
    [InlineData("// more", "Limited<string, \"text\">? wrong = null;", true)]
    [InlineData("// more", "limited = new Limited<string, 9>();", true)]
    public void ErrorsWhileTyping(string place, string typed, bool isWrong)
    {
        List<Problem> others = visualStudio.Solution.Expected.ToList();
        try
        {
            // A mistake after it shows when Visual Studio has looked at the code.
            int line = visualStudio.Replace(_file, place, typed + "\n    int noSuchThing = noSuchName;");
            HashSet<Problem> expected = [.. others, new Problem(SampleSolution.Edited, "Edited.cs", line + 1)];
            if (isWrong)
            {
                expected.Add(new Problem(SampleSolution.Edited, "Edited.cs", line));
            }

            List<Problem> shown = visualStudio.WaitForErrorList(problems => problems.ToHashSet().SetEquals(expected));
            Assert.True(expected.SetEquals(shown), string.Join("\n", shown));
        }
        finally
        {
            visualStudio.Undo(_file);
        }
    }

    [Theory]
    [InlineData("// inside", "public int Twice => 2 * Capa", "2 * Capacity")]
    [InlineData("// more", "limited.Lim", "limited.Limit")]
    [InlineData("// more", "new Limited<int, 404>().Lim", "new Limited<int, 404>().Limit")]
    [InlineData("// more", "new Limited<int, Limits.Lar", "new Limited<int, Limits.Largest")]
    public void Completion(string place, string typed, string expected)
    {
        try
        {
            Assert.Contains(expected, visualStudio.Complete(_file, place, typed, expected));
        }
        finally
        {
            visualStudio.Undo(_file);
        }
    }

    [Theory]
    [InlineData("return limited.Limit", "public int Limit => Capacity;")]
    [InlineData("=> Capacity", "public class Limited<T, int Capacity>")]
    [InlineData("Limited<byte, Limits.Largest", "public static class Limits { public const int Largest = 64; }")]
    public void GoToDefinition(string text, string line)
    {
        (string, string) expected = ("Edited.cs", line);
        Assert.Equal(expected, visualStudio.GoToDefinition(_file, text, expected));
    }

    /// <summary>The code as it is written, and not the types that stand for constants.</summary>
    [Theory]
    [InlineData("public class Limited", "class Limited<T, int Capacity>")]
    [InlineData("class Limited<T, int", "struct System.Int32")]
    [InlineData("class Limited<T, int Capacity", "Capacity in Limited<T, int Capacity>")]
    [InlineData("Limit => Capacity", "Capacity in Limited<T, int Capacity>")]
    [InlineData("new Limited<string, 8", "struct System.Int32")]
    [InlineData("return limited", "Limited<string, 8>? limited")]
    public void Hover(string text, string expected)
    {
        string shown = visualStudio.Hover(_file, text, expected);
        Assert.Contains(expected, shown);
        Assert.DoesNotMatch(@"IConst|Digits|\bHex\b", shown);
    }
}

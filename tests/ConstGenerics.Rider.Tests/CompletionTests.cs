using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using ConstGenerics.Tests.Shared;
using Xunit;

namespace ConstGenerics.Rider.Tests;

/// <summary>What Rider lists while a user types, and what it inserts.</summary>
[Collection(nameof(RiderWithoutPlugin))]
public sealed class CompletionTests(RiderWithoutPlugin rider)
{
    public static TheoryData<string> Cases => [.. CompletionCase.All.Select(c => c.Name)];

    [Theory]
    [MemberData(nameof(Cases))]
    public void KnowsConstGenerics(string name)
    {
        int index = Array.FindIndex(CompletionCase.All, c => c.Name == name);
        CompletionCase test = CompletionCase.All[index];
        Assert.True(index < rider.CompletionLists.Count, "Rider didn't show this list.");

        Assert.Contains(test.Listed, rider.CompletionLists[index]);
        string text = File.ReadAllText(test.PathIn(rider.Solution));
        Assert.Contains(test.Inserted, string.Join(' ', text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)));
    }
}

/// <summary>A file of its own in the project <see cref="SampleSolution.Edited"/>, which uses the types there.</summary>
/// <param name="Code">What is typed goes below the line <c>// here</c>.</param>
/// <param name="Typed">Before the list is read.</param>
/// <param name="Then">Typed after that, so that <paramref name="Listed"/> is chosen.</param>
/// <param name="Inserted">What the file has at the end, with single spaces.</param>
internal sealed record CompletionCase(string Name, string Code, string Typed, string Listed, string Then, string Inserted)
{
    public static readonly CompletionCase[] All =
    [
        new("Parameter", /*lang=c#-test*/ """
            public class Doubled<T, int Factor>
            {
                // here
            }
            """, "public int Twice => 2 * Fac", "Factor", "to", "public int Twice => 2 * Factor"),
        new("MemberOfConstant", /*lang=c#-test*/ """
            public class Named<string Label>
            {
                public int Count()
                {
                    // here
                }
            }
            """, "return Label.", "Length", "Leng", "return Label.Length"),
        new("MemberOfConstructed", /*lang=c#-test*/ """
            public class Reader
            {
                public int Read(Limited<int, 404> limited)
                {
                    // here
                }
            }
            """, "return limited.", "Limit", "Lim", "return limited.Limit"),
        new("Constant", /*lang=c#-test*/ """
            public class Holder
            {
                // here
            }
            """, "public Limited<int, Limits.", "Largest", "Lar", "public Limited<int, Limits.Largest"),
        new("PlainConstant", /*lang=c#-test*/ """
            public class Owner
            {
                private const int Smallest = 3;
                // here
            }
            """, "public Limited<int, Small", "Smallest", "e", "public Limited<int, Smallest"),
    ];

    public string PathIn(SampleSolution solution) => solution.PathOf(SampleSolution.Edited, Name + ".cs");

    /// <summary>Before Rider opens the solution.</summary>
    public static void WriteFiles(SampleSolution solution)
    {
        foreach (CompletionCase test in All)
        {
            File.WriteAllText(test.PathIn(solution), test.Code);
        }
    }

    /// <summary>Whether Rider has carried out the script, up to its last line, or not yet.</summary>
    public static bool IsDone(SampleSolution solution)
    {
        try
        {
            return File.ReadAllText(All[^1].PathIn(solution)) != All[^1].Code;
        }
        catch (IOException)
        {
            return false; // Rider is saving it
        }
    }

    /// <summary>Types it all as soon as Rider has the solution. No command can wait until Rider knows the package, only for a time.</summary>
    public static IEnumerable<string> Script =>
    [
        "%delay 15000",
        .. All.SelectMany(test => new[]
        {
            $"%openFile {SampleSolution.Edited}/{test.Name}.cs",
            "%delay 1000",
            $"%goto {Array.FindIndex(test.Code.Split('\n'), line => line.Trim() == "// here") + 1} 1",
            "%executeEditorAction EditorLineEnd",
            "%executeEditorAction EditorEnter",
            "%delayType 50|" + test.Typed,
            "%doComplete",
            "%delay 200",
            "%delayType 50|" + test.Then,
            "%delay 1000",
            "%executeEditorAction EditorChooseLookupItem",
            "%delay 1000",
            "%executeEditorAction SaveAll",
        }),
    ];
}

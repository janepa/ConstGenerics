using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json.Nodes;
using System.Threading.Tasks;
using ConstGenerics.Tests.Shared;
using Xunit;

namespace ConstGenerics.Rider.Tests;

/// <summary>Errors while a user types, tooltips, <b>Go to Declaration</b>, <b>Find Usages</b> and <b>Rename</b>.</summary>
[Collection(nameof(Rider))]
public sealed class EditorTests(Rider rider)
{
    private readonly string _file = rider.Solution.PathOf(SampleSolution.Edited, "Edited.cs");

    [Theory]
    [InlineData("// more", "var b = new Limited<int, 4096>(); if (b.Limit > 5) { limited = new Limited<string, 2 * Limits.Largest - 120>(); }", false)]
    [InlineData("// inside", "public bool Fits(int n) => n < Capacity; public Limited<T, Capacity>? Next;", false)]
    [InlineData("// more", "Limited<string, \"text\">? wrong = null;", true)]
    [InlineData("// more", "limited = new Limited<string, 9>();", true)]
    public async Task ErrorsWhileTyping(string place, string typed, bool isWrong)
    {
        await rider.WaitUntilLoaded();
        string[] lines = (await rider.Read(_file)).Split('\n');
        int line = Array.FindIndex(lines, l => l.Contains(place, StringComparison.Ordinal)) + 1;
        // A mistake after it shows when Rider has looked at the code.
        typed += "\n    int noSuchThing = noSuchName;";
        await rider.Replace(_file, place, typed);
        try
        {
            List<Problem> expected = [new(SampleSolution.Edited, "Edited.cs", line + 1)];
            if (isWrong)
            {
                expected.Add(new Problem(SampleSolution.Edited, "Edited.cs", line));
            }

            await rider.AssertProblems(expected);
        }
        finally
        {
            await rider.Replace(_file, typed, place);
        }
    }

    /// <summary>The code as it is written, and not the types that stand for constants.</summary>
    [Theory]
    [InlineData(SampleSolution.Edited, "Edited.cs", "public class |Limited", "public class Limited<T,int Capacity>")]
    [InlineData(SampleSolution.Edited, "Edited.cs", "Limited<T, |int", "Int32")]
    [InlineData(SampleSolution.Edited, "Edited.cs", "Limited<T, int |Capacity", "Capacity")]
    [InlineData(SampleSolution.Edited, "Edited.cs", "=> |Capacity", "Capacity")]
    [InlineData(SampleSolution.Everything, "Everything.cs", "Planned<|DayOfWeek", "enum DayOfWeek")]
    [InlineData(SampleSolution.Everything, "Everything.cs", "Container<T, |T Value", "T")]
    [InlineData(SampleSolution.Edited, "Edited.cs", "return |limited", "local variable Limited<string,8> limited")]
    [InlineData(SampleSolution.Edited, "Edited.cs", "(|s_field", "private static Limited<byte,64>? s_field")]
    [InlineData(SampleSolution.Started, "Program.cs", "Tools.|Twice", "public static int Twice<int N>()")]
    [InlineData(SampleSolution.Everything, "Everything.cs", "a.|Times", "Matrix<Rows,Other> Times<int Other>(Matrix<Columns,Other> right)")]
    [InlineData(SampleSolution.Everything, "Everything.cs", "|Fourteen", "Container<DayOfWeek,DayOfWeek.Friday>? Fourteen")]
    [InlineData(SampleSolution.Everything, "Everything.cs", "|Sixteen", "Container<int?,null>? Sixteen")]
    [InlineData(SampleSolution.Everything, "Everything.cs", "|Five;", "Container<string,\"ab\">? Five")]
    [InlineData(SampleSolution.Everything, "Everything.cs", "public delegate int |Scale", "public delegate int Scale<int Factor>(int x)")]
    [InlineData(SampleSolution.Compiled, "Compiled.cs", "().|AddRow", "Grid<Rows + 1,Columns> AddRow()")]
    public async Task Hover(string project, string file, string text, string expected)
    {
        await rider.WaitUntilLoaded();
        string shown = (await rider.Hover(rider.Solution.PathOf(project, file), text)).Tooltip;
        Assert.Contains(expected, shown);
        Assert.DoesNotMatch(@"IConst|\bHex\b|\bwhere\b", shown);
    }

    [Theory]
    [InlineData("return limited.|Limit", "public int Limit => Capacity;")]
    [InlineData("=> |Capacity", "public class Limited<T, int Capacity>")]
    [InlineData("Limited<byte, Limits.|Largest", "public static class Limits { public const int Largest = 64; }")]
    public async Task GoToDeclaration(string text, string line)
    {
        await rider.WaitUntilLoaded();
        Assert.StartsWith(line, (await rider.Hover(_file, text)).Declaration.TrimStart());
    }

    /// <summary>A constant and a parameter, both also where Rider's engine expects a type or a value.</summary>
    [Theory]
    [InlineData("Largest", "Biggest", 2)]
    [InlineData("Capacity", "Room", 2)]
    public async Task Rename(string name, string newName, int places)
    {
        await rider.WaitUntilLoaded();
        string before = await rider.Read(_file);
        Assert.Equal(places, before.Split(name).Length - 1);
        await Rename(name, newName);
        try
        {
            await rider.AssertProblems([]);
            Assert.Equal(before.Replace(name, newName), await rider.Read(_file));
        }
        finally
        {
            await Rename(newName, name);
            await rider.AssertProblems([]); // the next test finds the old names
        }

        async Task Rename(string from, string to)
        {
            JsonNode? result = await rider.Ask("rename_refactoring", new JsonObject { ["filePath"] = rider.Relative(_file), ["symbolName"] = from, ["newName"] = to });
            Assert.True(result?["isError"]?.GetValue<bool>() != true, result?.ToJsonString());
        }
    }
}

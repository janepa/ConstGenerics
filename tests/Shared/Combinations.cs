using System.Diagnostics.CodeAnalysis;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace ConstGenerics.Tests.Shared;

/// <summary>
/// The code of the tests in <c>ConstGenerics.Tests/Combinations</c>. Each test compiles and runs its own, and the editors open
/// all of it as one file.
/// </summary>
internal static class Combinations
{
    /// <summary>What each of them can use.</summary>
    [StringSyntax("C#-test")]
    public const string Prelude = """
        #nullable enable
        using System; using System.Collections; using System.Collections.Generic; using System.Globalization; using System.Linq; using System.Linq.Expressions;
        using System.Numerics; using System.Reflection; using System.Runtime.CompilerServices; using System.Runtime.InteropServices; using System.Text; using System.Threading.Tasks;
        public class Container<T, T Value> { public T Get() => Value; public static T Static => Value; }
        public class Buffer<T, int Size> { public T[] Data = new T[Size]; public int Length => Size; }
        public struct Vec<T, int N> where T : struct { public T First; public int Length => N; }
        public static class Limits { public const int Max = 64; public const string Name = "lim"; public static readonly int NotConst = 5; }
        public enum Color { Red, Green = 5, Blue }

        """;

    private static readonly string Folder = Path.Combine(Repository.Folder, "tests", "ConstGenerics.Tests", "Combinations");

    /// <summary>The code of one test. A namespace of its own lets it have <c>using</c>s, and the same names as another.</summary>
    public static string InNamespace(string name, string code) => $"namespace {name}\n{{\n{code}\n}}\n\n";

    /// <summary>The code of all tests, read from their files: the tests of the editors don't have the tests themselves.</summary>
    public static string AsOneFile()
    {
        var all = new StringBuilder(Prelude);
        foreach (string file in Directory.EnumerateFiles(Folder, "*Tests.cs").Order())
        {
            string text = File.ReadAllText(file).ReplaceLineEndings("\n"), name = Path.GetFileNameWithoutExtension(file);
            foreach (Match test in Regex.Matches(text, """
                public Task (?<name>\w+)\(\) => (Returns\([^\n]*, |Compiles\()(?<quotes>"{3,})\n(?<code>.*?)\n {8}\k<quotes>\);
                """, RegexOptions.Singleline))
            {
                all.Append(InNamespace($"{name}.{test.Groups["name"].Value}", Regex.Replace(test.Groups["code"].Value, "^ {8}", "", RegexOptions.Multiline)));
            }

            // [InlineData("int", "K.I * 2", "14")]
            MatchCollection rows = Regex.Matches(text, """^    \[InlineData\("(?<type>([^"\\]|\\.)*)", "(?<constant>([^"\\]|\\.)*)", """, RegexOptions.Multiline);
            if (rows.Count > 0)
            {
                string constants = Regex.Match(text, @"^ {8}static class K\n {8}\{.*?^ {8}\}\n", RegexOptions.Singleline | RegexOptions.Multiline).Value;
                all.Append(InNamespace(name, $"{constants}class All\n{{\n{string.Concat(rows.Select((row, i) => $"    object? _{i} = new Container<{Regex.Unescape(row.Groups["type"].Value)}, {Regex.Unescape(row.Groups["constant"].Value)}>().Get();\n"))}}}"));
            }
        }

        return all.ToString();
    }
}

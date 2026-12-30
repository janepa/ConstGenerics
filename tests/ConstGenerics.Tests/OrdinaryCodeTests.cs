using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.IO;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using ConstGenerics.Tests.Shared;
using Xunit;

namespace ConstGenerics.Tests;

/// <summary>
/// The compiler stays extended in an editor when the package is removed, and other projects may never have had it. So for
/// code without the package, the extended compiler must do exactly what the original one does.
/// </summary>
public sealed class OrdinaryCodeTests
{
    // lang=c#-test
    private static readonly string[] ConstGenerics =
    [
        "class A<T, int N> { int M() => N; }",
        "class A<T, T V> { }",
        "class A<[Obsolete] int N> { }",
        "class A<N> { } class B { A<5> x; A<\"s\"> y = new A<\"s\">(); }",
        "class A<N> { } class B { A<null> x; A<default> y; A<true> z; }",
        "class A<N> { } class B { A<1 + 2> x; A<-1> y; A<(5)> z; A<\"\"\"raw\"\"\"> w; }",
        "class A<N> { const int C = 5; A<C> x; }",
        "class A { void M() { M<5>(); this.M<5>(); int N<int X>() => X; } void M<T>() { } }",
        "class A<in T, out U> { }",
        "class A<N> { } class B { A<[5]> x; }",
    ];

    /// <summary>Valid code with a lot of &lt; and &gt;.</summary>
    [StringSyntax(Language.CSharp)]
    private const string Tricky = """
        using System; using System.Collections.Generic; using System.Linq;
        class A
        {
            bool F(bool x, bool y) => x && y;
            bool G(bool x) => x;
            void M(int a, int b, int c, List<int> list)
            {
                F(a < 4, b > (1)); G(a < 4); var t = (a < 4, b > 1); bool d = a < 4 && b > 5 || a < -1;
                for (int i = 0; i < 10; i++) { } if (a < 'x') { } int shift = a << 4 >> 2; var q = a < 5 ? b : c;
                int[] sizes = new int[a < 5 ? 1 : 2]; var l = list.Where(x => x < 5).Select<int, string>(x => x.ToString()).ToList();
                Func<int, bool> f = x => x < 5; Dictionary<int, List<(int, string)>> nested = new(); string s = $"{(a < 5 ? 1 : 2)}";
                if (a is < 5 and > 1) { } switch (a) { case < 0: break; case > 5: break; } var u = a < sizeof(int); var v = a < Max; var w = a < int.MaxValue;
                goto end; end: ; T? N<T>(T? x) where T : class => x; N<string>(null); var array = new List<int>[5]; _ = typeof(Dictionary<,>);
            }
            const int Max = 5;
        }
        """;

    private static readonly Dictionary<string, List<string>> ProblemsBefore = [];
    private static readonly List<(string Name, string Code, SyntaxNode Tree)> TreesBefore = [];

    /// <summary>What the original compiler does, before the tests extend it.</summary>
    internal static void CompileBefore()
    {
        foreach (string code in ConstGenerics)
        {
            ProblemsBefore[code] = [.. Problems(code)];
        }

        foreach ((string name, string code) in Files())
        {
            TreesBefore.Add((name, code, Parse(code, Language.Ordinary)));
        }
    }

    [Fact]
    public void WithoutThePackageTheErrorsAreThoseOfOrdinaryCSharp()
    {
        Assert.All(ConstGenerics, code =>
        {
            Assert.NotEmpty(ProblemsBefore[code]);
            Assert.Equal(ProblemsBefore[code], Problems(code));
        });
    }

    [Fact]
    public void OrdinaryCodeIsParsedAsBefore()
    {
        Assert.All(TreesBefore, file =>
        {
            Assert.True(file.Tree.IsEquivalentTo(Parse(file.Code, Language.Ordinary)), "different without the package");
            Assert.True(file.Tree.IsEquivalentTo(Parse(file.Code, Language.Installed)), "different with the package");
        });
    }

    [Fact]
    public void OrdinaryCodeHasNoProblems() => Assert.All(Language.Problems(Language.Compile(Tricky)), problem => Assert.StartsWith("CS0219", problem));

    /// <summary>C# postpones the check for obsolete types, because here it would need the attributes while it is reading them.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void AnAssemblyCanHaveAnAttributeOfItsOwn(bool installed)
    {
        // lang=c#-test
        const string Code = "[assembly: Own(typeof(A))] [assembly: Own(typeof(OwnAttribute))] [System.AttributeUsage(System.AttributeTargets.All, AllowMultiple = true)] class OwnAttribute(System.Type type) : System.Attribute { public System.Type Type => type; } [Own(typeof(A))] class A;";
        Assert.Empty(Language.Problems(Language.Compile(Code, installed ? Language.Installed : Language.Ordinary)));
    }

    private static SyntaxNode Parse(string code, CSharpParseOptions options) => CSharpSyntaxTree.ParseText(code, options).GetRoot();

    private static IEnumerable<string> Problems(string code) =>
        Language.Compile("using System;\n" + code, Language.Ordinary).GetDiagnostics().Select(d => d.ToString()).Order(StringComparer.Ordinal);

    /// <summary>
    /// This repository's own code, and that in the folder <c>CONST_GENERICS_CORPUS</c>, if there is one. All of it is
    /// ordinary C#, except the samples.
    /// </summary>
    private static IEnumerable<(string Name, string Code)> Files()
    {
        yield return ("Tricky", Tricky);
        string[] folders = [Path.Combine(Repository.Folder, "src"), Path.Combine(Repository.Folder, "tests"), .. Environment.GetEnvironmentVariable("CONST_GENERICS_CORPUS") is { Length: > 0 } more ? [more] : Array.Empty<string>()];
        foreach (string file in folders.SelectMany(folder => Directory.EnumerateFiles(folder, "*.cs", SearchOption.AllDirectories)))
        {
            if (!file.Split('/', '\\').Any(part => part is "obj" or "bin" or "artifacts") && !file.StartsWith(Path.Combine(Repository.Folder, "samples"), StringComparison.OrdinalIgnoreCase))
            {
                string code = File.ReadAllText(file);
                yield return (file, code);
            }
        }
    }
}

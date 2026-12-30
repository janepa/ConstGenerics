using System.Diagnostics.CodeAnalysis;
using System.IO;
using System.Linq;
using Microsoft.CodeAnalysis;
using Xunit;

namespace ConstGenerics.Tests;

/// <summary>Code that uses a compiled library with const generics, which only has the types that stand for them.</summary>
public sealed class LibraryTests
{
    private static readonly MetadataReference Library = Compile("""
        public class Container<T, T Value> { public T Get() => Value; }
        public class Response<T, int Status> { public int Code => Status; }
        public class Missing : Response<string, 404> { }
        public static class Tools { public static int Twice<int N>() => N * 2; public static T Same<T, T V>() => V; }
        """);

    // lang=c#-test
    [Theory]
    [InlineData("class A { object x = new Container<int, 400>().Get() + new Response<int, 'm'>().Code; }")]
    [InlineData("class A { Response<string, 404> x = new Missing(); }")]
    [InlineData("class A { int x = Tools.Twice<21>(); long y = Tools.Same<long, 5>(); object? z = Tools.Same<object, null>(); }")]
    [InlineData("class A<int N> : Response<int, N> { }")]
    public void Accepts(string code) => Assert.Empty(Language.Problems(Language.Compile(code, null, Library)));

    [Theory]
    [InlineData(/*lang=c#-test*/ "class A { Response<int, \"s\"> x; }", "CG0002 'Status' is a constant of type 'int', so it can't be \"s\"")]
    [InlineData(/*lang=c#-test*/ "class A { Container<int, null> x; }", "CG0002 'Value' is a constant of type 'int', so it can't be null")]
    [InlineData(/*lang=c#-test*/ "class A { Response<string, 500> x = new Missing(); }", "CS0029 Cannot implicitly convert type 'Missing' to 'Response<string, 500>'")]
    public void Reports(string code, string expected) => Assert.Contains(expected, Language.Problems(Language.Compile(code, null, Library)));

    private static MetadataReference Compile([StringSyntax(Language.CSharp)] string code)
    {
        using var output = new MemoryStream();
        Assert.Empty(Language.Compile(code).Emit(output).Diagnostics.Where(d => d.Severity == DiagnosticSeverity.Error));
        return MetadataReference.CreateFromImage(output.ToArray());
    }
}

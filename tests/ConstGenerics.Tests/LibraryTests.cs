using System.Diagnostics.CodeAnalysis;
using System.IO;
using System.Linq;
using System.Runtime.Loader;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Xunit;

namespace ConstGenerics.Tests;

/// <summary>Code that uses a compiled library with const generics, which only has the types that stand for them.</summary>
public sealed class LibraryTests
{
    private static readonly MetadataReference Library = Compile("""
        public class Container<T, T Value> { public T Get() => Value; }
        public class Response<T, int Status> { public int Code => Status; }
        public class Missing : Response<string, 404> { }
        public class Matrix<int Rows, int Columns> { public Matrix<Rows + 1, Columns> AddRow() => new(); public const int Cells = Rows * Columns; public Matrix<Rows, Columns * 2>? Wide; }
        public interface IGrow<int N> { Matrix<N + 1, N> Grow(); }
        public static class Tools { public static int Twice<int N>() => N * 2; public static T Same<T, T V>() => V; }
        """);

    // lang=c#-test
    [Theory]
    [InlineData("class A { object x = new Container<int, 400>().Get() + new Response<int, 'm'>().Code; }")]
    [InlineData("class A { Response<string, 404> x = new Missing(); }")]
    [InlineData("class A { int x = Tools.Twice<21>(); long y = Tools.Same<long, 5>(); object? z = Tools.Same<object?, null>(); }")]
    [InlineData("class A<int N> : Response<int, N> { }")]
    [InlineData("class A { Matrix<3, 2> x = new Matrix<2, 2>().AddRow(); Matrix<4, 2> y = new Matrix<2, 2>().AddRow().AddRow(); }")]
    [InlineData("class A<int N> { Matrix<N + 2, N> M(Matrix<N, N> matrix) => matrix.AddRow().AddRow(); int Cells => Matrix<N, 2>.Cells; }")]
    [InlineData("class A<int N> { Matrix<3, 4>? x = new Matrix<3, 2>().Wide; Matrix<N, N + N>? y = new Matrix<N, N>().Wide; }")]
    [InlineData("class A : IGrow<5> { public Matrix<6, 5> Grow() => new(); }")]
    public void Accepts(string code) => Assert.Empty(Language.Problems(Language.Compile(code, null, Library)));

    [Theory]
    [InlineData(/*lang=c#-test*/ "class A { Response<int, \"s\"> x; }", "CG0002 'Status' is a constant of type 'int', so it can't be \"s\"")]
    [InlineData(/*lang=c#-test*/ "class A { Container<int, null> x; }", "CG0002 'Value' is a constant of type 'int', so it can't be null")]
    [InlineData(/*lang=c#-test*/ "class A { Matrix<4, 2> x = new Matrix<2, 2>().AddRow(); }", "CS0029 Cannot implicitly convert type 'Matrix<3, 2>' to 'Matrix<4, 2>'")]
    [InlineData(/*lang=c#-test*/ "class A { Matrix<3, 5>? x = new Matrix<3, 2>().Wide; }", "CS0029 Cannot implicitly convert type 'Matrix<3, 4>' to 'Matrix<3, 5>'")]
    [InlineData(/*lang=c#-test*/ "class A { Response<string, 500> x = new Missing(); }", "CS0029 Cannot implicitly convert type 'Missing' to 'Response<string, 500>'")]
    public void Reports(string code, string expected) => Assert.Contains(expected, Language.Problems(Language.Compile(code, null, Library)));

    /// <summary>Base classes, constraints and structs with calculated constants, whose extra parameters are only in the compiled file.</summary>
    private const string Calculated = """
        public class Row<int N> { public int Length => N; public virtual string Show() => $"row {N}"; }
        public interface ISize<int N> { int Size => N; }
        public class Longer<int N> : Row<N + 1>, ISize<N * 2> { public Row<N + 1> Make() => new(); public virtual Longer<N> Again() => this; }
        public struct Cells<int N> { public int First; public int Length => N; }
        public class Holder<int N> { public Cells<N + 1> Cells; }
        public class Table<int N> { public class Header : Row<N + 1> { } public class Wide<T, int M> : Row<N + M> { public string Name => typeof(T).Name; } }
        public class Reader<T, int N> where T : Row<N + 1> { public virtual int Read(T row) => row.Length; }
        public abstract class Any<int K> { public abstract int Read<T, int N>(T row) where T : Row<N + K>; }
        public class Two : Any<2> { public override int Read<T, int N>(T row) => row.Length; }
        public interface IMake<int N> { Longer<N> Make(); int Use<T, int M>(T row) where T : Row<M + N>; }
        public class Five : IMake<5> { public virtual Longer<5> Make() => new(); public virtual int Use<T, int M>(T row) where T : Row<M + 5> => row.Length; }
        public abstract class Maker<int N> { public abstract Row<N + 1> Make(); public abstract Longer<N> MakeLonger(); }
        public class FiveMaker : Maker<5> { public override Row<6> Make() => new(); public override Longer<5> MakeLonger() => new(); }
        public class Clamp<int N, string S> : Container<string, S + (N > 10 ? "!" : "?")> { }
        public class Next<Color C> : Container<Color, C + 1> { }
        """;

    // lang=c#-test
    [Theory]
    [InlineData("new Longer<5>().Make().Show() + ((ISize<10>)new Longer<5>()).Size", "", "row 610")]
    [InlineData("new Mine<4>().Show() + (new Mine<4>() is Row<9>)", "class Mine<int N> : Longer<N * 2> { public override string Show() => \"mine \" + base.Show(); }", "mine row 9True")]
    [InlineData("new Mine<5>().Again().Length + new Mine<5>().Mark", "class Mine<int N> : Longer<N> { public string Mark => \"!\"; public override Longer<N> Again() => new Mine<N>(); }", "6!")]
    [InlineData("new User<5>().Go()", "class User<int M> { public string Go() => new Longer<M>().Make().Show() + new Holder<M>().Cells.Length; }", "row 66")]
    [InlineData("new Mine<5>().Sum()", "class Mine<int N> : Holder<N> { Cells<N + 1> _own; public int Sum() { Cells = _own; Cells.First = 1; return Cells.Length + Cells.First; } }", "7")]
    [InlineData("new Table<5>.Header().Show() + new Table<5>.Wide<string, 3>().Show() + new Table<5>.Wide<string, 3>().Name", "", "row 6row 8String")]
    [InlineData("new User<5>().Go()", "class User<int M> { public string Go() => new Table<M>.Header().Show() + new Table<M>.Wide<int, M>().Show(); }", "row 6row 10")]
    [InlineData("new Mine().Show() + new Mine<4>().Show()", "class Mine : Table<5>.Header { } class Mine<int N> : Table<N>.Wide<int, 1> { }", "row 6row 5")]
    [InlineData("new Reader<Longer<5>, 5>().Read(new()) + new Mine<Row<6>, 5>().Read(new())", "class Mine<T, int N> : Reader<T, N> where T : Row<N + 1> { public override int Read(T row) => base.Read(row) * 2; }", "18")]
    [InlineData("new Two().Read<Row<7>, 5>(new()) + new Three().Read<Row<8>, 5>(new()) + new Mine<4>().Read<Row<9>, 5>(new())", "class Three : Any<3> { public override int Read<T, int N>(T row) => row.Length * 10; } class Mine<int K> : Any<K> { public override int Read<T, int N>(T row) => row.Length * 100; }", "987")]
    [InlineData("((Any<2>)new Mine()).Read<Row<7>, 5>(new())", "class Mine : Two { public override int Read<T, int M>(T row) => base.Read<T, M>(row) + 1; }", "8")]
    [InlineData("((IMake<5>)new Five()).Make().Length + ((IMake<5>)new Five()).Use<Row<7>, 2>(new())", "", "13")]
    [InlineData("((IMake<5>)new Mine()).Make().Length + ((IMake<5>)new Mine()).Use<Row<7>, 2>(new())", "class Mine : Five { public override Longer<5> Make() => new(); public override int Use<T, int M>(T row) => 10; }", "16")]
    [InlineData("((IMake<3>)new Mine<3>()).Make().Length + ((IMake<3>)new Mine<3>()).Use<Row<7>, 4>(new())", "class Mine<int N> : IMake<N> { public Longer<N> Make() => new(); public int Use<T, int M>(T row) where T : Row<M + N> => row.Length; }", "11")]
    [InlineData("((Maker<5>)new Mine()).Make().Show() + ((Maker<5>)new Mine()).MakeLonger().Show()", "class Mine : FiveMaker { public override Row<6> Make() => new Longer<5>(); public override Longer<5> MakeLonger() => new(); }", "row 6row 6")]
    [InlineData("new Clamp<50, \"a\">().Get() + new Clamp<5, \"b\">().Get() + new Next<Color.Red>().Get()", "", "a!b?1")]
    public void Runs(string expression, string declarations, string expected)
    {
        using var output = new MemoryStream();
        Assert.Empty(Language.Compile(Language.Prelude + Calculated).Emit(output, cancellationToken: TestContext.Current.CancellationToken).Diagnostics.Where(d => d.Severity == DiagnosticSeverity.Error));
        AssemblyLoadContext.Default.LoadFromStream(new MemoryStream(output.ToArray()));
        CSharpCompilation program = Language.Compile($"{declarations} public static class Program {{ public static object? Run() => \"\" + ({expression}); }}", null, MetadataReference.CreateFromImage(output.ToArray()));
        Assert.Empty(Language.Problems(program));
        Assert.Equal(expected, Language.Load(program).GetType("Program")!.GetMethod("Run")!.Invoke(null, null));
    }

    private static MetadataReference Compile([StringSyntax(Language.CSharp)] string code)
    {
        using var output = new MemoryStream();
        Assert.Empty(Language.Compile(code).Emit(output).Diagnostics.Where(d => d.Severity == DiagnosticSeverity.Error));
        return MetadataReference.CreateFromImage(output.ToArray());
    }
}

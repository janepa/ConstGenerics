using Xunit;

namespace ConstGenerics.Tests;

/// <summary>Where parameters such as <c>int N</c> can be declared, and how code uses them.</summary>
public sealed class DeclarationTests
{
    // lang=c#-test
    [Theory]
    [InlineData("class A<int N> { public int P => N; }", "new A<5>().P", 5)]
    [InlineData("struct A<int N> { public int P => N; }", "new A<5>().P", 5)]
    [InlineData("class A<string S> { public string P => S; } class B { public static readonly A<nameof(B)> Field = new(); }", "B.Field.P", "B")]
    [InlineData("class A<int N, T, char C> { public string P => N + typeof(T).Name + C; }", "new A<5, string, 'x'>().P", "5Stringx")]
    [InlineData("record A<string Name, int N>(int X) { public string P => Name + N + X; }", "new A<\"x\", 1>(2).P", "x12")]
    [InlineData("interface I<int V> { int Version => V; } class A : I<7>;", "((I<7>)new A()).Version", 7)]
    [InlineData("delegate int Scale<int Factor>(int x);", "((Scale<10>)(x => x * 10))(3)", 30)]
    [InlineData("class Base<int Max> { public virtual string Info() => \"max \" + Max; } class A : Base<8> { public override string Info() => \"A \" + base.Info(); }", "new A().Info()", "A max 8")]
    [InlineData("class Outer<int A> { public class Inner<int B> { public int Product => A * B; } }", "new Outer<2>.Inner<3>().Product", 6)]
    [InlineData("class A<T, int N> where T : class { public int P => N; }", "new A<string, 5>().P", 5)]
    [InlineData("class A<int N> where N : struct { public int P => N; }", "new A<5>().P", 5)]
    [InlineData("partial class A<int N> { } partial class A<int N> { public int P => N; }", "new A<5>().P", 5)]
    [InlineData("class A<DayOfWeek Day> { public string P => Day.ToString(); }", "new A<DayOfWeek.Friday>().P", "Friday")]
    [InlineData("class A<string S> { public int P => S.Length + S[0]; }", "new A<\"b\">().P", 99)]
    [InlineData("[AttributeUsage(AttributeTargets.Class)] class LimitAttribute<int N> : Attribute { public int Max => N; } [Limit<5>] class A;", "typeof(A).GetCustomAttributes(false).OfType<LimitAttribute<5>>().Single().Max", 5)]
    [InlineData("[AttributeUsage(AttributeTargets.GenericParameter)] class MarkAttribute : Attribute; class A<[Mark] int N> { public int P => N; }", "new A<5>().P", 5)]
    public void Types(string declaration, string expression, object expected) => Assert.Equal(expected, Language.Evaluate(expression, declaration));

    /// <summary>A source generator that doesn't know constants writes its part of the class without the type of <c>N</c>.</summary>
    // lang=c#-test
    [Theory]
    [InlineData("partial class A<int N> { } partial class A<N> { public int P => N; }", "new A<5>().P", 5)]
    [InlineData("partial class A<N> { public int P => N; } partial class A<int N> { }", "new A<5>().P", 5)]
    [InlineData("partial class A<N> { } partial class A<int N> { public int P => N; } partial class A<N> { public int Q => N + P; }", "new A<5>().Q", 10)]
    [InlineData("partial class A<T, int N> { } partial class A<T, N> where T : class { public int P => N; }", "new A<string, 5>().P", 5)]
    [InlineData("partial class A<T, int N> where T : class { } partial class A<T, N> { public int P => N; }", "new A<string, 5>().P", 5)]
    [InlineData("partial class A<T, T V> { } partial class A<T, V> { public T P => V; }", "new A<string, \"x\">().P", "x")]
    [InlineData("partial class A<DayOfWeek Day> { } partial class A<Day> { public string P => Day.ToString(); }", "new A<DayOfWeek.Friday>().P", "Friday")]
    [InlineData("partial struct A<int N> { } partial struct A<N> { public int P => N; }", "new A<5>().P", 5)]
    [InlineData("partial record A<int N>(int X) { } partial record A<N> { public int P => N + X; }", "new A<5>(2).P", 7)]
    [InlineData("partial interface I<in T, int N> { } partial interface I<in T, N> { int P => N; } class A : I<string, 5>;", "((I<string, 5>)new A()).P", 5)]
    [InlineData("partial class A<int N> { public partial class B<int M> { } } partial class A<N> { partial class B<M> { public int P => N * M; } }", "new A<5>.B<2>().P", 10)]
    [InlineData("class Base<int N> { public int P => N; } partial class A<int N> : Base<N + 1> { } partial class A<N> { public int Q => P + N; }", "new A<5>().Q", 11)]
    public void PartsWithoutTheType(string declaration, string expression, object expected) => Assert.Equal(expected, Language.Evaluate(expression, declaration));

    // lang=c#-test
    [Theory]
    [InlineData("Tools.Twice<21>()", 42)]
    [InlineData("Tools.Twice<'m'>()", 218)]
    [InlineData("Tools.Same<string, \"v\">()", "v")]
    [InlineData("Tools.SizeOf(new Buffer<byte, 256>())", 256)] // inferred
    [InlineData("((Func<int>)Tools.Twice<4>)()", 8)]
    [InlineData("5.Shift<7>()", 12)]
    [InlineData("new A().Plus<4>(5)", 9)]
    [InlineData("new A()?.Plus<4>(5)", 9)]
    [InlineData("Counter<1>.Next() + Counter<1>.Next() + Counter<2>.Next()", 4)] // 1 + 2 + 1
    public void Methods(string expression, object expected) => Assert.Equal(expected, Language.Evaluate(expression, """
        class A { public int Plus<int N>(int x) => x + N; }
        static class Extensions { public static int Shift<int N>(this int x) => x + N; }
        static class Counter<int N> { static int n; public static int Next() => ++n; }
        """));

    [Fact]
    public void LocalFunctions() => Assert.Equal(15, Language.Run("int Add<int N>(int x) => x + N; return Add<5>(10);"));

    [Fact]
    public void OverloadsForDifferentConstants() => Assert.Equal("ok missing", Language.Evaluate(
        "Handler.Handle(new Response<int, 200>()) + \" \" + Handler.Handle(new Response<int, 404>())",
        """
        class Response<T, int Status>;
        static class Handler { public static string Handle(Response<int, 200> ok) => "ok"; public static string Handle(Response<int, 404> missing) => "missing"; }
        """));

    /// <summary>In a loop, a pattern, a lambda, a static field, the size of an array, and so on.</summary>
    [Fact]
    public void UsesOfAParameter() => Assert.Equal("low 12 high", Language.Evaluate(
        "new Levels<3>().Name + \" \" + new Levels<3>().Loop() + \" \" + new Levels<30>().Name",
        """
        class Levels<int N>
        {
            private readonly int[] _data = new int[N];
            private static readonly int Double = N * 2;
            private Func<int> _lambda = () => N;
            public string Name => N switch { < 10 => "low", _ => "high" };
            public int Loop() { int sum = 0; for (int i = 0; i < N; i++) sum++; Span<byte> s = stackalloc byte[N]; return sum + s.Length + _data.Length + _lambda() + Double - 2 * N; }
        }
        """));

    [Fact]
    public void ParametersArePassedOn() => Assert.Equal("2x4 10", Language.Run(
        "var a = new Matrix<2, 3>(); var b = new Matrix<3, 4>(); a.Cells[0] = 2; b.Cells[3] = 5; var c = a.Times(b); return c.Size + \" \" + c.Cells[3];",
        """
        class Matrix<int Rows, int Columns>
        {
            public double[] Cells = new double[Rows * Columns];
            public string Size => $"{Rows}x{Columns}";
            public Matrix<Rows, Other> Times<int Other>(Matrix<Columns, Other> right)
            {
                var result = new Matrix<Rows, Other>();
                for (int r = 0; r < Rows; r++)
                    for (int c = 0; c < Other; c++)
                        for (int i = 0; i < Columns; i++)
                            result.Cells[r * Other + c] += Cells[r * Columns + i] * right.Cells[i * Other + c];
                return result;
            }
        }
        """));

    // lang=c#-test
    [Theory]
    [InlineData("o is Container<int, 5>", true)]
    [InlineData("o is Container<int, 6>", false)]
    [InlineData("o is Container<int, 5> five ? five.Get() : 0", 5)]
    [InlineData("((Container<int, 5>)o).Get()", 5)]
    [InlineData("(o as Container<int, 6>) == null", true)]
    [InlineData("o switch { Container<int, 4> => \"four\", Container<int, 5> { } => \"five\", _ => \"?\" }", "five")]
    [InlineData("typeof(Container<,>).GetGenericArguments().Length", 2)]
    [InlineData("new Small().Get()", 5)]
    [InlineData("new List<Container<int, 5>> { new(), new() }.Sum(x => x.Get())", 10)]
    [InlineData("new Dictionary<string, List<Container<int, 5>>>().Count", 0)]
    [InlineData("new Container<int, 5>[] { new() }[0].Get()", 5)]
    [InlineData("default(Container<int, 5>) == null", true)]
    [InlineData("((Container<int, 5> First, Container<int, 6> Second))(new(), new()) is var pair ? pair.First.Get() + pair.Second.Get() : 0", 11)]
    public void TypesInCode(string expression, object expected) =>
        Assert.Equal(expected, Language.Run($"object o = new Container<int, 5>(); return {expression};", "class Small : Container<int, 5>;"));
}

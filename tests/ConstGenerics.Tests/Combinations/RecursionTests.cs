using System.Threading.Tasks;
using Xunit;

namespace ConstGenerics.Tests.Combinations;

/// <summary>Methods and types that use themselves with another constant.</summary>
public sealed class RecursionTests : CombinationTests
{
    [Fact]
    public Task Sum() => Returns("45 5050", """
        class U { public static int Sum<int N>() => N == 0 ? 0 : N + Sum<N - 1>(); }

        static class P { public static object? Run() => U.Sum<9>() + " " + U.Sum<100>(); }
        """);

    [Fact]
    public Task LazyPropertyThatNeverEnds() => Returns("5", """
        class Matrix<int R>
        {
            Matrix<R + 1>? t;
            public Matrix<R + 1> Taller => t ??= new();
            public int V => R;
        }

        static class P { public static object? Run() => new Matrix<4>().Taller.V; }
        """);

    [Fact]
    public Task TwoMethodsThatCallEachOther() => Returns("True", """
        class U
        {
            public static bool Even<int N>() => N == 0 || Odd<N - 1>();
            static bool Odd<int N>() => N != 0 && Even<N - 1>();
        }

        static class P { public static object? Run() => U.Even<8>(); }
        """);

    [Fact]
    public Task RecursionThatReturns() => Returns("0", """
        class U
        {
            static int F<int N>()
            {
                if (N == 10) { return 0; }
                return F<N + 1>();
            }
            public static int X() => F<1>();
        }

        static class P { public static object? Run() => U.X(); }
        """);

    [Fact]
    public Task EndThatDependsOnAnArgument() => Returns("3", """
        class U { public static int F<int N>(int limit) => N >= limit ? N : F<N + 1>(limit); }

        static class P { public static object? Run() => U.F<0>(3); }
        """);

    [Fact]
    public Task RecursionInASwitchExpression() => Returns("0", """
        class U
        {
            static int F<int N>() => N switch { 0 => 0, _ => F<N - 2>() };
            public static int X() => F<6>();
        }

        static class P { public static object? Run() => U.X(); }
        """);

    [Fact]
    public Task LambdaRunsLater() => Returns("ok", """
        class U<int N> { public Func<object> F => () => new U<N + 1>().F; }

        static class P { public static object? Run() => new U<1>().F is null ? "" : "ok"; }
        """);

    [Fact]
    public Task IteratorRunsLater() => Returns("0,1,2", """
        class U
        {
            public static IEnumerable<int> F<int N>()
            {
                yield return N;
                foreach (int x in F<N + 1>()) yield return x;
            }
        }

        static class P { public static object? Run() => string.Join(",", U.F<0>().Take(3)); }
        """);

    [Fact]
    public Task VirtualMethod() => Returns("1", """
        class A<int N> { public virtual int F() => 1 + new A<N + 1>().F(); }
        class B<int N> : A<N> { public override int F() => 1; }

        static class P { public static object? Run() => new B<1>().F(); }
        """);

    [Fact]
    public Task RecursionWithTheSameConstants() => Returns("0", """
        class U
        {
            static int F<int N>(int k) => k == 0 ? 0 : F<N>(k - 1);
            public static int X() => F<1>(5);
        }

        static class P { public static object? Run() => U.X(); }
        """);

    [Fact]
    public Task DivisionBehindACondition() => Returns("", """
        class Box<int N> { }
        class U
        {
            static object? F<int N>() => N == 0 ? null : new Box<10 / N>();
            public static object? X() => F<0>();
        }

        static class P { public static object? Run() => U.X()?.ToString() ?? ""; }
        """);

    [Fact]
    public Task DivisionOfDoublesByZero() => Returns("Infinity", """
        class Box<double D> { public double V => D; }
        class U<double R> { public Box<R / 0> A => new(); }

        static class P
        {
            public static object? Run() => new U<1.0>().A.V.ToString(System.Globalization.CultureInfo.InvariantCulture);
        }
        """);

    [Fact]
    public Task RecursionThatThrows() => Returns("ok", """
        class U
        {
            public static int F<int N>()
            {
                if (N > 3) throw new Exception("ok");
                return F<N + 1>();
            }
        }

        static class P
        {
            public static object? Run()
            {
                try
                {
                    U.F<0>();
                    return "";
                }
                catch (Exception e)
                {
                    return e.Message;
                }
            }
        }
        """);

    [Fact]
    public Task CalculationsThatGrow() => Returns("1", """
        class U
        {
            public static int F<int N>() => N > 5 ? 1 : G<N>();
            static int G<int N>() => F<N * 2 + 1>();
            static int H<int N>() => H<N / 2 + 1>();
            static int I<int A, int B>() => I<A * B + 1, B * B + A>();
        }

        static class P { public static object? Run() => U.F<0>(); }
        """);

    [Fact]
    public Task TypesThatGrow() => Returns("1", """
        class U { public static int F<T, int N>() => N == 50 ? 1 : F<List<T>, N + 1>(); }

        static class P { public static object? Run() => U.F<int, 0>(); }
        """);

    [Fact]
    public Task StringsThatGrow() => Returns("60", """
        class U { public static int F<string S, int N>() => N == 0 ? S.Length : F<S + "ab", N - 1>(); }

        static class P { public static object? Run() => U.F<"", 30>(); }
        """);
}

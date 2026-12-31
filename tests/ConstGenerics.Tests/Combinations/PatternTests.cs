using System.Threading.Tasks;
using Xunit;

namespace ConstGenerics.Tests.Combinations;

/// <summary>Parameters in <c>case</c>s and patterns: <c>value is N</c>.</summary>
public sealed class PatternTests : CombinationTests
{
    [Fact]
    public Task TypeInInterpolatedString() => Returns("True False, True, True, True ", """"
        class Row<int N> { }

        static class P
        {
            public static object? Run()
            {
                object row = new Row<5>();
                return $"{row is Row<5>} {row is Row<6>}, " + $@"{row is Row<4 + 1>}, " + $"""{row is Row<5>}, """ + $"{row is Row<5>,-5}";
            }
        }
        """");

    [Fact]
    public Task CaseWithAParameter() => Returns("n zero other", """
        class A<int N>
        {
            public static string M(int v)
            {
                switch (v)
                {
                    case 0: return "zero";
                    case N: return "n";
                    default: return "other";
                }
            }
        }

        static class P { public static object? Run() => A<5>.M(5) + " " + A<5>.M(0) + " " + A<5>.M(6); }
        """);

    [Fact]
    public Task SwitchExpression() => Returns("same next less more", """
        class A<int N>
        {
            public static string M(int v) => v switch { N => "same", N + 1 => "next", < N => "less", _ => "more" };
        }

        static class P
        {
            public static object? Run() => A<5>.M(5) + " " + A<5>.M(6) + " " + A<5>.M(3) + " " + A<5>.M(9);
        }
        """);

    [Fact]
    public Task IsWithAParameter() => Returns("True False True True", """
        class A<int N>
        {
            public static bool M(int v) => v is N;
            public static bool K(int v) => v is not N;
            public static bool O(object v) => v is N;
            public static bool U(long v) => v is N;
        }

        static class P
        {
            public static object? Run() => A<5>.M(5) + " " + A<5>.K(5) + " " + A<5>.O(5) + " " + A<5>.U(5);
        }
        """);

    [Fact]
    public Task ObjectAndNullable() => Returns("n null s x n - -", """
        class A<int N>
        {
            public static string M(object v) => v switch { N => "n", null => "null", string => "s", _ => "x" };
            public static string Q(int? v) => v switch { N => "n", _ => "-" };
        }

        static class P
        {
            public static object? Run() =>
                A<5>.M(5) + " " + A<5>.M(null!) + " " + A<5>.M("") + " " + A<5>.M(6) + " " + A<5>.Q(5) + " " + A<5>.Q(6) + " " + A<5>.Q(null);
        }
        """);

    [Fact]
    public Task Strings() => Returns("yes no no", """
        class A<string S> { public static string M(string v) => v switch { S => "yes", _ => "no" }; }

        static class P
        {
            public static object? Run() => A<"ab">.M("ab") + " " + A<"ab">.M("abc") + " " + A<"ab">.M(null!);
        }
        """);

    [Fact]
    public Task NullString() => Returns("yes no", """
        class A<T, T S> { public static string M(T? v) => v switch { S => "yes", _ => "no" }; }

        static class P { public static object? Run() => A<string?, null>.M(null!) + " " + A<string?, null>.M("a"); }
        """);

    [Fact]
    public Task BoolEnumCharDecimalDouble() => Returns("True True True True True False", """
        enum E { X, Y }
        class A<bool B, E C, char D, decimal F, double G>
        {
            public static bool M(bool v) => v is B;
            public static bool M(E v) => v is C;
            public static bool M(char v) => v is D;
            public static bool M(decimal v) => v is F;
            public static bool M(double v) => v is G;
        }

        static class P
        {
            public static object? Run()
            {
                string s = A<true, E.Y, 'q', 1.50m, double.NaN>.M(true) + " " + A<true, E.Y, 'q', 1.50m, double.NaN>.M(E.Y);
                s += " " + A<true, E.Y, 'q', 1.50m, double.NaN>.M('q') + " " + A<true, E.Y, 'q', 1.50m, double.NaN>.M(1.5m);
                s += " " + A<true, E.Y, 'q', 1.50m, double.NaN>.M(double.NaN) + " " + A<true, E.Y, 'q', 1.50m, 2.5>.M(double.NaN);
                return s;
            }
        }
        """);

    [Fact]
    public Task ValueOfATypeParameter() => Returns("True False True", """
        class A<T, T V> { public static bool M(T v) => v is V; }

        static class P
        {
            public static object? Run() =>
                A<int, 5>.M(5) + " " + A<string, "a">.M("b") + " " + A<object?, null>.M(null);
        }
        """);

    [Fact]
    public Task Combinators() => Returns("a a b c", """
        class A<int N, int M>
        {
            public static string K(int v) => v switch { N or M => "a", > N and < M => "b", _ => "c" };
        }

        static class P
        {
            public static object? Run() => A<3, 7>.K(3) + " " + A<3, 7>.K(7) + " " + A<3, 7>.K(5) + " " + A<3, 7>.K(8);
        }
        """);

    [Fact]
    public Task NestedPatterns() => Returns("True True True False", """
        class A<int N>
        {
            public static bool U(string s) => s is { Length: N };
            public static bool L(int[] s) => s is [N, .., N];
            public static bool T((int, int) t) => t is (N, _);
        }

        static class P
        {
            public static object? Run() =>
                A<3>.U("abc") + " " + A<3>.L([3, 1, 3]) + " " + A<3>.T((3, 4)) + " " + A<3>.U(null!);
        }
        """);

    [Fact]
    public Task WhenAndGotoCase() => Returns("n1 n2 n", """
        class A<int N>
        {
            public static string M(int v, int w)
            {
                switch (v)
                {
                    case N when w > 0: return "n" + w;
                    case 0: goto case N;
                    case N: return "n";
                    default: return "-";
                }
            }
        }

        static class P { public static object? Run() => A<5>.M(5, 1) + " " + A<5>.M(5, 2) + " " + A<5>.M(0, 0); }
        """);

    [Fact]
    public Task ConstsInCases() => Returns("next copy -", """
        class A<int N>
        {
            const int Next = N + 1;
            public static string M(int v)
            {
                const int Copy = N;
                switch (v)
                {
                    case Next: return "next";
                    case Copy: return "copy";
                }
                return "-";
            }
        }

        static class P { public static object? Run() => A<5>.M(6) + " " + A<5>.M(5) + " " + A<5>.M(4); }
        """);

    [Fact]
    public Task InIteratorAsyncLambda() => Returns("1 n n", """
        class A<int N>
        {
            public static IEnumerable<string> I(int v)
            {
                switch (v)
                {
                    case N: yield return "n"; break;
                    default: yield return "1"; break;
                }
            }
            public static async Task<string> S(int v)
            {
                await Task.Yield();
                return v switch { N => "n", _ => "1" };
            }
            public static Func<int, bool> F => v => v is N;
        }

        static class P
        {
            public static object? Run() => A<5>.I(3).First() + " " + A<5>.S(5).Result + " " + (A<5>.F(5) ? "n" : "1");
        }
        """);

    [Fact]
    public Task PatternAndCalculatedType() => Returns("hit miss 6", """
        class Box<int N> { public int V => N; }
        class U
        {
            public static string M<int N>(int v)
            {
                var b = new Box<N + 1>();
                return v is N ? "hit" : v is N + 1 ? b.V + "" : "miss";
            }
        }

        static class P { public static object? Run() => U.M<5>(5) + " " + U.M<5>(1) + " " + U.M<5>(6); }
        """);

    [Fact]
    public Task Byte() => Returns("True", """
        class A<byte N> { public static bool M(int v) => v is N; }

        static class P { public static object? Run() => A<5>.M(5); }
        """);

    [Fact]
    public Task VarPatternAndType() => Returns("5", """
        class A<int N> { public static int M(object v) => v is int x and N ? x : 0; }

        static class P { public static object? Run() => A<5>.M(5); }
        """);

    [Fact]
    public Task TypeParametersStillTypes() => Returns("True False", """
        class A<T, int N> { public static bool M(object v) => v is T; }

        static class P { public static object? Run() => A<string, 5>.M("") + " " + A<string, 5>.M(1); }
        """);
}

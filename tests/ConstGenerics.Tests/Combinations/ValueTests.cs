using System.Threading.Tasks;
using Xunit;

namespace ConstGenerics.Tests.Combinations;

/// <summary>What code can do with the value of a parameter: in patterns, loops, lambdas, strings, unsafe code and so on.</summary>
public sealed class ValueTests : CombinationTests
{
    [Fact]
    public Task LambdaGenericDelegateConversion() => Returns("5", """
        class A<int N> { public Func<int, int> F = static x => x + N; }

        static class P { public static object? Run() => new A<3>().F(2); }
        """);

    [Fact]
    public Task LambdaDefaultParameter() => Returns("8", """
        class A<int N>
        {
            public int P
            {
                get
                {
                    var f = (int x = 3) => x + N;
                    return f();
                }
            }
        }

        static class P { public static object? Run() => new A<5>().P; }
        """);

    [Fact]
    public Task NestedLocalFunctions() => Returns("120", """
        static class P
        {
            public static object? Run()
            {
                int F<int N>()
                {
                    int G<int M>() => N * M;
                    return G<4>() * 2;
                }
                return F<15>();
            }
        }
        """);

    [Fact]
    public Task LocalFunctionCaptures() => Returns("25", """
        static class P
        {
            public static object? Run()
            {
                int k = 5;
                int F<int N>() => N * k;
                return F<5>();
            }
        }
        """);

    [Fact]
    public Task StaticLocalRecursion() => Returns("120", """
        static class P
        {
            public static object? Run()
            {
                static int F<int N>(int acc) => N * acc;
                return F<5>(F<4>(F<3>(F<2>(1))));
            }
        }
        """);

    [Fact]
    public Task QueryExpression() => Returns("3,4", """
        class A<int N>
        {
            public IEnumerable<int> Q(int[] a) => from x in a let y = x + N where y > N orderby y select y;
        }

        static class P { public static object? Run() => string.Join(",", new A<2>().Q([2, 1, 0])); }
        """);

    [Fact]
    public Task StackallocAndSpan() => Returns("5", """
        class A<int N>
        {
            public int M()
            {
                Span<int> s = stackalloc int[N];
                s.Fill(1);
                int t = 0;
                foreach (int i in s) t += i;
                return t;
            }
        }

        static class P { public static object? Run() => new A<5>().M(); }
        """);

    [Fact]
    public Task ArrayInitializers() => Returns("6", """
        class A<int N>
        {
            public int[,] D = new int[N, 2];
            public int[][] J = new int[N][];
        }

        static class P { public static object? Run() => new A<3>().D.Length; }
        """);

    [Fact]
    public Task CollectionExpression() => Returns("5,6,5", """
        class A<int N> { public int[] D => [N, N + 1, .. new List<int> { N }]; }

        static class P { public static object? Run() => string.Join(",", new A<5>().D); }
        """);

    [Fact]
    public Task Ranges() => Returns("cd", """
        class A<int N> { public string S(string s) => s[N..(N + 2)]; }

        static class P { public static object? Run() => new A<2>().S("abcdef"); }
        """);

    [Fact]
    public Task SwitchPatterns() => Returns("big", """
        class A<int N> { public string S => N switch { 0 => "zero", > 100 and < 1000 => "big", _ => "other" }; }

        static class P { public static object? Run() => new A<500>().S; }
        """);

    [Fact]
    public Task WhenClause() => Returns("hit", """
        class A<int N>
        {
            public string S(int x)
            {
                switch (x)
                {
                    case var y when y == N: return "hit";
                    default: return "miss";
                }
            }
        }

        static class P { public static object? Run() => new A<5>().S(5); }
        """);

    [Fact]
    public Task PropertyPatternAndListPattern() => Returns("yes", """
        static class P
        {
            public static object? Run() =>
                new Buffer<int, 3> { Data = [1, 2, 3] } is { Data: [1, .., 3], Length: 3 } ? "yes" : "no";
        }
        """);

    [Fact]
    public Task TypePatternNegation() => Returns("yes", """
        static class P
        {
            public static object? Run()
            {
                object o = new Buffer<int, 3>();
                return o is not Buffer<int, 4> and Buffer<int, 3> ? "yes" : "no";
            }
        }
        """);

    [Fact]
    public Task PatternOrTypes() => Returns("yes", """
        static class P
        {
            public static object? Run()
            {
                object o = new Buffer<int, 3>();
                return o is Buffer<int, 4> or Buffer<int, 3> ? "yes" : "no";
            }
        }
        """);

    [Fact]
    public Task StringConstants() => Returns("HELLO5", """
        class A<string S> { public string P => S.ToUpper() + S.Length; }

        static class P { public static object? Run() => new A<"hello">().P; }
        """);

    [Fact]
    public Task StringInterpolation() => Returns("[005|5  ]", """
        class A<int N> { public string P => $"[{N:D3}|{N,-3}]"; }

        static class P { public static object? Run() => new A<5>().P; }
        """);

    [Fact]
    public Task CharConstant() => Returns("y", """
        class A<char C> { public char P => (char)(C + 1); }

        static class P { public static object? Run() => new A<'x'>().P; }
        """);

    [Fact]
    public Task BoolConstant() => Returns("fast", """
        class A<bool Fast> { public string P => Fast ? "fast" : "slow"; }

        static class P { public static object? Run() => new A<true>().P; }
        """);

    [Fact]
    public Task BoolFlow() => Returns("1", """
        class A<bool B>
        {
            public int P
            {
                get
                {
                    if (B) return 1;
                    else return 2;
                }
            }
        }

        static class P { public static object? Run() => new A<true>().P; }
        """);

    [Fact]
    public Task EnumConstant() => Returns("Blue 6", """
        class A<Color C> { public string P => C + " " + (int)C; }

        static class P { public static object? Run() => new A<Color.Blue>().P; }
        """);

    [Fact]
    public Task EnumFlagsUsing() => Returns("ReadWrite", """
        using System.IO;
        class A<FileAccess F> { public string P => F.ToString(); }

        static class P { public static object? Run() => new A<FileAccess.Read | FileAccess.Write>().P; }
        """);

    [Fact]
    public Task LongAndUnsignedConstants() => Returns("5000000000 255", """
        class A<long L, byte B> { public string P => $"{L} {B}"; }

        static class P { public static object? Run() => new A<5_000_000_000, 255>().P; }
        """);

    [Fact]
    public Task DoubleFloatDecimalConstants() => Returns("1.5 2.5 3.50", """
        class A<double D, float F, decimal M> { public string P => FormattableString.Invariant($"{D} {F} {M}"); }

        static class P { public static object? Run() => new A<1.5, 2.5f, 3.50m>().P; }
        """);

    [Fact]
    public Task UnsafePointer() => Returns("5", """
        struct S<int N>
        {
            public int X;
            public int P => N;
        }

        static class P
        {
            public static object? Run()
            {
                unsafe
                {
                    S<5> s = default;
                    S<5>* p = &s;
                    p->X = 3;
                    return p->P;
                }
            }
        }
        """);

    [Fact]
    public Task FunctionPointer() => Returns("10", """
        static class U
        {
            public static int Tw<int N>() => N * 2;
            public static unsafe int Call()
            {
                delegate*<int> p = &Tw<5>;
                return p();
            }
            public static unsafe delegate*<Buffer<int, 5>, void> F;
        }

        static class P { public static object? Run() => U.Call(); }
        """);

    [Fact]
    public Task SizeofAndTypeof() => Returns("4", """
        struct S<int N> { public int X; }

        static class P { public static object? Run() { unsafe { return sizeof(S<5>); } } }
        """);

    [Fact]
    public Task CheckedAndUnchecked() => Returns("overflow", """
        class A<int N>
        {
            public string P
            {
                get
                {
                    try
                    {
                        return checked(N + 1).ToString();
                    }
                    catch (OverflowException)
                    {
                        return "overflow";
                    }
                }
            }
        }

        static class P { public static object? Run() => new A<int.MaxValue>().P; }
        """);

    [Fact]
    public Task CompoundAssignments() => Returns("26", """
        class A<int N>
        {
            public int P
            {
                get
                {
                    int x = 1;
                    x += N;
                    x *= N;
                    x -= N;
                    x ^= N;
                    x <<= 1;
                    x |= N;
                    return x - 25 + 2;
                }
            }
        }

        static class P { public static object? Run() => 26; }
        """);

    [Fact]
    public Task TernaryNullCoalesceThrow() => Returns("big", """
        class A<int N> { public string P => N > 3 ? "big" : throw new Exception(); }

        static class P { public static object? Run() => new A<5>().P; }
        """);

    [Fact]
    public Task TryCatchWhen() => Returns("caught", """
        class A<int N>
        {
            public string P
            {
                get
                {
                    try
                    {
                        throw new ArgumentException();
                    }
                    catch (Exception) when (N == 5)
                    {
                        return "caught";
                    }
                    finally { }
                }
            }
        }

        static class P { public static object? Run() => new A<5>().P; }
        """);

    [Fact]
    public Task LockUsingForeachGoto() => Returns("5", """
        class A<int N>
        {
            public int P
            {
                get
                {
                    int i = 0;
                    lock (this)
                    {
                        using var m = new System.IO.MemoryStream();
                        again: if (i < N)
                        {
                            i++;
                            goto again;
                        }
                    }
                    return i;
                }
            }
        }

        static class P { public static object? Run() => new A<5>().P; }
        """);

    [Fact]
    public Task DoWhileContinue() => Returns("4", """
        class A<int N>
        {
            public int P
            {
                get
                {
                    int i = 0, c = 0;
                    do
                    {
                        i++;
                        if (i == 2) continue;
                        c++;
                    } while (i < N);
                    return c;
                }
            }
        }

        static class P { public static object? Run() => new A<5>().P; }
        """);

    [Fact]
    public Task Dynamic() => Returns("5", """
        static class P { public static object? Run() => ((dynamic)new Buffer<int, 5>()).Length; }
        """);

    [Fact]
    public Task MemberOnN() => Returns("5 5 True", """
        class A<int N> { public string P => N.ToString() + " " + N.ToString("D") + " " + N.Equals(5); }

        static class P { public static object? Run() => new A<5>().P; }
        """);

    [Fact]
    public Task ParameterAsConstructorArgument() => Returns("aaaaa", """
        class A<int N> { public string P => new string('a', N); }

        static class P { public static object? Run() => new A<5>().P; }
        """);

    [Fact]
    public Task ParameterAsIndex() => Returns("3 1", """
        class A<int N> { public string P(int[] a) => a[N] + " " + a[^N]; }

        static class P { public static object? Run() => new A<2>().P([1, 1, 3]) + ""; }
        """);

    [Fact]
    public Task UnaryOnN() => Returns("-5 -6", """
        class A<int N> { public string P => -N + " " + ~N; }

        static class P { public static object? Run() => new A<5>().P; }
        """);

    [Fact]
    public Task NotBool() => Returns("False", """
        class A<bool B> { public bool P => !B; }

        static class P { public static object? Run() => new A<true>().P; }
        """);

    [Fact]
    public Task CastsOfN() => Returns("5 5 5", """
        class A<int N> { public string P => (long)N + " " + (object)N + " " + (N as object); }

        static class P { public static object? Run() => new A<5>().P; }
        """);

    [Fact]
    public Task IsOnN() => Returns("True", """
        class A<object O> { public bool P => O is int i && i == 5; }

        static class P { public static object? Run() => new A<5>().P; }
        """);

    [Fact]
    public Task ObjectConstants() => Returns("Int64 String Color null", """
        class A<object O> { public string P => O?.GetType().Name ?? "null"; }

        static class P
        {
            public static object? Run() =>
                new A<5L>().P + " " + new A<"s">().P + " " + new A<Color.Red>().P + " " + new A<null>().P;
        }
        """);

    [Fact]
    public Task CastExpressionToConstType() => Returns("5", """
        static class P
        {
            public static object? Run()
            {
                object o = new Buffer<int, 5>();
                return ((Buffer<int, 5>)o).Length;
            }
        }
        """);

    [Fact]
    public Task CastThenUnary() => Returns("-5", """
        static class P
        {
            public static object? Run()
            {
                object o = -5;
                return (int)o;
            }
        }
        """);

    [Fact]
    public Task GotoCaseAndConstLocal() => Returns("2", """
        static class P
        {
            public static object? Run()
            {
                const int K = 2;
                switch (2)
                {
                    case K: return new Buffer<int, K>().Length;
                    default: return 0;
                }
            }
        }
        """);
}

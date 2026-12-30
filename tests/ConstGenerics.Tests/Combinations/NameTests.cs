using System.Threading.Tasks;
using Xunit;

namespace ConstGenerics.Tests.Combinations;

/// <summary>Which constant, type or parameter a name means, also when several have the same name.</summary>
public sealed class NameTests : CombinationTests
{
    [Fact]
    public Task NameofParameter() => Returns("N", """
        class A<int N> { public string P => nameof(N); }

        static class P { public static object? Run() => new A<5>().P; }
        """);

    [Fact]
    public Task GlobalNamespaceQualified() => Returns("5", """
        static class P { public static object? Run() => new global::Buffer<int, 5>().Length; }
        """);

    [Fact]
    public Task NamespaceQualified() => Returns("5", """
        namespace Q.R
        {
            public class S<int N>
            {
                public int P => N;
                public class In<int M> { public int P => N + M; }
            }
        }

        static class P { public static object? Run() => new Q.R.S<5>().P + new Q.R.S<1>.In<2>().P - 3; }
        """);

    [Fact]
    public Task ConstFromOtherTypeInNamespace() => Returns("9", """
        namespace Q.R { public static class K { public const int Nine = 9; } }

        static class P { public static object? Run() => new Buffer<int, Q.R.K.Nine>().Length; }
        """);

    [Fact]
    public Task ConstOfSameType() => Returns("9", """
        class A
        {
            public const int K = 9;
            public Buffer<int, K> B = new();
        }

        static class P { public static object? Run() => new A().B.Length; }
        """);

    [Fact]
    public Task ConstInBaseListFromSelf() => Returns("9", """
        class A : Buffer<int, A.K> { public const int K = 9; }

        static class P { public static object? Run() => new A().Length; }
        """);

    [Fact]
    public Task ConstOfConstType() => Returns("9", """
        class A<int N>
        {
            public const int K = 9;
            public Buffer<int, A<5>.K> B = new();
        }

        static class P { public static object? Run() => new A<1>().B.Length; }
        """);

    [Fact]
    public Task ConstAndTypeOfSameName() => Returns("type", """
        class K { }
        class A { const int K = 5; }

        static class P
        {
            public static object? Run() => typeof(List<K>).GetGenericArguments()[0].Name == "K" ? "type" : "const";
        }
        """);

    [Fact]
    public Task PropertyColorColor() => Returns("Green", """
        class A<Color C>
        {
            public Color Color => C;
            public string P => Color.ToString();
        }

        static class P { public static object? Run() => new A<Color.Green>().P; }
        """);

    [Fact]
    public Task ParameterNamedLikeTheType() => Returns("Green", """
        class A<Color Color> { public string P => Color.ToString(); }

        static class P { public static object? Run() => new A<Color.Green>().P; }
        """);

    [Fact]
    public Task ParameterHidesField() => Returns("5", """
        class B { public int N = 7; }
        class A<int N> : B { public int P => N; }

        static class P { public static object? Run() => new A<5>().P; }
        """);

    [Fact]
    public Task FieldHidesOuterParameter() => Returns("7", """
        class A<int N>
        {
            public class B
            {
                public int M = 7;
                public int P => M;
            }
        }

        static class P { public static object? Run() => new A<5>.B().P; }
        """);

    [Fact]
    public Task LocalHidesParameter() => Returns("3", """
        class A<int N>
        {
            public int M(int x) { return x; }
            public static int S()
            {
                int n = 3;
                return n;
            }
        }

        static class P { public static object? Run() => A<5>.S(); }
        """);

    [Fact]
    public Task UnicodeEscapesIdentifier() => Returns("5", """
        class A<int \u004E> { public int P => N; }

        static class P { public static object? Run() => new A<5>().P; }
        """);

    [Fact]
    public Task VerbatimIdentifier() => Returns("5", """
        class A<int @class> { public int P => @class; }

        static class P { public static object? Run() => new A<5>().P; }
        """);

    [Fact]
    public Task ParameterNamedLikeContextualKeyword() => Returns("5", """
        class A<int where, int select> { public int P => where + select; }

        static class P { public static object? Run() => new A<2, 3>().P; }
        """);

    [Fact]
    public Task ParameterNamedValueAndField() => Returns("5", """
        class A<int value> { public int P => value; }

        static class P { public static object? Run() => new A<5>().P; }
        """);

    [Fact]
    public Task ContextualTypeNamesAsIdentifiers() => Returns("5", """
        class A<int recorder, int async> { public int P => recorder; }

        static class P { public static object? Run() => new A<5, 6>().P; }
        """);

    [Fact]
    public Task ConstantDependsOnOwnType() => Returns("5", """
        class A<int N>
        {
            public const int K = 5;
            public static A<K>? Self;
            public int P => N;
        }

        static class P { public static object? Run() => new A<A<1>.K>().P; }
        """);

    [Fact]
    public Task ParameterAsTypeArgumentOfTypeParameter() => Returns("1", """
        class A<int N> { public int P => new List<N> { default }.Count; }

        static class P { public static object? Run() => new A<5>().P; }
        """);

    [Fact]
    public Task ParameterAsAType() => Returns("5", """
        class A<int N>
        {
            public int P
            {
                get
                {
                    N x = default;
                    return 5;
                }
            }
        }

        static class P { public static object? Run() => new A<5>().P; }
        """);

    [Fact]
    public Task LocalShadows() => Returns("3", """
        static class P
        {
            public static object? Run()
            {
                const int Max = 3;
                return new Buffer<int, Max>().Length;
            }
        }
        """);

    [Fact]
    public Task LocalConstString() => Returns("abc", """
        static class P
        {
            public static object? Run()
            {
                const string s = "ab";
                return new Container<string, s + "c">().Get();
            }
        }
        """);

    [Fact]
    public Task LocalConstFromOtherLocal() => Returns("6", """
        static class P
        {
            public static object? Run()
            {
                const int a = 3;
                const int b = a * 2;
                return new Buffer<int, b>().Length;
            }
        }
        """);

    [Fact]
    public Task ConstInLambda() => Returns("3", """
        static class P
        {
            public static object? Run()
            {
                Func<int> f = () =>
                {
                    const int a = 3;
                    return new Buffer<int, a>().Length;
                };
                return f();
            }
        }
        """);

    [Fact]
    public Task ConstInStaticLocalFunctionType() => Returns("3", """
        static class P
        {
            public static object? Run()
            {
                const int a = 3;
                static int F(Buffer<int, a> b) => b.Length;
                return F(new());
            }
        }
        """);

    [Fact]
    public Task ConstWithStaticUsing() => Returns("3.14", """
        using static System.Math;

        static class P
        {
            public static object? Run() =>
                new Container<double, PI>().Get().ToString("F2", CultureInfo.InvariantCulture);
        }
        """);

    [Fact]
    public Task ConstViaAlias() => Returns("64", """
        using L = global::Limits;

        static class P { public static object? Run() => new Buffer<int, L.Max>().Length; }
        """);

    [Fact]
    public Task ConstFromEnumStaticUsing() => Returns("Friday", """
        using static System.DayOfWeek;

        static class P { public static object? Run() => new Container<DayOfWeek, Friday>().Get(); }
        """);

    [Fact]
    public Task ConstTypeAliasParameter() => Returns("5", """
        using Num = System.Int32;
        class A<Num N> { public int P => N; }

        static class P { public static object? Run() => new A<5>().P; }
        """);

    [Fact]
    public Task ConstInherited() => Returns("9", """
        class B { protected const int K = 9; }
        class A : B { public Buffer<int, K> X = new(); }

        static class P { public static object? Run() => new A().X.Length; }
        """);

    [Fact]
    public Task ConstFromGenericOuter() => Returns("9", """
        class O<T>
        {
            public const int K = 9;
            public class I { public Buffer<T, K> X = new(); }
        }

        static class P { public static object? Run() => new O<int>.I().X.Length; }
        """);

    [Fact]
    public Task ConstFromInterface() => Returns("9", """
        interface IK { const int K = 9; }

        static class P { public static object? Run() => new Buffer<int, IK.K>().Length; }
        """);

    [Fact]
    public Task ConstantsWithEventTypes() => Returns("5", """
        class A
        {
            public event Action<Buffer<int, 5>>? E;
            public void F() => E?.Invoke(new());
        }

        static class P
        {
            public static object? Run()
            {
                int g = 0;
                var a = new A();
                a.E += b => g = b.Length;
                a.F();
                return g;
            }
        }
        """);

    [Fact]
    public Task NullableFlowOfString() => Returns("2", """
        class A<string S> { public int P => S.Length; }

        static class P { public static object? Run() => new A<"ab">().P; }
        """);

    [Fact]
    public Task ParametersNamedLikeTypes() => Returns("Green Blue", """
        class A<Color Color, Color B> { public string P => $"{Color} {B}"; }

        static class P { public static object? Run() => new A<Color.Green, Color.Blue>().P; }
        """);

    [Fact]
    public Task ParameterNamedLikeTypeInOuterType() => Returns("Green Blue", """
        class A<Color Color> { public class B<Color C> { public string P => $"{Color} {C}"; } }

        static class P { public static object? Run() => new A<Color.Green>.B<Color.Blue>().P; }
        """);

    [Fact]
    public Task MethodParameterNamedLikeType() => Returns("Green", """
        static class U { public static string M<Color Color>() => Color.ToString(); }

        static class P { public static object? Run() => U.M<Color.Green>(); }
        """);

    [Fact]
    public Task ConstantOfAGenericTypeWithName() => Returns("6", """
        static class C<T, int N> { public const int K = 5; }

        static class P { public static object? Run() => new Buffer<int, C<Buffer<int, Limits.Max>, 3>.K + 1>().Length; }
        """);

    [Fact]
    public Task ConstantOfGenericOfNamedConstant() => Returns("5", """
        static class C<int N> { public const int K = 5; }

        static class P { public static object? Run() => new Buffer<int, C<Limits.Max>.K>().Length; }
        """);

    [Fact]
    public Task GlobalQualifiedExpression() => Returns("65", """
        static class P { public static object? Run() => new Buffer<int, global::Limits.Max + 1>().Length; }
        """);
}

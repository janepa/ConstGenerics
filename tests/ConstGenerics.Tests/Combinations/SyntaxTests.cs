using System.Threading.Tasks;
using Xunit;

namespace ConstGenerics.Tests.Combinations;

/// <summary>Where a &lt; or &gt; could mean something else, and unusual ways to write the code.</summary>
public sealed class SyntaxTests : CombinationTests
{
    [Fact]
    public Task SpacesEverywhere() => Returns("5", """
        class A < T , int   N > { public int P => N; }

        static class P { public static object? Run() => new A < int , 5 > ( ) . P; }
        """);

    [Fact]
    public Task CommentsAndNewlines() => Returns("5", """
        class A</* t */T, /* n */ int /* x */ N /* y */> { public int P => N; }

        static class P { public static object? Run() => new A</* a */int, /* b */ 5 /* c */>().P; }
        """);

    [Fact]
    public Task CommentAroundExpression() => Returns("6", """
        static class P
        {
            public static object? Run() => new Buffer<int, /* a */ 5 /* b */ + /* c */ 1 /* d */>().Length;
        }
        """);

    [Fact]
    public Task NestedCloseShift() => Returns("5", """
        static class P
        {
            public static object? Run() =>
                new List<Buffer<int, 5>>().GetType().GetGenericArguments()[0] == typeof(Buffer<int, 5>) ? 5 : 0;
        }
        """);

    [Fact]
    public Task NestedCloseTripleShift() => Returns("0", """
        static class P { public static object? Run() => new List<List<Buffer<int, 5>>>().Count; }
        """);

    [Fact]
    public Task NestedCloseWithGe() => Returns("True", """
        static class P { public static object? Run() => new List<Buffer<int, 5>>().Count >= 0; }
        """);

    [Fact]
    public Task AttributeOnOwnLine() => Returns("5", """
        class A<
          T,
          [CLSCompliant(false)]
          int N
        >{ public int P => N; }

        static class P { public static object? Run() => new A<int, 5>().P; }
        """);

    [Fact]
    public Task DirectiveInDeclaration() => Returns("5", """
        class A<T,
        #if CONST_GENERICS
          int N
        #else
          N
        #endif
        >{ public int P => N; }

        static class P { public static object? Run() => new A<int, 5>().P; }
        """);

    [Fact]
    public Task ComparisonsWithComma() => Returns("TrueFalse", """
        static class U
        {
            public static string F(bool x, bool y) => $"{x}{y}";
            public static string M(int a, int b) => F(a < 4, b > (1));
        }

        static class P { public static object? Run() => U.M(3, 1); }
        """);

    [Fact]
    public Task ComparisonNoSpaceCommaNoParen() => Returns("TrueTrue", """
        static class U
        {
            public static string F(bool x, bool y) => $"{x}{y}";
            public static string M(int a, int b) => F(a<4, b>1);
        }

        static class P { public static object? Run() => U.M(3, 2); }
        """);

    [Fact]
    public Task ComparisonForLoopNoSpaces() => Returns("10", """
        static class P
        {
            public static object? Run()
            {
                int s=0;
                for(int i=0;i<10;i++)s++;
                return s;
            }
        }
        """);

    [Fact]
    public Task ComparisonChainNoSpaces() => Returns("1", """
        static class P
        {
            public static object? Run()
            {
                int i=3,j=5;
                return i<4&&j>(3)?1:0;
            }
        }
        """);

    [Fact]
    public Task ComparisonChainNoSpacesWithName() => Returns("1", """
        static class P
        {
            public static object? Run()
            {
                int i=3,j=5,n=4;
                return i<n&&j>(3)?1:0;
            }
        }
        """);

    [Fact]
    public Task ComparisonOrNoSpaces() => Returns("1", """
        static class P
        {
            public static object? Run()
            {
                int i=3,j=5,n=4;
                return i<n||j>(3)?1:0;
            }
        }
        """);

    [Fact]
    public Task ComparisonMinusNoSpaces() => Returns("1", """
        static class P
        {
            public static object? Run()
            {
                int i=2,j=5,n=4;
                return i<n-1&&j>(3)?1:0;
            }
        }
        """);

    [Fact]
    public Task ComparisonTernaryNoSpaces() => Returns("1", """
        static class P
        {
            public static object? Run()
            {
                int i=2,j=5,n=4;
                return i<n?1:j>(3)?2:3;
            }
        }
        """);

    [Fact]
    public Task ShiftNoSpaces() => Returns("40", """
        static class P
        {
            public static object? Run()
            {
                int i=5;
                return i<<3;
            }
        }
        """);

    [Fact]
    public Task ComparisonWithCastNoSpaces() => Returns("True", """
        static class P
        {
            public static object? Run()
            {
                int i=5;
                return i<(byte)9;
            }
        }
        """);

    [Fact]
    public Task ComparisonInInterpolation() => Returns("yes", """
        static class P
        {
            public static object? Run()
            {
                int i=5;
                return $"{(i<9?"yes":"no")}";
            }
        }
        """);

    [Fact]
    public Task ComparisonNegativeNoSpaces() => Returns("False", """
        static class P
        {
            public static object? Run()
            {
                int i=5;
                return i<-1;
            }
        }
        """);

    [Fact]
    public Task ComparisonInIndex() => Returns("1", """
        static class P
        {
            public static object? Run()
            {
                int i=5;
                int[] a = [0, 1];
                return a[i<9?1:0];
            }
        }
        """);

    [Fact]
    public Task ComparisonWithStringCall() => Returns("True", """
        static class P
        {
            public static object? Run()
            {
                int i=5;
                return i<"abcdefg".Length;
            }
        }
        """);

    [Fact]
    public Task ComparisonLambdaNoSpaces() => Returns("2", """
        static class P { public static object? Run() => new[]{1,2,3}.Count(x=>x<3); }
        """);

    [Fact]
    public Task ComparisonIsPattern() => Returns("True", """
        static class P
        {
            public static object? Run()
            {
                int i=5;
                return i is <9 and >(1);
            }
        }
        """);

    [Fact]
    public Task GenericMethodAsArgumentListFirst() => Returns("10", """
        static class U
        {
            public static int Tw<int N>() => N*2;
            public static int F(int a, int b) => a;
        }

        static class P { public static object? Run() => U.F(U.Tw<5>(), 3); }
        """);

    [Fact]
    public Task GenericMethodNoParensThenDot() => Returns("10", """
        static class U<int N> { public static int V => N*2; }

        static class P { public static object? Run() => U<5>.V; }
        """);

    [Fact]
    public Task GenericTypeInArrayInitAndConditional() => Returns("5", """
        static class P
        {
            public static object? Run() => true ? new Buffer<int,5>().Length : new Buffer<int,6>().Length;
        }
        """);

    [Fact]
    public Task DeclarationStatement() => Returns("5", """
        static class P
        {
            public static object? Run()
            {
                Buffer<int, 5> b = new();
                return b.Length;
            }
        }
        """);

    [Fact]
    public Task DeclarationStatementExpressionArg() => Returns("6", """
        static class P
        {
            public static object? Run()
            {
                Buffer<int, 5 + 1> b = new();
                return b.Length;
            }
        }
        """);

    [Fact]
    public Task DeclarationStatementParenArg() => Returns("6", """
        static class P
        {
            public static object? Run()
            {
                Buffer<int, (5 + 1)> b = new();
                return b.Length;
            }
        }
        """);

    [Fact]
    public Task DeclarationStatementMinus() => Returns("-6", """
        static class P
        {
            public static object? Run()
            {
                Container<int, -6> b = new();
                return b.Get();
            }
        }
        """);

    [Fact]
    public Task DeclarationStatementString() => Returns("a", """
        static class P
        {
            public static object? Run()
            {
                Container<string, "a"> b = new();
                return b.Get();
            }
        }
        """);

    [Fact]
    public Task DeclarationStatementRawString() => Returns("a", """"
        static class P
        {
            public static object? Run()
            {
                Container<string, """a"""> b = new();
                return b.Get();
            }
        }
        """");

    [Fact]
    public Task DeclarationNullableAndArray() => Returns("5", """
        static class P
        {
            public static object? Run()
            {
                Buffer<int, 5>? b = null;
                Buffer<int, 5>?[] c = [new()];
                return (b ?? c[0])!.Length;
            }
        }
        """);

    [Fact]
    public Task DeclarationRefAndScoped() => Returns("5", """
        static class P
        {
            public static object? Run()
            {
                var v = new Vec<int, 5>();
                ref Vec<int, 5> r = ref v;
                scoped ref readonly Vec<int, 5> q = ref r;
                return q.Length;
            }
        }
        """);

    [Fact]
    public Task DeclarationConstLiteralFirst() => Returns("5", """
        class F<int N> { public int P => N; }

        static class P
        {
            public static object? Run()
            {
                F<5> f = new F<5>();
                return f.P;
            }
        }
        """);

    [Fact]
    public Task DeclarationLiteralFirstMultiple() => Returns("11", """
        class F<int N> { public int P => N; }

        static class P
        {
            public static object? Run()
            {
                F<5> f = new(), g = new();
                F<6> h = new();
                return f.P + h.P;
            }
        }
        """);

    [Fact]
    public Task OutVarType() => Returns("5", """
        static class U { public static void O(out Buffer<int, 5> b) => b = new(); }

        static class P
        {
            public static object? Run()
            {
                U.O(out Buffer<int, 5> b);
                return b.Length;
            }
        }
        """);

    [Fact]
    public Task IsWithDeclarationThenAnd() => Returns("True", """
        static class P
        {
            public static object? Run()
            {
                object o = new Buffer<int, 5>();
                return o is Buffer<int, 5> b && b.Length == 5;
            }
        }
        """);

    [Fact]
    public Task IsThenComparison() => Returns("True", """
        static class P
        {
            public static object? Run()
            {
                object o = new Buffer<int, 5>();
                return o is Buffer<int, 5> == true;
            }
        }
        """);

    [Fact]
    public Task AsThenCoalesce() => Returns("5", """
        static class P
        {
            public static object? Run()
            {
                object o = new Buffer<int, 5>();
                return (o as Buffer<int, 5> ?? new()).Length;
            }
        }
        """);

    [Fact]
    public Task TypeofWithLiterals() => Returns("Buffer`2", """
        static class P { public static object? Run() => typeof(Buffer<int, 5>).Name; }
        """);

    [Fact]
    public Task CastWithParenExpression() => Returns("5", """
        static class P
        {
            public static object? Run()
            {
                object o = new Buffer<int, 5>();
                var b = (Buffer<int, 5>)(o);
                return b.Length;
            }
        }
        """);

    [Fact]
    public Task LambdaParameterTypes() => Returns("5", """
        static class P
        {
            public static object? Run()
            {
                var f = (Buffer<int, 5> b) => b.Length;
                return f(new());
            }
        }
        """);

    [Fact]
    public Task LambdaReturnType() => Returns("5", """
        static class P
        {
            public static object? Run()
            {
                var f = Buffer<int, 5> () => new();
                return f().Length;
            }
        }
        """);

    [Fact]
    public Task LambdaParenthesizedLiteralGenericFirst() => Returns("5", """
        class F<int N> { public int P => N; }

        static class P
        {
            public static object? Run()
            {
                var f = (F<5> b) => b.P;
                return f(new());
            }
        }
        """);

    [Fact]
    public Task TupleTypeWithConstTypes() => Returns("5", """
        static class P
        {
            public static object? Run()
            {
                (Buffer<int, 5> A, int B) t = (new(), 1);
                return t.A.Length;
            }
        }
        """);

    [Fact]
    public Task TupleArrayWithConstTypes() => Returns("1", """
        class F<int N>;

        static class P
        {
            public static object? Run()
            {
                (Buffer<int, 5>, F<3>)[] t = [(new(), new())];
                return t.Length;
            }
        }
        """);

    [Fact]
    public Task ForeachTyped() => Returns("5", """
        static class P
        {
            public static object? Run()
            {
                int s = 0;
                foreach (Buffer<int, 5> b in new Buffer<int, 5>[] { new() }) s = b.Length;
                return s;
            }
        }
        """);

    [Fact]
    public Task ThrowAndCatchConstType() => Returns("5", """
        class E<int N> : Exception { public int P => N; }

        static class P
        {
            public static object? Run()
            {
                try
                {
                    throw new E<5>();
                }
                catch (E<4>)
                {
                    return 4;
                }
                catch (E<5> e)
                {
                    return e.P;
                }
            }
        }
        """);

    [Fact]
    public Task LocalFunctionWithConstReturn() => Returns("5", """
        static class P
        {
            public static object? Run()
            {
                Buffer<int, 5> F() => new();
                return F().Length;
            }
        }
        """);

    [Fact]
    public Task LocalFunctionGenericConstFirst() => Returns("6", """
        static class P
        {
            public static object? Run()
            {
                int F<int N>(int x) { return N + x; }
                return F<5>(1);
            }
        }
        """);

    [Fact]
    public Task LocalFunctionMixed() => Returns("6String", """
        static class P
        {
            public static object? Run()
            {
                string F<T, int N>(int x) where T : class { return N + x + typeof(T).Name; }
                return F<string, 5>(1);
            }
        }
        """);

    [Fact]
    public Task SwitchExpressionTypes() => Returns("b", """
        static class P
        {
            public static object? Run()
            {
                object o = new Buffer<int, 5>();
                return o switch { Buffer<int, 4> => "a", Buffer<int, 5> => "b", _ => "c" };
            }
        }
        """);

    [Fact]
    public Task SwitchStatementTypes() => Returns("b", """
        static class P
        {
            public static object? Run()
            {
                object o = new Buffer<int, 5>();
                switch (o)
                {
                    case Buffer<int, 4>: return "a";
                    case Buffer<int, 5> x when x.Length == 5: return "b";
                    default: return "c";
                }
            }
        }
        """);

    [Fact]
    public Task GenericTypeDotGenericMethod() => Returns("7", """
        class A<int N> { public static int S<int M>() => N + M; }

        static class P { public static object? Run() => A<3>.S<4>(); }
        """);

    [Fact]
    public Task GenericInArgumentsWithAmbiguity() => Returns("7,8", """
        static class U
        {
            public static string F(object a, object b) => a + "," + b;
            public static int G<int A, int B>(int x) => A + B + x;
        }

        static class P { public static object? Run() => U.F(U.G<1, 2>(4), 8); }
        """);

    [Fact]
    public Task CallThatCouldBeComparisons() => Returns("7", """
        static class U
        {
            public static object F(params object[] a) => a[0];
            public static int G<int A, int B>(int x) => A + B + x;
        }

        static class P { public static object? Run() => U.F(U.G<1,2>(4)); }
        """);

    [Fact]
    public Task StringContainingGt() => Returns("a>b", """
        static class P { public static object? Run() => new Container<string,"a>b">().Get(); }
        """);

    [Fact]
    public Task InOutParamsStillVariant() => Returns("1", """
        interface I<in T, out U> { }

        static class P { public static object? Run() => 1; }
        """);

    [Fact]
    public Task ReferenceTypeWithoutConstants() => Compiles("""
        class A<Exception N> { public object? P => N; }
        """);

    [Fact]
    public Task LongString() => Returns("3000", """
        static class P { public static object? Run() => new Container<string, "abcd">().Get().Length * 750; }
        """);

    [Fact]
    public Task OverloadsWithDifferentConstTypes() => Returns("int str", """
        static class U
        {
            public static string M<int N>() => "int";
            public static string M<string S>(int x = 0) => "str";
        }

        static class P { public static object? Run() => U.M<5>() + " " + U.M<"s">(); }
        """);

    [Fact]
    public Task ImplicitUsingsOfConstInWhereClause() => Returns("5", """
        class A<T, int N> where T : IComparable<Buffer<int, 5>> { public int P => N; }

        static class P { public static object? Run() => new Buffer<int, 5>().Length; }
        """);

    [Fact]
    public Task CrefInDoc() => Returns("5", """
        /// <summary><see cref="Buffer{T, Size}"/> <see cref="A{N}.P"/> <typeparam name="N">n</typeparam></summary>
        class A<int N> { public int P => N; }

        static class P { public static object? Run() => new A<5>().P; }
        """);

    [Fact]
    public Task TypeofParameter() => Returns("Int`1", """
        class A<int N> { public string P => typeof(N).Name; }

        static class P { public static object? Run() => new A<5>().P; }
        """);

    [Fact]
    public Task GlobalStatementStyleNestedClassGenericCtor() => Returns("5", """
        class A<int N>() { public int P => N; }
        class B() : A<5>();

        static class P { public static object? Run() => new B().P; }
        """);

    [Fact]
    public Task UnaryMinusName() => Returns("-64", """
        static class P { public static object? Run() => new Container<int, -Limits.Max>().Get(); }
        """);

    [Fact]
    public Task NameTimesParen() => Returns("128", """
        static class P { public static object? Run() => new Container<int, Limits.Max * (1 + 1)>().Get(); }
        """);

    [Fact]
    public Task NameStarName() => Returns("4096", """
        static class P { public static object? Run() => new Container<int, Limits.Max * Limits.Max>().Get(); }
        """);

    [Fact]
    public Task NameStarUnary() => Returns("-64", """
        static class P { public static object? Run() => new Container<int, Limits.Max * -1>().Get(); }
        """);

    [Fact]
    public Task NameStarSizeof() => Returns("256", """
        static class P { public static object? Run() => new Container<int, Limits.Max * sizeof(int)>().Get(); }
        """);

    [Fact]
    public Task NameStarChar() => Returns("6208", """
        static class P { public static object? Run() => new Container<int, Limits.Max * 'a'>().Get(); }
        """);

    [Fact]
    public Task Union() => Returns("5", """
        union Pet<int N>(int, string) { public int P => N; }

        static class P { public static object? Run() => new Pet<5>(3).P; }
        """);

    [Fact]
    public Task DynamicConstant() => Returns("5", """
        static class P { public static object? Run() => new Container<dynamic, 5>().Get(); }
        """);

    [Fact]
    public Task ArrayOfPointersAsArgument() => Returns("Int32*[]", """
        static class P
        {
            public static object? Run() { unsafe { return typeof(List<int*[]>).GetGenericArguments()[0].Name; } }
        }
        """);

    [Fact]
    public Task ArrayOfNamedPointersAsArgument() => Returns("DateTime**[]", """
        static class P
        {
            public static object? Run() { unsafe { return typeof(List<DateTime**[]>).GetGenericArguments()[0].Name; } }
        }
        """);

    [Fact]
    public Task TuplesAsArguments() => Returns("2", """
        static class P
        {
            public static object? Run() =>
                new List<(int, string)> { (1, "a"), (2, "b") }.Count + new List<(int? a, (string? b, int[] c) d)>().Count + new Dictionary<(Color, Color? x), (DateTime?, int)>().Count;
        }
        """);

    [Fact]
    public Task TupleWithNames() => Returns("1", """
        static class P { public static object? Run() => new List<(Color? Tint, List<int> L)> { (null, []) }.Count; }
        """);

    [Fact]
    public Task InterpolatedVerbatimAndRawStrings() => Returns("C:\\ks", """
        static class K { public const string S = "ks"; }

        static class P { public static object? Run() => new Container<string, @$"C:\{K.S}">().Get(); }
        """);

    [Fact]
    public Task InterpolatedStringWithGreaterThan() => Returns("a>b,ks", """
        static class K { public const string S = "ks"; }

        static class P { public static object? Run() => new Container<string, $"a>b,{K.S}">().Get(); }
        """);

    [Fact]
    public Task CastArrayNull() => Returns("True", """
        static class P { public static object? Run() => new Container<int[], (int[]?)null>().Get() is null; }
        """);

    [Fact]
    public Task ExplicitConstantOfAnotherTypeWithParameterType() => Returns("5 5 5", """
        static class U
        {
            public static int M<int N>(Buffer<int, N> b) => N;
            public static T Q<T, T V>(Container<T, V> c, T x) => V;
            public static int E<int N>(this Buffer<int, N> b, int x) => N;
        }

        static class P
        {
            public static object? Run()
            {
                var b = new Buffer<int, 5>();
                return U.M<'\u0005'>(b) + " " + U.Q<long, 5>(new Container<long, 5>(), 1) + " " + b.E<(byte)5>(1);
            }
        }
        """);

    [Fact]
    public Task ExplicitConstantConvertedInAReturnTypeAndLambda() => Returns("5", """
        static class U { public static Buffer<T, N> M<T, long N0, int N>(Func<Buffer<T, N>, T> f) => new(); }

        static class P { public static object? Run() => U.M<int, 5, (byte)5>(b => b.Data[0]).Length; }
        """);

    [Fact]
    public Task ExplicitConstantInMethodGroupAndInterfaceCall() => Returns("5", """
        interface I { int M<int N>(Buffer<int, N> b); }
        class A : I { public int M<int N>(Buffer<int, N> b) => N; }

        static class P
        {
            public static object? Run()
            {
                I i = new A();
                Func<Buffer<int, 5>, int> f = i.M<'\u0005'>;
                return f(new());
            }
        }
        """);
}

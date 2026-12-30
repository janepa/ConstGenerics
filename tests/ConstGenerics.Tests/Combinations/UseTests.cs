using System.Threading.Tasks;
using Xunit;

namespace ConstGenerics.Tests.Combinations;

/// <summary>Code that uses types with constants: inference, conversions, reflection, initializers and arguments.</summary>
public sealed class UseTests : CombinationTests
{
    [Fact]
    public Task UsingAlias() => Returns("256", """
        using Bytes = Buffer<byte, 256>;

        static class P { public static object? Run() => new Bytes().Length; }
        """);

    [Fact]
    public Task UsingAliasTuple() => Returns("5", """
        using Pair = (Buffer<byte, 5> A, int B);

        static class P
        {
            public static object? Run()
            {
                Pair p = (new(), 1);
                return p.A.Length;
            }
        }
        """);

    [Fact]
    public Task UsingStatic() => Returns("10", """
        using static St<5>;
        static class St<int N> { public static int Twice() => N * 2; }

        static class P { public static object? Run() => Twice(); }
        """);

    [Fact]
    public Task NameofConstType() => Returns("Buffer", """
        static class P { public static object? Run() => nameof(Buffer<int, 5>); }
        """);

    [Fact]
    public Task OptionalArgumentWithConstType() => Returns("True", """
        static class U { public static bool M(Buffer<int, 5>? b = null) => b is null; }

        static class P { public static object? Run() => U.M(); }
        """);

    [Fact]
    public Task ParamsWithConstType() => Returns("2", """
        static class U
        {
            public static int M(params Buffer<int, 5>[] b) => b.Length;
            public static int S(params ReadOnlySpan<Vec<int, 5>> b) => b.Length;
        }

        static class P { public static object? Run() => U.M(new(), new()); }
        """);

    [Fact]
    public Task NamedArguments() => Returns("3", """
        static class U { public static int M<int N>(int a, int b) => a - b + N; }

        static class P { public static object? Run() => U.M<5>(b: 3, a: 1); }
        """);

    [Fact]
    public Task RefOutIn() => Returns("5 6", """
        static class U
        {
            public static void M<int N>(ref int a, out int b, in int c)
            {
                a = N;
                b = N + c;
            }
        }

        static class P
        {
            public static object? Run()
            {
                int a = 0;
                U.M<5>(ref a, out int b, 1);
                return a + " " + b;
            }
        }
        """);

    [Fact]
    public Task PassNByIn() => Returns("5", """
        static class U
        {
            static int F(in int x) => x;
            public static int M<int N>() => F(N);
        }

        static class P { public static object? Run() => U.M<5>(); }
        """);

    [Fact]
    public Task TypeInferenceFromArgument() => Returns("5 7", """
        static class U { public static string M<T, int N, int M>(Buffer<T, N> a, Buffer<T, M> b) => $"{N} {M}"; }

        static class P { public static object? Run() => U.M(new Buffer<int, 5>(), new Buffer<int, 7>()); }
        """);

    [Fact]
    public Task TypeInferenceFromReturnOfLambda() => Returns("5", """
        static class U { public static int M<T, int N>(Func<Buffer<T, N>> f) => N; }

        static class P { public static object? Run() => U.M(() => new Buffer<int, 5>()); }
        """);

    [Fact]
    public Task TypeInferenceThroughBase() => Returns("5", """
        class D : Buffer<int, 5>;
        static class U { public static int M<T, int N>(Buffer<T, N> a) => N; }

        static class P { public static object? Run() => U.M(new D()); }
        """);

    [Fact]
    public Task TypeInferenceThroughInterface() => Returns("5", """
        interface I<int N>;
        class D : I<5>;
        static class U { public static int M<int N>(I<N> a) => N; }

        static class P { public static object? Run() => U.M(new D()); }
        """);

    [Fact]
    public Task TypeInferenceInTupleAndArray() => Returns("11", """
        static class U { public static int M<int A, int B>((Buffer<int, A>, Buffer<int, B>[]) t) => A + B; }

        static class P { public static object? Run() => U.M((new Buffer<int, 5>(), new Buffer<int, 6>[0])); }
        """);

    [Fact]
    public Task TargetTypedNew() => Returns("5", """
        class H { public Buffer<int, 5> B = new() { Data = [1] }; }

        static class P { public static object? Run() => new H().B.Length; }
        """);

    [Fact]
    public Task ObjectAndCollectionInitializer() => Returns("2", """
        class H { public Dictionary<string, Buffer<int, 5>> D = new() { ["a"] = new(), ["b"] = new() { Data = [] } }; }

        static class P { public static object? Run() => new H().D.Count; }
        """);

    [Fact]
    public Task AnonymousType() => Returns("5", """
        class A<int N> { public object O => new { N, Twice = N * 2 }; }

        static class P
        {
            public static object? Run() => new A<5>().O.GetType().GetProperty("N")!.GetValue(new A<5>().O)!;
        }
        """);

    [Fact]
    public Task AnonymousTypeOfConstTypes() => Returns("5", """
        static class P { public static object? Run() => new { B = new Buffer<int, 5>() }.B.Length; }
        """);

    [Fact]
    public Task TupleNamesFromParameter() => Returns("5", """
        class A<int N>
        {
            public int P
            {
                get
                {
                    var t = (N, 3);
                    return t.N;
                }
            }
        }

        static class P { public static object? Run() => new A<5>().P; }
        """);

    [Fact]
    public Task ConditionalAccessChain() => Returns("5", """
        class H
        {
            public Buffer<int, 5>? B = new();
            public H Get<int N>() => this;
        }

        static class P { public static object? Run() => new H()?.Get<5>()?.Get<6>().B?.Length; }
        """);

    [Fact]
    public Task DynamicGenericMethod() => Returns("10", """
        class H { public int M<int N>(int x) => N * x; }

        static class P
        {
            public static object? Run()
            {
                dynamic d = new H();
                return d.M<5>(2);
            }
        }
        """);

    [Fact]
    public Task Reflection() => Returns("5", """
        static class P
        {
            public static object? Run() =>
                Activator.CreateInstance(typeof(Buffer<int, 5>)) is Buffer<int, 5> b ? b.Length : 0;
        }
        """);

    [Fact]
    public Task MakeGenericType() => Returns("5", """
        static class P
        {
            public static object? Run() =>
                typeof(Buffer<int, 5>).GetGenericTypeDefinition() == typeof(Buffer<,>) ? 5 : 0;
        }
        """);

    [Fact]
    public Task WithExpressionOnNStruct() => Returns("5", """
        struct V<int N>
        {
            public int X { get; set; }
            public int P => N;
        }

        static class P { public static object? Run() => (new V<5>() with { X = 3 }).P; }
        """);

    [Fact]
    public Task UsingDeclarationConstType() => Returns("5", """
        class D<int N> : IDisposable
        {
            public int P => N;
            public void Dispose() { }
        }

        static class P
        {
            public static object? Run()
            {
                using var d = new D<5>();
                using (var e = new D<6>()) { }
                return d.P;
            }
        }
        """);

    [Fact]
    public Task AwaitUsing() => Returns("5", """
        class D<int N> : IAsyncDisposable
        {
            public int P => N;
            public async ValueTask DisposeAsync() { await Task.Yield(); }
        }

        static class P
        {
            public static async Task<object?> Run()
            {
                await using var d = new D<5>();
                await Task.Yield();
                return d.P;
            }
        }
        """);
}

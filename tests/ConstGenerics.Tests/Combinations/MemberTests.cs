using System.Threading.Tasks;
using Xunit;

namespace ConstGenerics.Tests.Combinations;

/// <summary>Members with constants: methods, overrides, interfaces, extensions, operators, events and delegates.</summary>
public sealed class MemberTests : CombinationTests
{
    [Fact]
    public Task StaticAbstract() => Returns("12", """
        interface IShape<int N>
        {
            static abstract int Area();
            static virtual int Twice() => N * 2;
        }
        struct Sq<int N> : IShape<N> { public static int Area() => N * N; }
        static class U { public static int Sum<T, int N>() where T : IShape<N> => T.Area() + T.Twice() - N; }

        static class P { public static object? Run() => U.Sum<Sq<3>, 3>(); }
        """);

    [Fact]
    public Task GenericMathConstraint() => Returns("6", """
        static class U { public static T Scale<T, int N>(T x) where T : INumber<T> => x * T.CreateChecked(N); }

        static class P { public static object? Run() => U.Scale<double, 3>(2.0); }
        """);

    [Fact]
    public Task GenericValueOfTypeParameter() => Returns("2.5", """
        static class U { public static T Get<T, T V>() where T : struct, INumber<T> => V + T.One; }

        static class P { public static object? Run() => U.Get<double, 1.5>(); }
        """);

    [Fact]
    public Task Async() => Returns("15", """
        class A<int N>
        {
            public async Task<int> M()
            {
                await Task.Yield();
                return N * 3;
            }
        }

        static class P { public static async Task<object?> Run() => await new A<5>().M(); }
        """);

    [Fact]
    public Task AsyncStream() => Returns("10", """
        static class U
        {
            public static async IAsyncEnumerable<int> Count<int N>()
            {
                for (int i = 0; i < N; i++)
                {
                    await Task.Yield();
                    yield return i;
                }
            }
        }

        static class P
        {
            public static async Task<object?> Run()
            {
                int s = 0;
                await foreach (int i in U.Count<5>()) s += i;
                return s;
            }
        }
        """);

    [Fact]
    public Task Iterator() => Returns("0,1,2,3", """
        static class U { public static IEnumerable<int> Count<int N>() { for (int i = 0; i < N; i++) yield return i; } }

        static class P { public static object? Run() => string.Join(",", U.Count<4>()); }
        """);

    [Fact]
    public Task ExplicitInterfaceImplementation() => Returns("12", """
        interface I<int V>
        {
            int Get();
            int P { get; }
        }
        class A : I<5>, I<7>
        {
            int I<5>.Get() => 5;
            int I<7>.Get() => 7;
            int I<5>.P => 0;
            int I<7>.P => 0;
        }

        static class P
        {
            public static object? Run()
            {
                var a = new A();
                return ((I<5>)a).Get() + ((I<7>)a).Get();
            }
        }
        """);

    [Fact]
    public Task ExplicitInterfaceOfAParameter() => Returns("5", """
        interface I<int V> { int P { get; } }
        class A<int N> : I<N> { int I<N>.P => N; }

        static class P { public static object? Run() => ((I<5>)new A<5>()).P; }
        """);

    [Fact]
    public Task InterfaceGenericMethod() => Returns("10", """
        interface I { int M<int N>(); }
        class A : I { public int M<int N>() => N * 2; }

        static class P { public static object? Run() => ((I)new A()).M<5>(); }
        """);

    [Fact]
    public Task InterfaceGenericMethodExplicit() => Returns("10", """
        interface I { int M<int N>(int x); }
        class A : I { int I.M<N>(int x) => x * 2; }

        static class P { public static object? Run() => ((I)new A()).M<5>(5); }
        """);

    [Fact]
    public Task InterfaceGenericMethodExplicitWithType() => Returns("10", """
        interface I { int M<int N>(int x); }
        class A : I { int I.M<int N>(int x) => N * 2; }

        static class P { public static object? Run() => ((I)new A()).M<5>(5); }
        """);

    [Fact]
    public Task OverrideGenericMethod() => Returns("10 15", """
        abstract class B
        {
            public abstract int M<int N>();
            public virtual int V<int N>(int x) => x;
        }
        class A : B
        {
            public override int M<int N>() => N * 2;
            public override int V<int N>(int x) => N * 3;
        }

        static class P { public static object? Run() => $"{((B)new A()).M<5>()} {((B)new A()).V<5>(1)}"; }
        """);

    [Fact]
    public Task OverrideGenericMethodBaseCall() => Returns("11", """
        class B { public virtual int V<int N>() => N * 2; }
        class A : B { public override int V<int N>() => base.V<N>() + 1; }

        static class P { public static object? Run() => ((B)new A()).V<5>(); }
        """);

    [Fact]
    public Task PartialMethod() => Returns("10", """
        partial class A<int N> { public partial int M<int K>(); }
        partial class A<int N> { public partial int M<int K>() => N * K; }

        static class P { public static object? Run() => new A<5>().M<2>(); }
        """);

    [Fact]
    public Task PartialProperty() => Returns("5", """
        partial class A<int N> { public partial int P { get; } }
        partial class A<int N> { public partial int P => N; }

        static class P { public static object? Run() => new A<5>().P; }
        """);

    [Fact]
    public Task Indexer() => Returns("9", """
        class A<int N>
        {
            int[] d = new int[N];
            public int this[int i] { get => d[i % N]; set => d[i % N] = value; }
        }

        static class P
        {
            public static object? Run()
            {
                var a = new A<4>();
                a[6] = 9;
                return a[2];
            }
        }
        """);

    [Fact]
    public Task RefReturn() => Returns("3", """
        class A<int N>
        {
            int[] d = new int[N];
            public ref int At(Index i) => ref d[i];
        }

        static class P
        {
            public static object? Run()
            {
                var a = new A<4>();
                a.At(^1) = 3;
                return a.At(3);
            }
        }
        """);

    [Fact]
    public Task Events() => Returns("5", """
        class A<int N>
        {
            public event Action<int>? E;
            public void Fire() => E?.Invoke(N);
            public event Action F { add { value(); } remove { } }
        }

        static class P
        {
            public static object? Run()
            {
                int g = 0;
                var a = new A<5>();
                a.E += x => g += x;
                a.Fire();
                return g;
            }
        }
        """);

    [Fact]
    public Task DelegateGeneric() => Returns("15", """
        delegate T Op<T, int N>(T x);

        static class P
        {
            public static object? Run()
            {
                Op<int, 5> op = x => x * 3;
                return op(5);
            }
        }
        """);

    [Fact]
    public Task DelegateVarianceWithConstants() => Returns("s", """
        delegate T Op<out T, int N>();

        static class P
        {
            public static object? Run()
            {
                Op<string, 5> a = () => "s";
                Op<object, 5> b = a;
                return b();
            }
        }
        """);

    [Fact]
    public Task InterfaceVarianceWithConstants() => Returns("s", """
        interface I<out T, int N> { T Get(); }
        class A : I<string, 5> { public string Get() => "s"; }

        static class P { public static object? Run() => ((I<object, 5>)new A()).Get(); }
        """);

    [Fact]
    public Task InterfaceContravarianceWithConstants() => Returns("3", """
        interface I<in T, int N> { int Get(T x); }
        class A<int N> : I<object, N> { public int Get(object x) => N; }

        static class P { public static object? Run() => ((I<string, 3>)new A<3>()).Get(""); }
        """);

    [Fact]
    public Task ExtensionMethodOnConstType() => Returns("6", """
        static class U { public static int L<T, int N>(this Buffer<T, N> b) => N + 1; }

        static class P { public static object? Run() => new Buffer<int, 5>().L(); }
        """);

    [Fact]
    public Task ExtensionBlock() => Returns("11", """
        static class U
        {
            extension<T, int N>(Buffer<T, N> b)
            {
                public int L2 => N + b.Length;
                public int M(int x) => x * N;
                public static int S => N;
            }
        }

        static class P { public static object? Run() => new Buffer<int, 5>().L2 + 1; }
        """);

    [Fact]
    public Task ExtensionBlockStatic() => Returns("5", """
        static class U { extension<T, int N>(Buffer<T, N>) { public static int S => N; } }

        static class P { public static object? Run() => Buffer<int, 5>.S; }
        """);

    [Fact]
    public Task ExtensionBlockMethodWithOwnConstant() => Returns("35", """
        static class U { extension(int x) { public int Mul<int N>() => x * N; } }

        static class P { public static object? Run() => 5.Mul<7>(); }
        """);

    [Fact]
    public Task ExtensionOperator() => Returns("7", """
        static class U
        {
            extension<int N>(Buffer<int, N>) { public static int operator +(Buffer<int, N> a, Buffer<int, N> b) => N; }
        }

        static class P { public static object? Run() => new Buffer<int, 7>() + new Buffer<int, 7>(); }
        """);

    [Fact]
    public Task NameofMethod() => Returns("Tw", """
        static class U { public static int Tw<int N>() => N * 2; }

        static class P { public static object? Run() => nameof(U.Tw); }
        """);

    [Fact]
    public Task OverloadResolution() => Returns("five", """
        static class U
        {
            public static string M(Buffer<int, 5> b) => "five";
            public static string M<int N>(Buffer<int, N> b) => "any";
        }

        static class P { public static object? Run() => U.M(new Buffer<int, 5>()); }
        """);

    [Fact]
    public Task OverloadResolutionAny() => Returns("any", """
        static class U
        {
            public static string M(Buffer<int, 5> b) => "five";
            public static string M<int N>(Buffer<int, N> b) => "any";
        }

        static class P { public static object? Run() => U.M(new Buffer<int, 6>()); }
        """);

    [Fact]
    public Task OverloadByArityTypeAndConst() => Returns("const", """
        static class U
        {
            public static string M<T>() => "type";
            public static string M<int A, int B>() => "const";
        }

        static class P { public static object? Run() => U.M<1, 2>(); }
        """);

    [Fact]
    public Task MethodGroup() => Returns("10,10", """
        static class U { public static int Tw<int N>(int x) => N * 2; }

        static class P { public static object? Run() => string.Join(",", new[] { 1, 2 }.Select(U.Tw<5>)); }
        """);

    [Fact]
    public Task UserDefinedConversionBetweenConstants() => Returns("6", """
        readonly struct M<int N>
        {
            public static implicit operator M<N>(int x) => default;
            public int P => N;
        }

        static class P
        {
            public static object? Run()
            {
                M<6> m = 3;
                return m.P;
            }
        }
        """);

    [Fact]
    public Task UserOperatorsTrueFalse() => Returns("yes", """
        struct M<int N>
        {
            public static bool operator true(M<N> m) => N > 3;
            public static bool operator false(M<N> m) => N <= 3;
        }

        static class P { public static object? Run() => new M<5>() ? "yes" : "no"; }
        """);

    [Fact]
    public Task ForeachOverConstTypeExtension() => Returns("6", """
        static class U
        {
            public static IEnumerator<int> GetEnumerator<int N>(this Buffer<int, N> b) { for (int i = 1; i <= N; i++) yield return i; }
        }

        static class P
        {
            public static object? Run()
            {
                int s = 0;
                foreach (int i in new Buffer<int, 3>()) s += i;
                return s;
            }
        }
        """);

    [Fact]
    public Task DeconstructMethod() => Returns("5 6", """
        class D<int A, int B> { public void Deconstruct(out int a, out int b) => (a, b) = (A, B); }

        static class P
        {
            public static object? Run()
            {
                var (a, b) = new D<5, 6>();
                return a + " " + b;
            }
        }
        """);

    [Fact]
    public Task TOfTheEnclosingTypeInAMethod() => Returns("7", """
        class A<T> { public T M<T V>() => V; }

        static class P { public static object? Run() => new A<int>().M<7>(); }
        """);

    [Fact]
    public Task TOfTheLocalFunctionItself() => Returns("7", """
        static class P
        {
            public static object? Run()
            {
                T F<T, T V>() => V;
                return F<int, 7>();
            }
        }
        """);

    [Fact]
    public Task TOfTheOuterTypeInNestedType() => Returns("7", """
        class A<T> { public class B<T V> { public T P => V; } }

        static class P { public static object? Run() => new A<int>.B<7>().P; }
        """);

    [Fact]
    public Task OverrideWithoutTheType() => Compiles("""
        class B { public virtual void M<int N>() { } }
        class A : B { public override void M<N>() { } }
        """);

    [Fact]
    public Task OverrideWithAnotherName() => Returns("5", """
        class B { public virtual int M<int N>() => 0; }
        class A : B { public override int M<int K>() => K; }

        static class P { public static object? Run() => ((B)new A()).M<5>(); }
        """);

    [Fact]
    public Task OverrideWithATypeParameterAsType() => Returns("5", """
        class B { public virtual T M<T, T V>() => V; }
        class A : B { public override U M<U, U V>() => V; }

        static class P { public static object? Run() => ((B)new A()).M<int, 5>(); }
        """);

    [Fact]
    public Task OverrideInGenericClass() => Returns("5", """
        class B<T> { public virtual T M<T V>() => V; }
        class A : B<int> { public override int M<int V>() => V; }

        static class P { public static object? Run() => ((B<int>)new A()).M<5>(); }
        """);
}

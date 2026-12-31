using System.Threading.Tasks;
using Xunit;

namespace ConstGenerics.Tests.Combinations;

/// <summary>Constants that are calculated from parameters: <c>Matrix&lt;Rows + 1, Columns&gt;</c>, and <c>const</c>s with such a value.</summary>
public sealed class CalculationTests : CombinationTests
{
    [Fact]
    public Task ConstField() => Returns("6", """
        class A<int N>
        {
            public const int Next = N + 1;
            public int M() => Next;
        }

        static class P { public static object? Run() => new A<5>().M(); }
        """);

    [Fact]
    public Task ConstFieldKnown() => Returns("6", """
        class A<int N> { public const int Next = N + 1; }

        static class P { public static object? Run() => A<5>.Next; }
        """);

    [Fact]
    public Task ConstLocalAndChain() => Returns("27", """
        class A<int N>
        {
            const int Two = N * 2;
            const int More = Two + N;
            public int M()
            {
                const int Copy = More;
                const int L = Copy - N + 12;
                return L + N;
            }
        }

        static class P { public static object? Run() => new A<5>().M(); }
        """);

    [Fact]
    public Task ConstStringAndBool() => Returns("ab!True", """
        class A<string S, int N>
        {
            const string T = S + "!";
            const bool Big = N > 3 && S != "x";
            public string M() => T + Big;
        }

        static class P { public static object? Run() => new A<"ab", 5>().M(); }
        """);

    [Fact]
    public Task SimplifyInSignature() => Returns("5", """
        class A<int N>
        {
            public static int M(Buffer<int, N + 1 - 1> b)
            {
                Buffer<int, N> c = b;
                return c.Length;
            }
        }

        static class P { public static object? Run() => A<5>.M(new Buffer<int, 5>()); }
        """);

    [Fact]
    public Task KnownAtTheCall() => Returns("6", """
        class A<int N> { public static int M(Buffer<int, N + 1> b) => 6; }

        static class P { public static object? Run() => A<5>.M(new Buffer<int, 6>()); }
        """);

    [Fact]
    public Task AddRow() => Returns("3x2 True", """
        class Matrix<int Rows, int Columns>
        {
            public Matrix<Rows + 1, Columns> AddRow() => new();
            public override string ToString() => Rows + "x" + Columns;
        }

        static class P
        {
            public static object? Run() =>
                new Matrix<2, 2>().AddRow() + " " + (new Matrix<2, 2>().AddRow() is Matrix<3, 2>);
        }
        """);

    [Fact]
    public Task Chained() => Returns("5x4", """
        class Matrix<int Rows, int Columns>
        {
            public Matrix<Rows + 1, Columns> AddRow()
            {
                var m = new Matrix<Rows + 1, Columns>();
                return m;
            }
            public Matrix<Rows + 1, Columns * 2> Big() => new Matrix<Rows + 1, Columns * 2>();
            public override string ToString() => Rows + "x" + Columns;
        }

        static class P { public static object? Run() => new Matrix<2, 2>().AddRow().Big().AddRow().ToString(); }
        """);

    [Fact]
    public Task LazyProperty() => Returns("5", """
        class Matrix<int Rows>
        {
            Matrix<Rows + 1> _t;
            public Matrix<Rows + 1> Taller => _t ??= new Matrix<Rows + 1>();
            public int R => Rows;
        }

        static class P { public static object? Run() => new Matrix<2>().Taller.Taller.Taller.R; }
        """);

    [Fact]
    public Task AutoProperties() => Returns("3 4", """
        class Box<int N> { public int V => N; }
        class Matrix<int Rows>
        {
            public Box<Rows + 1> A { get; } = new Box<Rows + 1>();
            public Box<Rows + 2> B { get; set; }
            public Matrix() { B = new(); }
        }

        static class P { public static object? Run() => new Matrix<2>().A.V + " " + new Matrix<2>().B.V; }
        """);

    [Fact]
    public Task LambdaAndLocalFunction() => Returns("7,7", """
        class Box<int N> { public int V => N; }
        class U
        {
            public static string M<int N>()
            {
                var b = new Box<N + 2>();
                int k = 0;
                Func<int> f = () => b.V + k;
                int L() => new Box<N + 2>().V;
                return f() + "," + L();
            }
        }

        static class P { public static object? Run() => U.M<5>(); }
        """);

    [Fact]
    public Task StructThatGrows() => Returns("6 1 6", """
        struct Vek<T, int N>
        {
            public T X;
            public int L => N;
            public Vek<T, N + 1> Append(T x)
            {
                var v = new Vek<T, N + 1>();
                v.X = x;
                return v;
            }
            public int Take(Vek<T, N + 1> v) => v.L;
        }

        static class P
        {
            public static object? Run()
            {
                var v = new Vek<int, 5>();
                var w = v.Append(1);
                return "" + (w.L + " " + w.X + " " + v.Take(w));
            }
        }
        """);

    [Fact]
    public Task Iterator() => Returns("1,2,3", """
        class Box<int N> { public int V => N; }
        class U
        {
            public static IEnumerable<Box<N + 1>> M<int N>() { yield return new Box<N + 1>(); }
            public static IEnumerable<int> K<int N>()
            {
                var b = new Box<N + 1>();
                for (int i = 1; i <= b.V; i++) yield return i;
            }
        }

        static class P { public static object? Run() => string.Join(",", U.K<2>()); }
        """);

    [Fact]
    public Task Async() => Returns("3", """
        class Box<int N> { public int V => N; }
        class U
        {
            public static async System.Threading.Tasks.Task<Box<N + 1>> M<int N>()
            {
                await System.Threading.Tasks.Task.Yield();
                return new Box<N + 1>();
            }
        }

        static class P { public static object? Run() => U.M<2>().Result.V; }
        """);

    [Fact]
    public Task InterfaceWithAConstant() => Returns("6", """
        class Box<int N> { public int V => N; }
        interface IGrow<int N> { Box<N + 1> Grow(); }
        class Five : IGrow<5> { public Box<6> Grow() => new(); }

        static class P { public static object? Run() => ((IGrow<5>)new Five()).Grow().V; }
        """);

    [Fact]
    public Task InterfaceGeneric() => Returns("6", """
        class Box<int N> { public int V => N; }
        interface IGrow<int N> { Box<N + 1> Grow(); }
        class G<int N> : IGrow<N> { public Box<N + 1> Grow() => new(); }

        static class P { public static object? Run() => ((IGrow<5>)new G<5>()).Grow().V; }
        """);

    [Fact]
    public Task Override() => Returns("6 6", """
        class Box<int N> { public int V => N; }
        abstract class Shape<int N> { public abstract Box<N + 1> Grow(); }
        class Five : Shape<5> { public override Box<6> Grow() => new(); }
        class G<int N> : Shape<N> { public override Box<N + 1> Grow() => new(); }

        static class P
        {
            public static object? Run()
            {
                Shape<5> a = new Five(), b = new G<5>();
                return "" + (a.Grow().V + " " + b.Grow().V);
            }
        }
        """);

    [Fact]
    public Task Record() => Returns("True 3", """
        record Box<int N>(int A) { public int V => N; }
        record U<int N>(Box<N + 1> B, string S);

        static class P
        {
            public static object? Run()
            {
                var p = new U<2>(new Box<3>(1), "a");
                return "" + ((p == new U<2>(new Box<3>(1), "a")) + " " + p.B.V);
            }
        }
        """);

    [Fact]
    public Task StaticConstructor() => Returns("4 5 6", """
        class Box<int N> { public int V => N; }
        class M<int R>
        {
            static readonly Box<R + 1> A = new();
            static readonly Box<R + 2> B;
            public static readonly int C = new Box<R + 3>().V;
            static M() { B = new(); }
            public static string S => A.V + " " + B.V + " " + C;
        }

        static class P { public static object? Run() => M<3>.S; }
        """);

    [Fact]
    public Task ConstructorChain() => Returns("4 9 4", """
        class Box<int N> { public int V => N; }
        class M<int R>
        {
            readonly Box<R + 1> a;
            readonly int k = new Box<R * 3>().V;
            public M(Box<R + 1> b, int z = 1)
            {
                if (z == 0) return;
                a = b;
            }
            public M() : this(new Box<R + 1>()) { }
            public string S => a.V + " " + k + " " + a.V;
        }

        static class P { public static object? Run() => new M<3>().S; }
        """);

    [Fact]
    public Task BaseCallWithCalculatedArgument() => Returns("4 4", """
        class Box<int N> { public int V => N; }
        class B0
        {
            public object O;
            public B0(object o) { O = o; }
        }
        class M<int R> : B0
        {
            public M() : base(new Box<R + 1>()) { }
            public M(Box<R + 1> b) : base(b) { }
            public int V => ((Box<R + 1>)O).V;
        }

        static class P { public static object? Run() => new M<3>().V + " " + new M<3>(new Box<4>()).V; }
        """);

    [Fact]
    public Task PrimaryConstructor() => Returns("4 5", """
        class Box<int N> { public int V => N; }
        class M<int R>(Box<R + 1> b)
        {
            Box<R + 2> c = new();
            public int V => b.V;
            public int W => c.V;
        }

        static class P { public static object? Run() => new M<3>(new Box<4>()).V + " " + new M<3>(new()).W; }
        """);

    [Fact]
    public Task IndexerAndOperators() => Returns("8 5 5", """
        class Box<int N> { public int V => N; }
        class M<int R>
        {
            public Box<R + 1> this[Box<R + 1> i] => new();
            public static M<R + 1> operator +(M<R> a, Box<R> b) => new();
            public static implicit operator Box<R + 1>(M<R> m) => new();
            public int V => R;
        }

        static class P
        {
            public static object? Run()
            {
                var m = new M<4>();
                Box<5> b = m;
                return (m[new Box<5>()].V + 3) + " " + (m + new Box<4>()).V + " " + b.V;
            }
        }
        """);

    [Fact]
    public Task GenericMethods() => Returns("12 8 7", """
        class Box<int N> { public int V => N; }
        class U
        {
            public static Box<A * B> Mul<int A, int B>(Box<A> a, Box<B> b) => new();
            public static Box<A + B> Add<int A, int B>() => new Box<A + B>();
        }

        static class P
        {
            public static object? Run() =>
                U.Mul(new Box<3>(), new Box<4>()).V + " " + U.Mul<2, 4>(new(), new()).V + " " + U.Add<3, 4>().V;
        }
        """);

    [Fact]
    public Task ExplicitArgumentForACalculatedParameter() => Returns("4", """
        class Box<int N> { public int V => N; }
        class U { public static int Take<int A>(Box<A + 1> a) => a.V; }

        static class P { public static object? Run() => U.Take<3>(new Box<4>()); }
        """);

    [Fact]
    public Task RecursionWithIf() => Returns("0 1 1 2 3 5 8", """
        class U
        {
            public static int F<int N>()
            {
                if (N < 2) return N;
                return F<N - 1>() + F<N - 2>();
            }
        }

        static class P
        {
            public static object? Run() =>
                U.F<0>() + " " + U.F<1>() + " " + U.F<2>() + " " + U.F<3>() + " " + U.F<4>() + " " + U.F<5>() + " " + U.F<6>();
        }
        """);

    [Fact]
    public Task ArraysListsAndTuples() => Returns("4,4,4,4", """
        class Box<int N> { public int V => N; }
        struct SB<int N> { public int V => N; }
        class U<int R>
        {
            public Box<R + 1>[] A() => [new(), new()];
            public List<Box<R + 1>> L() => new() { new() };
            public (Box<R + 1>, int) T() => (new(), 1);
            public SB<R + 1>? N() => new SB<R + 1>();
        }

        static class P
        {
            public static object? Run()
            {
                var p = new U<3>();
                return p.A()[1].V + "," + p.L()[0].V + "," + p.T().Item1.V + "," + p.N()!.Value.V;
            }
        }
        """);

    [Fact]
    public Task RefAndOut() => Returns("4 4 4", """
        class Box<int N> { public int V => N; }
        class U<int R>
        {
            Box<R + 1> f = new();
            public void O(out Box<R + 1> o) => o = new();
            public ref Box<R + 1> Rf() => ref f;
            public int I(in Box<R + 1> i) => i.V;
        }

        static class P
        {
            public static object? Run()
            {
                var p = new U<3>();
                p.O(out var o);
                return o.V + " " + p.Rf().V + " " + p.I(new Box<4>());
            }
        }
        """);

    [Fact]
    public Task Strings() => Returns("abc abcd", """
        class Name<string S>
        {
            public string V => S;
            public Name<S + "c"> C() => new();
            public Name<S + "cd"> D() => new();
        }

        static class P { public static object? Run() => new Name<"ab">().C().V + " " + new Name<"ab">().D().V; }
        """);

    [Fact]
    public Task BoolsAndEnums() => Returns("True Blue Green", """
        enum E { Red, Green, Blue }
        class F<bool B, E C>
        {
            public string V => B + " " + C;
            public F<!B, C + 1> N() => new();
            public F<B, (E)1> K() => new();
        }

        static class P
        {
            public static object? Run() =>
                new F<false, E.Green>().N().V + " " + new F<false, E.Green>().K().V.Split(' ')[1];
        }
        """);

    [Fact]
    public Task LongAndByteCasts() => Returns("7 200", """
        class L<long N> { public long V => N; }
        class Y<byte N> { public int V => N; }
        class U<int R>
        {
            public L<R + 1> A() => new();
            public Y<(byte)(R + 194)> B() => new();
        }

        static class P { public static object? Run() => new U<6>().A().V + " " + new U<6>().B().V; }
        """);

    [Fact]
    public Task Conditional() => Returns("9 1", """
        class Box<int N> { public int V => N; }
        class U<int R> { public Box<(R > 5 ? R : 1)> A() => new(); }

        static class P { public static object? Run() => new U<9>().A().V + " " + new U<3>().A().V; }
        """);

    [Fact]
    public Task EqualCalculationsAreTheSameType() => Returns("True True", """
        class Box<int N> { public int V => N; }
        class U<int R>
        {
            public object A() => new Box<R + 1>();
            public object B() => new Box<1 + R>();
            public bool C(object o) => o is Box<R + 1 + 0>;
        }

        static class P
        {
            public static object? Run() => new U<3>().C(new U<3>().B()) + " " + (new U<3>().A() is Box<4>);
        }
        """);

    [Fact]
    public Task EventsAndDelegates() => Returns("4 4", """
        class Box<int N> { public int V => N; }
        class U<int R>
        {
            public Func<Box<R + 1>> F => () => new();
            public event Action<Box<R + 1>> E;
            public void Raise() => E?.Invoke(new());
            public Func<Box<R + 1>> G() => Make;
            Box<R + 1> Make() => new();
        }

        static class P
        {
            public static object? Run()
            {
                var p = new U<3>();
                int k = 0;
                p.E += b => k = b.V;
                p.Raise();
                return p.F().V + " " + k;
            }
        }
        """);

    [Fact]
    public Task MethodGroup() => Returns("4", """
        class Box<int N> { public int V => N; }
        class U<int R>
        {
            public Func<Box<R + 1>> G() => Make;
            Box<R + 1> Make() => new();
        }

        static class P { public static object? Run() => new U<3>().G()().V; }
        """);

    [Fact]
    public Task StaticGenericValueCache() => Returns("4 4", """
        class Box<int N>
        {
            public static int Count;
            public static Box<N> I { get; } = new();
            public int V => N;
        }
        class U<int R>
        {
            public static int A()
            {
                Box<R + 1>.Count++;
                return Box<R + 1>.I.V;
            }
        }

        static class P { public static object? Run() => U<3>.A() + " " + Box<4>.I.V; }
        """);

    [Fact]
    public Task TryAndUsingAndForeach() => Returns("4 4 fin", """
        class Box<int N> : IDisposable
        {
            public int V => N;
            public void Dispose() { }
        }
        class U<int R>
        {
            public string A()
            {
                string s = "";
                try
                {
                    using var b = new Box<R + 1>();
                    s += b.V;
                    foreach (var x in new List<Box<R + 1>> { b }) s += " " + x.V;
                    throw new Exception();
                }
                catch { } finally
                {
                    s += " fin";
                }
                return s;
            }
        }

        static class P { public static object? Run() => new U<3>().A(); }
        """);

    [Fact]
    public Task AsyncStateAcrossAwait() => Returns("4 5", """
        class Box<int N> { public int V => N; }
        class U<int R>
        {
            public async Task<string> A()
            {
                var b = new Box<R + 1>();
                await Task.Yield();
                var c = new Box<R + 2>();
                await Task.Yield();
                return b.V + " " + c.V;
            }
        }

        static class P { public static object? Run() => new U<3>().A().Result; }
        """);

    [Fact]
    public Task IteratorOfACalculatedType() => Returns("4 5", """
        class Box<int N> { public int V => N; }
        class U<int R>
        {
            public IEnumerable<Box<R + 1>> A()
            {
                yield return new();
                yield return new();
            }
            public IEnumerable<int> B()
            {
                foreach (var a in A()) yield return a.V;
                yield return new Box<R + 2>().V;
            }
        }

        static class P { public static object? Run() => string.Join(" ", new U<3>().B().Distinct()); }
        """);

    [Fact]
    public Task NestedTypes() => Returns("4 5", """
        class U<int R>
        {
            public class In<int K>
            {
                public string V => R + " " + K;
                public U<R + 1>.In<K + 1> Up() => new();
            }
        }

        static class P { public static object? Run() => new U<3>.In<4>().Up().V; }
        """);

    [Fact]
    public Task ExtensionBlock() => Returns("4", """
        class Box<int N> { public int V => N; }
        static class X
        {
            extension<int N>(Box<N> b)
            {
                public Box<N + 1> Next() => new();
                public int W => new Box<N + 1>().V;
            }
        }

        static class P { public static object? Run() => new Box<3>().Next().V; }
        """);

    [Fact]
    public Task OldExtension() => Returns("4", """
        class Box<int N> { public int V => N; }
        static class X { public static Box<N + 1> Next<int N>(this Box<N> b) => new(); }

        static class P { public static object? Run() => new Box<3>().Next().V; }
        """);

    [Fact]
    public Task CalculatedTypesInPatterns() => Returns("four", """
        class Box<int N> { public int V => N; }
        class U<int R>
        {
            public string A(object o) => o switch { Box<R> => "same", Box<R + 1> { V: 4 } b => "four", _ => "no" };
        }

        static class P { public static object? Run() => new U<3>().A(new Box<4>()); }
        """);

    [Fact]
    public Task StructFieldsThroughClass() => Returns("4 7", """
        struct V2<int N>
        {
            public int X;
            public int L => N;
        }
        class U<int R>
        {
            public V2<R + 1> Make(int x) => new() { X = x };
            public int Use()
            {
                var v = Make(7);
                return v.X;
            }
        }

        static class P
        {
            public static object? Run()
            {
                var p = new U<3>();
                return p.Make(1).L + " " + p.Use();
            }
        }
        """);

    [Fact]
    public Task StructThisMutation() => Returns("5", """
        struct V2<int N>
        {
            public int X;
            public void Inc()
            {
                var t = new List<V2<N + 1>>();
                X += N + t.Count;
            }
        }

        static class P
        {
            public static object? Run()
            {
                var v = new V2<5>();
                v.Inc();
                return v.X;
            }
        }
        """);

    [Fact]
    public Task SpanAndStackalloc() => Returns("6", """
        class U<int R>
        {
            public static int A()
            {
                Span<int> s = stackalloc int[R + 1];
                s.Fill(1);
                int t = 0;
                foreach (var x in s) t += x;
                return t + new List<U<R + 1>>().Count;
            }
        }

        static class P { public static object? Run() => U<5>.A(); }
        """);

    [Fact]
    public Task RecordWith() => Returns("U { B = 3, M = 1 }", """
        record R1<int N>(int A);
        record U<int N>(int B, int M) { public R1<N + 1> Q() => new(1) { A = 2 }; }

        static class P { public static object? Run() => new U<2>(1, 1) with { B = 3 }; }
        """);

    [Fact]
    public Task RecordWithACalculatedParameter() => Returns("2 True", """
        record R1<int N>(int A);
        record U<int N>(R1<N + 1> Q) { }

        static class P
        {
            public static object? Run()
            {
                var p = new U<2>(new R1<3>(2));
                return p.Q.A + " " + p.Equals(p with { });
            }
        }
        """);

    [Fact]
    public Task Query() => Returns("4 5", """
        class Box<int N> { public int V => N; }
        class U<int R>
        {
            public string A() => string.Join(" ", from i in new[] { 0, 1 } let b = new Box<R + 1>() select b.V + i);
        }

        static class P { public static object? Run() => new U<3>().A(); }
        """);

    [Fact]
    public Task AnonymousTypeAndDynamic() => Returns("4 4", """
        class Box<int N> { public int V => N; }
        class U<int R>
        {
            public string A()
            {
                var a = new { B = new Box<R + 1>() };
                dynamic d = new Box<R + 1>();
                return a.B.V + " " + a.B.V;
            }
        }

        static class P { public static object? Run() => new U<3>().A(); }
        """);

    [Fact]
    public Task GenericClassesShareTheirCode() => Returns("s4 o4 i4 s4", """
        class Box<T, int N>
        {
            public T X;
            public string V => typeof(T).Name.ToLower()[0] + "" + N;
        }
        class U<T, int R>
        {
            public Box<T, R + 1> A() => new();
            public static Box<T, R + 1> B() => new();
        }

        static class P
        {
            public static object? Run() =>
                new U<string, 3>().A().V + " " + new U<object, 3>().A().V + " " + new U<int, 3>().A().V + " " + U<string, 3>.B().V;
        }
        """);

    [Fact]
    public Task GenericStructsShareTheirCode() => Returns("s4 s5", """
        struct Box<T, int N>
        {
            public T X;
            public string V => typeof(T).Name.ToLower()[0] + "" + N;
            public Box<T, N + 1> Up() => new();
        }
        class U<T, int R> { public Box<T, R + 1> A() => new(); }

        static class P
        {
            public static object? Run() => new U<string, 3>().A().V + " " + new U<string, 3>().A().Up().V;
        }
        """);

    [Fact]
    public Task GenericMethodsShareTheirCode() => Returns("s5 k5", """
        class Box<T, int N> { public string V => typeof(T).Name.ToLower()[0] + "" + N; }
        class U
        {
            public static Box<T, N + 1> A<T, int N>(T t) => new();
            public Box<T, N + 1> I<T, int N>(T t) => new();
        }
        class K { }

        static class P { public static object? Run() => U.A<string, 4>("").V + " " + new U().I<K, 4>(null!).V; }
        """);

    [Fact]
    public Task DefaultInterfaceMethod() => Returns("4 s4", """
        class Box<T, int N>
        {
            public T X;
            public string V => (typeof(T) == typeof(string) ? "s" : "") + N;
        }
        interface I<T, int R> { Box<T, R + 1> A() => new(); }
        class C1 : I<int, 3> { }
        class C2 : I<string, 3> { }

        static class P
        {
            public static object? Run() => ((I<int, 3>)new C1()).A().V + " " + ((I<string, 3>)new C2()).A().V;
        }
        """);

    [Fact]
    public Task StaticAbstract() => Returns("4 4", """
        class Box<int N> { public int V => N; }
        interface I<int R>
        {
            static abstract Box<R + 1> Make();
            static virtual Box<R + 1> Other() => new();
        }
        class C : I<3> { public static Box<4> Make() => new(); }
        class U
        {
            public static int M<T, int N>() where T : I<N> => T.Make().V;
            public static int O<T, int N>() where T : I<N> => T.Other().V;
        }

        static class P { public static object? Run() => U.M<C, 3>() + " " + U.O<C, 3>(); }
        """);

    [Fact]
    public Task RefStructParams() => Returns("4 7", """
        struct V2<int N>
        {
            public int X;
            public int L => N;
        }
        class U<int R>
        {
            public void Set(ref V2<R + 1> v) => v.X = 7;
            public int Get(in V2<R + 1> v) => v.L;
            public void Out(out V2<R + 1> v) => v = default;
        }

        static class P
        {
            public static object? Run()
            {
                var v = new V2<4>();
                var p = new U<3>();
                p.Set(ref v);
                return p.Get(in v) + " " + v.X;
            }
        }
        """);

    [Fact]
    public Task OwnDelegate() => Returns("4 4 4", """
        class Box<int N> { public int V => N; }
        delegate Box<N + 1> D<int N>(Box<N + 1> b);
        class U<int R> { public D<R> M() => b => b; }
        class Q
        {
            public static Box<4> S(Box<4> b) => b;
            public Box<4> I(Box<4> b) => b;
        }

        static class P
        {
            public static object? Run()
            {
                D<3> d = b => b;
                D<3> e = Q.S;
                return d(new()).V + " " + e(new Box<4>()).V + " " + new U<3>().M()(new()).V;
            }
        }
        """);

    [Fact]
    public Task CovariantAndChainedOverrides() => Returns("6 6", """
        class Box<int N> { public int V => N; }
        class A<int N> { public virtual Box<N + 1> G() => new(); }
        class B<int N> : A<N> { public override Box<N + 1> G() => base.G(); }
        class C : B<5> { public override Box<6> G() => base.G(); }

        static class P { public static object? Run() => new C().G().V + " " + ((A<5>)new C()).G().V; }
        """);

    [Fact]
    public Task ImplicitImplementationViaBase() => Returns("6", """
        class Box<int N> { public int V => N; }
        interface I<int N> { Box<N + 1> G(); }
        class B0 { public Box<6> G() => new(); }
        class C : B0, I<5> { }

        static class P { public static object? Run() => ((I<5>)new C()).G().V; }
        """);

    [Fact]
    public Task OverloadsByCalculation() => Returns("1 2", """
        class Box<int N> { }
        class U<int R>
        {
            public int M(Box<R + 1> a) => 1;
            public int M(Box<R + 2> a) => 2;
        }

        static class P { public static object? Run() => new U<3>().M(new Box<4>()) + " " + new U<3>().M(new Box<5>()); }
        """);

    [Fact]
    public Task CalculatedConstAsAnArgument() => Returns("10 11", """
        class Box<int N> { public int V => N; }
        class M<int R>
        {
            const int Two = R * 2;
            public Box<Two> A() => new();
            public Box<Two + 1> B() => new();
        }

        static class P { public static object? Run() => new M<5>().A().V + " " + new M<5>().B().V; }
        """);

    [Fact]
    public Task ConstLocalAsArgument() => Returns("10", """
        class Box<int N> { public int V => N; }
        class M<int R>
        {
            public int A()
            {
                const int Two = R * 2;
                var b = new Box<Two>();
                return b.V;
            }
        }

        static class P { public static object? Run() => new M<5>().A(); }
        """);

    [Fact]
    public Task PublicConstReadOutside() => Returns("6 6", """
        class A<int N>
        {
            public const int Next = N + 1;
            public static int S => Next;
        }

        static class P { public static object? Run() => A<5>.Next + " " + A<5>.S; }
        """);

    [Fact]
    public Task ConstOfAnotherTypeAsAnArgument() => Returns("7", """
        class Box<int N> { public int V => N; }
        class A<int N> { public const int Next = N + 1; }
        class U<int R> { public int M() => new Box<A<R>.Next>().V; }

        static class P { public static object? Run() => new U<6>().M(); }
        """);

    [Fact]
    public Task GenericLocalFunction() => Returns("4", """
        class Box<int N> { public int V => N; }
        class U<int R>
        {
            public int M()
            {
                Box<R + 1> L<T>(T t) => new();
                return L("").V;
            }
        }

        static class P { public static object? Run() => new U<3>().M(); }
        """);

    [Fact]
    public Task ClosuresInALoop() => Returns("12", """
        class Box<int N> { public int V => N; }
        class U<int R>
        {
            public int M()
            {
                var l = new List<Func<int>>();
                for (int i = 0; i < 3; i++)
                {
                    var b = new Box<R + 1>();
                    l.Add(() => b.V);
                }
                return l.Sum(f => f());
            }
        }

        static class P { public static object? Run() => new U<3>().M(); }
        """);

    [Fact]
    public Task AsyncIterator() => Returns("4", """
        class Box<int N> { public int V => N; }
        class U<int R>
        {
            public async IAsyncEnumerable<Box<R + 1>> A()
            {
                await Task.Yield();
                yield return new();
            }
            public async Task<int> M()
            {
                await foreach (var a in A()) return a.V;
                return 0;
            }
        }

        static class P { public static object? Run() => new U<3>().M().Result; }
        """);

    [Fact]
    public Task ParamsAndOptional() => Returns("2 1", """
        class Box<int N> { public int V => N; }
        class U<int R>
        {
            public int M(params Box<R + 1>[] b) => b.Length;
            public int O(Box<R + 1> b = null!, int k = 1) => k;
        }

        static class P { public static object? Run() => new U<3>().M(new(), new()) + " " + new U<3>().O(); }
        """);

    [Fact]
    public Task CompareTypesAtRunTime() => Returns("True True", """
        class U<int R>
        {
            public object N() => new U<R + 1>();
            public bool Is(object o) => o is U<R + 1>;
        }

        static class P
        {
            public static object? Run() => (new U<3>().N().GetType() == typeof(U<4>)) + " " + new U<3>().Is(new U<4>());
        }
        """);

    [Fact]
    public Task UnsafeAndPointers() => Returns("4", """
        unsafe struct V2<int N>
        {
            public int X;
            public int L => N;
        }
        unsafe class U<int R>
        {
            public int M()
            {
                V2<R + 1> v = default;
                V2<R + 1>* p = &v;
                return p->L;
            }
        }

        static class P { public static object? Run() => new U<3>().M(); }
        """);

    [Fact]
    public Task MutualRecursion() => Returns("True False", """
        class U
        {
            public static bool Even<int N>() => N == 0 || Odd<N - 1>();
            public static bool Odd<int N>() => N != 0 && Even<N - 1>();
        }

        static class P { public static object? Run() => U.Even<8>() + " " + U.Even<7>(); }
        """);

    [Fact]
    public Task MatrixMultiply() => Returns("2x4", """
        class Matrix<int R, int C>
        {
            public Matrix<R, K> Mul<int K>(Matrix<C, K> o) => new();
            public Matrix<C, R> T() => new();
            public Matrix<R + R, C> D() => new();
            public string S => R + "x" + C;
        }

        static class P { public static object? Run() => new Matrix<2, 3>().Mul(new Matrix<3, 4>()).S; }
        """);

    [Fact]
    public Task ConcatVectors() => Returns("7 1,2,3,4,5,6,7", """
        class Vek<T, int N>
        {
            public T[] D = new T[N];
            public Vek<T, N + M> Concat<int M>(Vek<T, M> o)
            {
                var r = new Vek<T, N + M>();
                D.CopyTo(r.D, 0);
                o.D.CopyTo(r.D, N);
                return r;
            }
        }

        static class P
        {
            public static object? Run() =>
                new Vek<int, 3> { D = [1, 2, 3] }.Concat(new Vek<int, 4> { D = [4, 5, 6, 7] }).D is var d ? d.Length + " " + string.Join(",", d) : "";
        }
        """);

    [Fact]
    public Task InlineArrayStyle() => Returns("4", """
        class Box<int N> { public int V => N; }
        class U<int R> { public int M(Box<R + 1> b) => b switch { { V: 4 } => 4, _ => 0 }; }

        static class P { public static object? Run() => new U<3>().M(new()); }
        """);

    [Fact]
    public Task NullableReference() => Returns("4 null", """
        class Box<int N> { public int V => N; }
        class U<int R> { public Box<R + 1>? A(bool b) => b ? new() : null; }

        static class P
        {
            public static object? Run() => new U<3>().A(true)!.V + " " + (new U<3>().A(false)?.V.ToString() ?? "null");
        }
        """);

    [Fact]
    public Task ConstOfAnotherClassInAPrimaryConstructor() => Returns("ok", """
        class Box<int N> { }
        class K { public const int Two = 2; }
        class M(Box<K.Two> b, Box<K.Two + 1> c)
        {
            public const int One = 2;
            public object O => (b, c);
        }

        static class P { public static object? Run() => new M(new(), new()).O is null ? "" : "ok"; }
        """);
}

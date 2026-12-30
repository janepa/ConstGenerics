using System.Threading.Tasks;
using Xunit;

namespace ConstGenerics.Tests.Combinations;

/// <summary>Kinds of types with constants: records, ref structs, nested, partial, generic math and others.</summary>
public sealed class TypeTests : CombinationTests
{
    [Fact]
    public Task PrimaryConstructor() => Returns("8", """
        class A<int N>(int x) { public int P => x + N; }

        static class P { public static object? Run() => new A<5>(3).P; }
        """);

    [Fact]
    public Task PrimaryConstructorDefaultBase() => Returns("13", """
        class B<int N>(int x) { public int P => x + N; }
        class A<int N>(int y) : B<N>(y * 2) { }

        static class P { public static object? Run() => new A<5>(4).P; }
        """);

    [Fact]
    public Task RecordEquality() => Returns("TrueFalse", """
        record A<int N>(int X);

        static class P
        {
            public static object? Run() => $"{new A<5>(1) == new A<5>(1)}{new A<5>(1).Equals((object)new A<6>(1))}";
        }
        """);

    [Fact]
    public Task RecordToString() => Returns("A { X = 1, P = 5 }", """
        record A<int N>(int X) { public int P => N; }

        static class P { public static object? Run() => new A<5>(1).ToString(); }
        """);

    [Fact]
    public Task RecordStructWith() => Returns("7 5", """
        readonly record struct A<int N>(int X) { public int P => N; }

        static class P { public static object? Run() => (new A<5>(1) with { X = 7 }) is var a ? $"{a.X} {a.P}" : ""; }
        """);

    [Fact]
    public Task RecordInheritance() => Returns("5 6", """
        record B<int N>(int X);
        record A<int N, int M>(int X) : B<N>(X + N) { public int Q => M; }

        static class P
        {
            public static object? Run()
            {
                var a = new A<4, 6>(1);
                return $"{a.X} {a.Q}";
            }
        }
        """);

    [Fact]
    public Task RecordPositionalDeconstruct() => Returns("3", """
        record A<int N>(int X, int Y);

        static class P { public static object? Run() => new A<5>(1, 2) is (var x, var y) ? x + y : 0; }
        """);

    [Fact]
    public Task GenericMathOperators() => Returns("7", """
        readonly struct Mod<int M>(int v) : IAdditionOperators<Mod<M>, Mod<M>, Mod<M>>
        {
            public readonly int V = v % M;
            public static Mod<M> operator +(Mod<M> a, Mod<M> b) => new(a.V + b.V);
            public static implicit operator int(Mod<M> m) => m.V;
            public static explicit operator Mod<M>(int i) => new(i);
        }

        static class P { public static object? Run() => (int)((Mod<10>)9 + (Mod<10>)8); }
        """);

    [Fact]
    public Task EnumerableClass() => Returns("6", """
        class R<int N> : IEnumerable<int>
        {
            public IEnumerator<int> GetEnumerator() { for (int i = 1; i <= N; i++) yield return i; }
            IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
        }

        static class P { public static object? Run() => new R<3>().Sum(); }
        """);

    [Fact]
    public Task PartialConstructor() => Returns("5", """
        partial class A<int N>
        {
            public int X;
            public partial A();
        }
        partial class A<int N> { public partial A() { X = N; } }

        static class P { public static object? Run() => new A<5>().X; }
        """);

    [Fact]
    public Task NestedTypes() => Returns("7", """
        class A<int N> { public struct B<T, int M> { public class C { public int P => N + M; } } }

        static class P { public static object? Run() => new A<3>.B<int, 4>.C().P; }
        """);

    [Fact]
    public Task NestedTypeShadows() => Returns("4", """
        class A<int N> { public class B<int M> { public static int N2 => N * M; } }

        static class P { public static object? Run() => A<2>.B<2>.N2; }
        """);

    [Fact]
    public Task NestedEnum() => Returns("One", """
        class A<int N> { public enum E { Zero, One } }

        static class P { public static object? Run() => A<5>.E.One; }
        """);

    [Fact]
    public Task RefStruct() => Returns("5", """
        ref struct A<int N>
        {
            public Span<int> S;
            public A(Span<int> s) => S = s[..N];
            public int L => S.Length;
        }

        static class P { public static object? Run() => new A<5>(new int[9]).L; }
        """);

    [Fact]
    public Task RefField() => Returns("9", """
        ref struct A<int N>
        {
            ref int r;
            public A(ref int x)
            {
                r = ref x;
                r = N;
            }
        }

        static class P
        {
            public static object? Run()
            {
                int x = 0;
                _ = new A<9>(ref x);
                return x;
            }
        }
        """);

    [Fact]
    public Task AllowsRefStruct() => Returns("5", """
        static class U { public static int M<T, int N>(T x) where T : allows ref struct => N; }

        static class P { public static object? Run() => U.M<Span<int>, 5>(default); }
        """);

    [Fact]
    public Task DestructorAndStaticConstructor() => Returns("5", """
        class A<int N>
        {
            public static readonly int X;
            static A() { X = N; }
            ~A() { }
        }

        static class P { public static object? Run() => A<5>.X; }
        """);

    [Fact]
    public Task GenericAttributeWithConstantsOnEverything() => Returns("3", """
        [AttributeUsage(AttributeTargets.All)] class XAttribute<int N> : Attribute { public int V => N; }
        [X<1>] class A<[X<2>] T, [X<3>] int N>
        {
            [X<4>] public int F;
            [return: X<5>] public int M([X<6>] int p) => p;
            [X<7>] public int P { [X<8>] get; }
        }

        static class P
        {
            public static object? Run() =>
                ((XAttribute<3>)typeof(A<,>).GetGenericArguments()[1].GetCustomAttributes(false).First(x => x is XAttribute<3>)).V;
        }
        """);

    [Fact]
    public Task ConstraintsOnConstType() => Returns("5", """
        class B<int N> { public int P => N; }
        class A<T> where T : B<5>, new() { public int P => new T().P; }
        class D : B<5>;

        static class P { public static object? Run() => new A<D>().P; }
        """);

    [Fact]
    public Task ConstraintWithOwnConstant() => Returns("5", """
        class B<int N> { public int P => N; }
        class A<T, int N> where T : B<N>, new() { public int P => new T().P; }

        static class P { public static object? Run() => new A<B<5>, 5>().P; }
        """);

    [Fact]
    public Task CuriouslyRecurring() => Returns("5", """
        abstract class B<TSelf, int N> where TSelf : B<TSelf, N>
        {
            public int P => N;
            public TSelf Me => (TSelf)this;
        }
        class A : B<A, 5>;

        static class P { public static object? Run() => new A().Me.P; }
        """);

    [Fact]
    public Task NullableConstStruct() => Returns("True", """
        static class P { public static object? Run() => ((Vec<int, 5>?)null).HasValue == false; }
        """);

    [Fact]
    public Task DefaultOfConstStruct() => Returns("5", """
        static class P { public static object? Run() => default(Vec<int, 5>).Length; }
        """);

    [Fact]
    public Task StaticMembersPerConstant() => Returns("1 2", """
        static class C<int N> { public static int X; }

        static class P
        {
            public static object? Run()
            {
                C<1>.X = 1;
                C<2>.X = 2;
                return C<1>.X + " " + C<2>.X;
            }
        }
        """);

    [Fact]
    public Task FieldKeyword() => Returns("10", """
        class A<int N> { public int P { get => field; set => field = value * N; } }

        static class P { public static object? Run() => new A<5> { P = 2 }.P; }
        """);

    [Fact]
    public Task RequiredAndInit() => Returns("5", """
        class A<int N>
        {
            public required int X { get; init; }
            public int P => X * N;
        }

        static class P { public static object? Run() => new A<5> { X = 1 }.P; }
        """);

    [Fact]
    public Task UserCompoundAssignmentOperator() => Returns("5", """
        class M<int N>
        {
            public int X;
            public void operator +=(int x) => X += N;
        }

        static class P
        {
            public static object? Run()
            {
                var m = new M<5>();
                m += 1;
                return m.X;
            }
        }
        """);

    [Fact]
    public Task InlineArray() => Returns("3", """
        [InlineArray(4)] struct Four<T, int N>
        {
            T first;
            public int P => N;
        }

        static class P { public static object? Run() => new Four<int, 3>().P; }
        """);

    [Fact]
    public Task StructLayoutAndFixed() => Returns("5", """
        unsafe struct F<int N>
        {
            public fixed byte B[8];
            public int P => N;
        }

        static class P { public static object? Run() => new F<5>().P; }
        """);

    [Fact]
    public Task FileLocalType() => Returns("5", """
        file class Fl<int N> { public int P => N; }

        static class P { public static object? Run() => new Fl<5>().P; }
        """);

    [Fact]
    public Task ArraysOfConstTypes() => Returns("2 5", """
        static class P
        {
            public static object? Run()
            {
                var a = new Buffer<int, 5>[2];
                a[0] = new();
                Buffer<int, 5>[,] b = new Buffer<int, 5>[1, 2];
                return b.GetLength(1) + " " + a[0].Length;
            }
        }
        """);

    [Fact]
    public Task Negative() => Returns("-5", """
        class A<int N> { public int P => N; }

        static class P { public static object? Run() => new A<-5>().P; }
        """);

    [Fact]
    public Task ManyParameters() => Returns("28", """
        class A<int A1, int A2, int A3, int A4, int A5, int A6, int A7>
        {
            public int P => A1 + A2 + A3 + A4 + A5 + A6 + A7;
        }

        static class P { public static object? Run() => new A<1, 2, 3, 4, 5, 6, 7>().P; }
        """);

    [Fact]
    public Task SameConstantsInNestedGenerics() => Returns("5", """
        class A<T> { }

        static class P
        {
            public static object? Run() =>
                typeof(A<Dictionary<string, List<Buffer<A<Buffer<int, 5>>, 5>>>>).IsGenericType ? 5 : 0;
        }
        """);

    [Fact]
    public Task ConstGenericAliasOfDefaultLiteralType() => Returns("01/01/0001 00:00:00", """
        static class P { public static object? Run() => new Container<DateTime, default>().Get(); }
        """);

    [Fact]
    public Task InterceptableCallerInfo() => Returns("Run", """
        static class U { public static string M<int N>([CallerMemberName] string s = "") => s; }

        static class P { public static object? Run() => U.M<5>(); }
        """);
}

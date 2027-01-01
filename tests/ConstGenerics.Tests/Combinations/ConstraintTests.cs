using System.Threading.Tasks;
using Xunit;

namespace ConstGenerics.Tests.Combinations;

/// <summary>Constants together with <c>where</c>. <see cref="ErrorTests"/> has the constraints that aren't met.</summary>
public sealed class ConstraintTests : CombinationTests
{
    [Fact]
    public Task Class() => Returns("5 True", """
        class Cache<T, int Size> where T : class
        {
            public T?[] Items = new T?[Size];
        }

        static class P { public static object? Run() => $"{new Cache<string, 5>().Items.Length} {new Cache<string, 5>().Items[0] is null}"; }
        """);

    [Fact]
    public Task NullableClass() => Returns("5", """
        class Cache<T, int Size> where T : class? { public int P => Size; }

        static class P { public static object? Run() => new Cache<string?, 5>().P; }
        """);

    [Fact]
    public Task Struct() => Returns("0 5", """
        class Cells<T, int Size> where T : struct
        {
            public T? Last;
            public T[] Items = new T[Size];
        }

        static class P { public static object? Run() => $"{new Cells<int, 5>().Last ?? 0} {new Cells<int, 5>().Items.Length}"; }
        """);

    [Fact]
    public Task NotNull() => Returns("5", """
        class Lookup<TKey, int Size> where TKey : notnull
        {
            public Dictionary<TKey, int> Items = new(Size) { };
            public int P => Size + Items.Count;
        }

        static class P { public static object? Run() => new Lookup<string, 5>().P; }
        """);

    [Fact]
    public Task Unmanaged() => Returns("40", """
        static class Memory
        {
            public static int Bytes<T, int Count>() where T : unmanaged => Unsafe.SizeOf<T>() * Count;
        }

        static class P { public static object? Run() => Memory.Bytes<double, 5>(); }
        """);

    [Fact]
    public Task New() => Returns("3", """
        class Item { public static int Created; public Item() => Created++; }
        class Pool<T, int Size> where T : new()
        {
            public T[] Items = Enumerable.Range(0, Size).Select(_ => new T()).ToArray();
        }

        static class P
        {
            public static object? Run()
            {
                _ = new Pool<Item, 3>();
                return Item.Created;
            }
        }
        """);

    [Fact]
    public Task BaseClass() => Returns("8", """
        abstract class Shape { public abstract int Sides { get; } }
        class Square : Shape { public override int Sides => 4; }
        static class U { public static int Sides<T, int Count>(T shape) where T : Shape => shape.Sides * Count; }

        static class P { public static object? Run() => U.Sides<Square, 2>(new Square()); }
        """);

    [Fact]
    public Task SeveralInterfaces() => Returns("7", """
        static class U
        {
            public static int Add<T, int N>(T value) where T : struct, IComparable<T>, IFormattable, IConvertible =>
                value.CompareTo(default) > 0 ? value.ToInt32(null) + N : 0;
        }

        static class P { public static object? Run() => U.Add<int, 5>(2); }
        """);

    [Fact]
    public Task EnumType() => Returns("Green Blue", """
        static class U
        {
            public static string From<T, T First>() where T : struct, Enum =>
                string.Join(" ", Enum.GetValues<T>().Where(v => Comparer<T>.Default.Compare(v, First) >= 0));
        }

        static class P { public static object? Run() => U.From<Color, Color.Green>(); }
        """);

    [Fact]
    public Task DelegateType() => Returns("3", """
        class Event<T, int Limit> where T : Delegate
        {
            private readonly List<T> _handlers = [];
            public void Add(T handler) { if (_handlers.Count < Limit) { _handlers.Add(handler); } }
            public int Count => _handlers.Count;
        }

        static class P
        {
            public static object? Run()
            {
                var e = new Event<Action, 3>();
                for (int i = 0; i < 5; i++)
                {
                    e.Add(() => { });
                }

                return e.Count;
            }
        }
        """);

    [Fact]
    public Task OnAnotherParameter() => Returns("a 5", """
        static class U
        {
            public static string Convert<TBase, TDerived, int N>(TDerived value) where TDerived : TBase
            {
                TBase converted = value;
                return $"{converted} {N}";
            }
        }

        static class P { public static object? Run() => U.Convert<object, string, 5>("a"); }
        """);

    [Fact]
    public Task TypeOfTheConstant() => Returns("10 7", """
        static class U
        {
            public static T AtMost<T, T Max>(T value) where T : IComparable<T> => value.CompareTo(Max) > 0 ? Max : value;
        }

        static class P { public static object? Run() => $"{U.AtMost<int, 10>(25)} {U.AtMost<int, 10>(7)}"; }
        """);

    [Fact]
    public Task Numbers() => Returns("0 1.5 100", """
        class Clamped<T, T Min, T Max>(T value) where T : INumber<T>
        {
            public T Value => T.Clamp(value, Min, Max);
        }

        static class P { public static object? Run() => FormattableString.Invariant($"{new Clamped<int, 0, 100>(-5).Value} {new Clamped<double, 0.0, 2.0>(1.5).Value} {new Clamped<int, 0, 100>(500).Value}"); }
        """);

    [Fact]
    public Task Operators() => Returns("32", """
        class Vector<T, int Size>(params T[] items) where T : IAdditionOperators<T, T, T>, IMultiplyOperators<T, T, T>, IAdditiveIdentity<T, T>
        {
            public T this[int i] => items[i];

            public T Dot(Vector<T, Size> other)
            {
                T sum = T.AdditiveIdentity;
                for (int i = 0; i < Size; i++)
                {
                    sum += this[i] * other[i];
                }

                return sum;
            }
        }

        static class P { public static object? Run() => new Vector<int, 3>(1, 2, 3).Dot(new Vector<int, 3>(4, 5, 6)); }
        """);

    [Fact]
    public Task SeveralClauses() => Returns("1 text 5", """
        class Table<TKey, TValue, int Size>
            where TKey : notnull, IComparable<TKey>
            where TValue : class
        {
            public string Show(TKey key, TValue value) => $"{key} {value} {Size}";
        }

        static class P { public static object? Run() => new Table<int, string, 5>().Show(1, "text"); }
        """);

    [Fact]
    public Task SameConstantInTheInterface() => Returns("9", """
        interface ISized<int Size> { int Length => Size; }
        class Block<int Size> : ISized<Size>;
        static class U { public static int Twice<T, int Size>(T item) where T : ISized<Size> => item.Length * 2 - Size; }

        static class P { public static object? Run() => U.Twice<Block<9>, 9>(new Block<9>()); }
        """);

    [Fact]
    public Task FixedConstantInTheInterface() => Returns("Green lim", """
        interface IHandles<Color Kind> { Color Handled => Kind; }
        interface INamed<string Name> { string Text => Name; }
        class Handler : IHandles<Color.Green>, INamed<"lim">;
        static class U
        {
            public static string Show<T>(T handler) where T : IHandles<Color.Green>, INamed<Limits.Name> => $"{handler.Handled} {handler.Text}";
        }

        static class P { public static object? Run() => U.Show(new Handler()); }
        """);

    [Fact]
    public Task CalculatedWithoutParameters() => Returns("128", """
        static class U { public static int Length<T>(T buffer) where T : Buffer<byte, 2 * Limits.Max> => buffer.Length; }

        static class P { public static object? Run() => U.Length(new Buffer<byte, 128>()); }
        """);

    [Fact]
    public Task StaticMembersOfTheInterface() => Returns("litres 3", """
        interface IUnit<int Digits>
        {
            static abstract string Name { get; }
            static virtual int Shown => Digits;
        }
        struct Litre : IUnit<3> { public static string Name => "litres"; }
        class Amount<TUnit, int Digits> where TUnit : IUnit<Digits>
        {
            public override string ToString() => $"{TUnit.Name} {TUnit.Shown}";
        }

        static class P { public static object? Run() => new Amount<Litre, 3>(); }
        """);

    [Fact]
    public Task PartialClass() => Returns("5", """
        partial class A<T, int N> where T : class;
        partial class A<T, int N> { public int P => N; }

        static class P { public static object? Run() => new A<string, 5>().P; }
        """);

    /// <summary>As a source generator that doesn't know constants writes it.</summary>
    [Fact]
    public Task PartialClassWithoutTheType() => Returns("5", """
        partial class A<T, int N>;
        partial class A<T, N> { public int P => N; }

        static class P { public static object? Run() => new A<string, 5>().P; }
        """);

    [Fact]
    public Task Override() => Returns("6", """
        abstract class A { public abstract int M<T, int N>(T x) where T : struct, IConvertible; }
        class B : A { public override int M<T, int N>(T x) => x.ToInt32(null) + N; }

        static class P { public static object? Run() => ((A)new B()).M<int, 5>(1); }
        """);

    [Fact]
    public Task OverrideWithClassAndDefault() => Returns("class 5 default 6", """
        abstract class A
        {
            public abstract string M<T, int N>(T? x) where T : class;
            public abstract string K<T, int N>(T? x);
        }
        class B : A
        {
            public override string M<T, int N>(T? x) where T : class => $"class {N}";
            public override string K<T, int N>(T? x) where T : default => $"default {N}";
        }

        static class P { public static object? Run() => $"{new B().M<string, 5>(null)} {new B().K<int, 6>(1)}"; }
        """);

    [Fact]
    public Task ImplementedInterface() => Returns("5 7", """
        interface I { int M<T, int N>() where T : new(); int K<T, int N>() where T : new(); }
        class A : I
        {
            public int M<T, int N>() where T : new() => N;
            int I.K<T, int N>() => new T() is null ? 0 : N;
        }

        static class P { public static object? Run() => $"{((I)new A()).M<object, 5>()} {((I)new A()).K<object, 7>()}"; }
        """);

    [Fact]
    public Task OfTheOuterClass() => Returns("text 5 6", """
        class Outer<T, int A> where T : class
        {
            public class Inner<U, int B> where U : T
            {
                public string Show(U item) => $"{item} {A} {B}";
            }
        }

        static class P { public static object? Run() => new Outer<object, 5>.Inner<string, 6>().Show("text"); }
        """);

    [Fact]
    public Task LocalFunction() => Returns("7", """
        static class P
        {
            public static object? Run()
            {
                return Add<int, 5>(2);

                static T Add<T, T N>(T x) where T : INumber<T> => x + N;
            }
        }
        """);

    [Fact]
    public Task DelegateDeclaration() => Returns("a5", """
        delegate string Show<T, int N>(T x) where T : class;

        static class P
        {
            public static object? Run()
            {
                Show<string, 5> show = x => x + 5;
                return show("a");
            }
        }
        """);

    [Fact]
    public Task Extensions() => Returns("3 1,2", """
        static class E
        {
            public static T Above<T, T Min>(this T x) where T : struct, INumber<T> => x < Min ? Min : x;

            extension<T>(IEnumerable<T> source) where T : notnull
            {
                public string First<int Count>() => string.Join(",", source.Take(Count));
            }
        }

        static class P { public static object? Run() => $"{1.Above<int, 3>()} {new[] { 1, 2, 3 }.First<int, 2>()}"; }
        """);

    [Fact]
    public Task RecordAndStruct() => Returns("Pair { First = 1 } 5 6", """
        record Pair<T, int N>(T First) where T : IEquatable<T> { public int Size() => N; }
        readonly struct Cell<T, int N> where T : unmanaged { public int P => N; }

        static class P { public static object? Run() => $"{new Pair<int, 5>(1)} {new Pair<int, 5>(1).Size()} {new Cell<int, 6>().P}"; }
        """);

    [Fact]
    public Task BaseClassWithConstraint() => Returns("5 a", """
        class Store<T, int Size> where T : class { public int Capacity => Size; }
        class Texts<TText, int Size> : Store<TText, Size> where TText : class, IEnumerable<char>
        {
            public string Show(TText text) => $"{Capacity} {string.Concat(text)}";
        }

        static class P { public static object? Run() => new Texts<string, 5>().Show("a"); }
        """);

    [Fact]
    public Task ExplicitlyStruct() => Returns("5", """
        class A<int N> where N : struct { public int P => N; }

        static class P { public static object? Run() => new A<5>().P; }
        """);

    [Fact]
    public Task PatternsAndCalculations() => Returns("last more 3", """
        class Page<T, int Number, int Count> where T : class
        {
            public string Show(int page) => page switch { Count => "last", > Number => "more", _ => "?" };
            public Page<T, Number + 1, Count> Next() => new();
            public int P => Number;
        }

        static class P { public static object? Run() => $"{new Page<string, 1, 5>().Show(5)} {new Page<string, 1, 5>().Show(3)} {new Page<string, 1, 5>().Next().Next().P}"; }
        """);

    [Fact]
    public Task AsyncAndIterator() => Returns("0 5 10 3", """
        static class U
        {
            public static IEnumerable<T> Steps<T, T Step>(int count) where T : INumber<T>
            {
                for (T x = T.Zero; count-- > 0; x += Step)
                {
                    yield return x;
                }
            }

            public static async Task<int> Later<T, int N>() where T : new()
            {
                await Task.Yield();
                return new T() is null ? 0 : N;
            }
        }

        static class P { public static async Task<object?> Run() => $"{string.Join(" ", U.Steps<int, 5>(3))} {await U.Later<object, 3>()}"; }
        """);
}

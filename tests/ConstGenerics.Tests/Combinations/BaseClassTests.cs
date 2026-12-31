using System.Threading.Tasks;
using Xunit;

namespace ConstGenerics.Tests.Combinations;

/// <summary>Calculated constants in base classes, interfaces and structs in fields: <c>class Longer&lt;int N> : Row&lt;N + 1></c>.</summary>
public sealed class BaseClassTests : CombinationTests
{
    [Fact]
    public Task RefStructWithTheSameCalculation() => Returns("6 6", """
        struct Cells<int N> { public int First; public int Length => N; }
        ref struct Reader<int N>
        {
            private Cells<N + 1> _cells;
            public int Read()
            {
                Cells<N + 1> other = _cells;
                return other.Length;
            }

            public Cells<N + 1> Cells => _cells;
        }

        static class P { public static object? Run() => $"{new Reader<5>().Read()} {new Reader<5>().Cells.Length}"; }
        """);

    [Fact]
    public Task BaseClass() => Returns("row 6, longer 5, True", """
        class Row<int N> { public virtual string Show() => $"row {N}"; }
        class Longer<int N> : Row<N + 1> { public override string Show() => $"{base.Show()}, longer {N}"; }

        static class P
        {
            public static object? Run()
            {
                Row<6> row = new Longer<5>();
                return $"{row.Show()}, {row is Longer<5>}";
            }
        }
        """);

    [Fact]
    public Task BaseClassOnlyKnownWhenItRuns() => Returns("row 6 longer 5, row 9 longer 8, True, False", """
        class Row<int N> { public virtual string Show() => $"row {N}"; }
        class Longer<int N> : Row<N + 1> { public override string Show() => $"{base.Show()} longer {N}"; }
        class User<int M>
        {
            public Row<M + 1> Make() => new Longer<M>();
            public bool Is(object row) => row is Longer<M>;
        }

        static class P
        {
            public static object? Run() =>
                $"{new User<5>().Make().Show()}, {new User<8>().Make().Show()}, {new User<5>().Is(new User<5>().Make())}, {new User<5>().Is(new User<8>().Make())}";
        }
        """);

    [Fact]
    public Task Interfaces() => Returns("6 10 6", """
        interface ISize<int N> { int Size => N; }
        interface IBoth<int N> : ISize<N + 1>, ISize<N * 2>;
        class Both<int N> : IBoth<N>
        {
            public int Read() => ((ISize<N + 1>)this).Size;
        }

        static class P
        {
            public static object? Run()
            {
                var both = new Both<5>();
                return $"{((ISize<6>)both).Size} {((ISize<10>)both).Size} {both.Read()}";
            }
        }
        """);

    [Fact]
    public Task StructInField() => Returns("7 6 24", """
        struct Cells<int N>
        {
            public int First;
            public int Length => N;
        }
        class Holder<int N>
        {
            public Cells<N + 1> Cells;
            public Cells<N * 2> More { get; set; }
            private static Cells<N - 1> s_shared;
            public Holder() { Cells.First = 7; s_shared.First = 24; }
            public string Show() => $"{Cells.First} {Cells.Length} {s_shared.First}";
        }

        static class P { public static object? Run() => new Holder<5>().Show(); }
        """);

    [Fact]
    public Task StructInStruct() => Returns("10 5 22 True", """
        struct Cells<int N>
        {
            public int First;
            public int Length => N;
        }
        struct Outer<int N>
        {
            public Cells<N * 2> Cells;
            public (Cells<N + 1> Left, int Right) Pair;
            public Cells<N + 6>? Maybe;
            public string Show()
            {
                Cells.First = N;
                Maybe = new Cells<N + 6>();
                return $"{Cells.Length} {Cells.First} {Maybe.Value.Length * 2} {Pair.Left.Length == N + 1}";
            }
        }

        static class P { public static object? Run() => new Outer<5>().Show(); }
        """);

    [Fact]
    public Task CapturedStruct() => Returns("6", """
        struct Cells<int N> { public int Length => N; }
        class Holder<int N>(Cells<N + 1> cells) { public int Length => cells.Length; }

        static class P { public static object? Run() => new Holder<5>(new Cells<6>()).Length; }
        """);

    [Fact]
    public Task Text() => Returns("my cat!my dog!", """
        class Tag<string S> { public string Text => S; }
        class Named<string S> : Tag<"my " + S + "!"> { }
        class User<string S> { public Tag<"my " + S + "!"> Make() => new Named<S>(); }

        static class P { public static object? Run() => new Named<"cat">().Text + new User<"dog">().Make().Text; }
        """);

    [Fact]
    public Task Conditional() => Returns("10 5 10 big small big", """
        class Row<int N> { public int Length => N; }
        class Tag<string S> { public string Text => S; }
        class Clamp<int N> : Row<(N > 10 ? 10 : N)> { }
        class Size<int N> : Tag<(N > 10 ? "big" : "small")> { }
        class User<int M>
        {
            public Row<(M > 10 ? 10 : M)> Clamp() => new Clamp<M>();
            public Tag<(M > 10 ? "big" : "small")> Size() => new Size<M>();
        }

        static class P
        {
            public static object? Run() =>
                $"{new Clamp<50>().Length} {new Clamp<5>().Length} {new User<70>().Clamp().Length} {new Size<50>().Text} {new Size<5>().Text} {new User<50>().Size().Text}";
        }
        """);

    [Fact]
    public Task Conditions() => Returns("True False False", """
        class Flag<bool V> { public bool Value => V; }
        class Both<int N, bool On> : Flag<(On && !(N > 10 ? N > 20 : false))> { }
        class User<int M> { public Flag<(true && !(M > 10 ? M > 20 : false))> Make() => new Both<M, true>(); }

        static class P { public static object? Run() => $"{new Both<5, true>().Value} {new Both<50, true>().Value} {new User<50>().Make().Value}"; }
        """);

    [Fact]
    public Task Enums() => Returns("Green Blue Green", """
        enum Color { Red, Green, Blue }
        class Paint<Color C> { public Color Value => C; }
        class Next<Color C> : Paint<C + 1> { }
        class User<Color C> { public Paint<C + 1> Make() => new Next<C>(); }

        static class P { public static object? Run() => $"{new Next<Color.Red>().Value} {new Next<Color.Green>().Value} {new User<Color.Red>().Make().Value}"; }
        """);

    [Fact]
    public Task OtherTypes() => Returns("10000000000 0.75 2.0 44 b", """
        class Long<long N> { public long Value => N; }
        class LongTwice<long N> : Long<N * 2> { }
        class Double<double N> { public double Value => N; }
        class Half<double N> : Double<N / 2> { }
        class Decimal<decimal N> { public decimal Value => N; }
        class More<decimal N> : Decimal<N + 0.5m> { }
        class Byte<byte N> { public byte Value => N; }
        class Rest<int N> : Byte<(byte)(N % 256)> { }
        class Char<char C> { public char Value => C; }
        class NextChar<char C> : Char<(char)(C + 1)> { }

        static class P
        {
            public static object? Run() => FormattableString.Invariant(
                $"{new LongTwice<5000000000>().Value} {new Half<1.5>().Value} {new More<1.5m>().Value} {new Rest<300>().Value} {new NextChar<'a'>().Value}");
        }
        """);

    [Fact]
    public Task ConstantsOfOtherParameters() => Returns("x null 0 6 6", """
        class Box<T, T V> { public T Value => V; }
        class Same<T, T V> : Box<T, V> { }
        class Boxed<int N> : Box<object, N + 1> { }
        class Maybe<int N> : Box<int?, N + 1> { }

        static class P
        {
            public static object? Run() =>
                $"{new Same<string, "x">().Value} {new Same<string?, null>().Value ?? "null"} {new Same<int, default>().Value} {new Boxed<5>().Value} {new Maybe<5>().Value}";
        }
        """);

    [Fact]
    public Task SeveralConstants() => Returns("7 -1 9", """
        class Row<int N> { public int Length => N; }
        interface ISize<int N> { int Size => N; }
        class Table<int Rows, int Columns> : Row<Rows * Columns + 1>, ISize<Rows - Columns> { }
        class User<int M> { public Row<M * 4 + 1> Make() => new Table<M, 4>(); }

        static class P { public static object? Run() => $"{new Table<2, 3>().Length} {((ISize<-1>)new Table<2, 3>()).Size} {new User<2>().Make().Length}"; }
        """);

    [Fact]
    public Task Chain() => Returns("11 6 11", """
        class Row<int N> { public int Length => N; }
        class Longer<int N> : Row<N + 1> { }
        class Twice<int N> : Longer<N * 2> { }
        class Again<int N> : Twice<N> { }
        class Six : Longer<5> { }
        class User<int M> { public int Read() => new Again<M>().Length; }

        static class P { public static object? Run() => $"{new Twice<5>().Length} {new Six().Length} {new User<5>().Read()}"; }
        """);

    [Fact]
    public Task WithTypeParameters() => Returns("List`1 6", """
        class Base<T, int N> { public string Show() => $"{typeof(T).Name} {N}"; }
        class Derived<T, int N> : Base<List<T>, N + 1> { }

        static class P { public static object? Run() => new Derived<string, 5>().Show(); }
        """);

    [Fact]
    public Task InItsOwnInterface() => Returns("True 1", """
        interface ISame<T> { bool Same(T other); }
        class Row<int N> { public int Length => N; }
        class Me<int N> : Row<N + 1>, ISame<Me<N>>, IComparable<Me<N>>
        {
            public bool Same(Me<N> other) => other.Length == Length;
            public int CompareTo(Me<N>? other) => 1;
        }

        static class P { public static object? Run() => $"{new Me<5>().Same(new Me<5>())} {new Me<5>().CompareTo(null)}"; }
        """);

    [Fact]
    public Task InEachOther() => Returns("6 7 True True", """
        interface IFor<T> { }
        class Row<int N> { public int Length => N; }
        class First<int N> : Row<N + 1>, IFor<Second<N>> { }
        class Second<int N> : Row<N + 2>, IFor<First<N>> { }

        static class P
        {
            public static object? Run() =>
                $"{new First<5>().Length} {new Second<5>().Length} {(object)new First<5>() is IFor<Second<5>>} {(object)new Second<5>() is IFor<First<5>>}";
        }
        """);

    [Fact]
    public Task SameNameWithMoreParameters() => Returns("6 4", """
        class Row<int N> { public int Length => N; }
        class Longer<int N> : Row<N + 1> { }
        class Longer<int N, int M> : Row<N - M> { }

        static class P { public static object? Run() => $"{new Longer<5>().Length} {new Longer<5, 1>().Length}"; }
        """);

    [Fact]
    public Task Nested() => Returns("6 6 11 String 6", """
        class Row<int N> { public int Length => N; }
        class Table<int N>
        {
            public class Header : Row<N + 1> { }
            public class Header<T> : Header { public string Show() => $"{typeof(T).Name} {Length}"; }
            public class Wide<int M> : Row<N + M> { }
            public int Read() => new Header().Length;
        }

        static class P { public static object? Run() => $"{new Table<5>.Header().Length} {new Table<5>().Read()} {new Table<5>.Wide<6>().Length} {new Table<5>.Header<string>().Show()}"; }
        """);

    [Fact]
    public Task NestedInOne() => Returns("6 String 5 6", """
        class Row<int N> { public int Length => N; }
        class Table<int N> : Row<N + 1>
        {
            public class Cell { public int Read() => new Table<N>().Length; }
            public class Cell<T> { public string Read() => $"{typeof(T).Name} {N} {new Table<N>().Length}"; }
        }

        static class P { public static object? Run() => $"{new Table<5>.Cell().Read()} {new Table<5>.Cell<string>().Read()}"; }
        """);

    [Fact]
    public Task Records() => Returns("Longer { Size = 6, Name = a } True False b 6", """
        record Row<int N> { public int Size => N; }
        record Longer<int N>(string Name) : Row<N + 1>;

        static class P
        {
            public static object? Run()
            {
                var one = new Longer<5>("a");
                Row<6> other = one with { Name = "b" };
                return $"{one} {one == new Longer<5>("a")} {one == other} {((Longer<5>)other).Name} {other.Size}";
            }
        }
        """);

    [Fact]
    public Task Members() => Returns("6 6 6 6 6", """
        class Row<int N> { public int Length => N; }
        class Longer<int N> : Row<N + 1>
        {
            public Row<N + 1> Next { get; set; } = new Row<N + 1>();
            public Row<N + 1> Make() => new();
            public Row<N + 1>[] Many = [new Row<N + 1>()];
            public event Action<Row<N + 1>>? Changed;
            public Longer<N> Me => this;
            public int Read(Row<N + 1> row, Func<Row<N + 1>, int> read)
            {
                Changed?.Invoke(row);
                return read(row);
            }
        }

        static class P
        {
            public static object? Run()
            {
                var row = new Longer<5>();
                row.Changed += other => { };
                return $"{row.Next.Length} {row.Make().Length} {row.Many[0].Length} {row.Me.Length} {row.Read(new Row<6>(), r => r.Length)}";
            }
        }
        """);

    [Fact]
    public Task Overrides() => Returns("base 6, derived 6 5, derived 6 5", """
        class Row<int N> { public int Length => N; }
        abstract class Shape<int N>
        {
            public abstract string Draw(Row<N + 1> row);
            public virtual Row<N + 1> Make() => new();
        }
        class Square<int N> : Shape<N>, ISize<N + 1>
        {
            public override string Draw(Row<N + 1> row) => $"derived {row.Length} {N}";
            public override Row<N + 1> Make() => new Row<N + 1>();
        }
        interface ISize<int N> { }

        static class P
        {
            public static object? Run()
            {
                Shape<5> shape = new Square<5>();
                return $"base {shape.Make().Length}, {shape.Draw(new Row<6>())}, {new Square<5>().Draw(shape.Make())}";
            }
        }
        """);

    [Fact]
    public Task ImplementsWithStruct() => Returns("6 6 12", """
        struct Cells<int N> { public int Length => N; }
        interface IMake<int N>
        {
            Cells<N + 1> Make();
            int Read(Cells<N + 1> cells);
        }
        interface ISize<int N> { }
        class Maker<int N> : IMake<N>, ISize<N + 1>
        {
            public Cells<N + 1> Make() => new();
            public int Read(Cells<N + 1> cells) => cells.Length;
        }
        class Twice<int N> : IMake<N>, ISize<N + 1>
        {
            Cells<N + 1> IMake<N>.Make() => new();
            int IMake<N>.Read(Cells<N + 1> cells) => cells.Length * 2;
        }

        static class P
        {
            public static object? Run()
            {
                IMake<5> maker = new Maker<5>();
                return $"{maker.Make().Length} {maker.Read(new Cells<6>())} {((IMake<5>)new Twice<5>()).Read(maker.Make())}";
            }
        }
        """);

    [Fact]
    public Task KnownImplementsUnknown() => Returns("6 6", """
        class Row<int N> { public int Length => N; }
        class Longer<int N> : Row<N + 1> { }
        interface IMake<int N> { Longer<N> Make(); }
        class Five : IMake<5> { public Longer<5> Make() => new(); }
        class Any<int N> : IMake<N> { public Longer<N> Make() => new(); }

        static class P { public static object? Run() => $"{((IMake<5>)new Five()).Make().Length} {((IMake<5>)new Any<5>()).Make().Length}"; }
        """);

    [Fact]
    public Task AsyncLambdasAndIterators() => Returns("6 6 6 6", """
        class Row<int N> { public int Length => N; }
        class Longer<int N> : Row<N + 1>
        {
            public async Task<int> Wait()
            {
                await Task.Yield();
                return new Row<N + 1>().Length;
            }

            public IEnumerable<Row<N + 1>> All()
            {
                yield return this;
                yield return new Longer<N>();
            }
        }
        class User<int M>
        {
            public async Task<string> Run()
            {
                var row = new Longer<M>();
                Func<Row<M + 1>> make = () => row;
                int Local(Longer<M> other) => other.Length;
                await Task.Yield();
                return $"{await row.Wait()} {make().Length} {Local(row)} {row.All().Last().Length}";
            }
        }

        static class P { public static async Task<object?> Run() => await new User<5>().Run(); }
        """);

    [Fact]
    public Task Collections() => Returns("6 True 6 1", """
        class Row<int N> { public int Length => N; }
        class Longer<int N> : Row<N + 1> { }
        class Rows<int N> : List<Row<N + 1>> { }
        class User<int M>
        {
            public string Run()
            {
                List<Longer<M>> list = [new Longer<M>()];
                Longer<M>[] array = [.. list];
                var byRow = new Dictionary<Longer<M>, int> { [array[0]] = 1 };
                return $"{list[0].Length} {array[0] is Row<M + 1>} {new Rows<M> { array[0] }[0].Length} {byRow[array[0]]}";
            }
        }

        static class P { public static object? Run() => new User<5>().Run(); }
        """);

    [Fact]
    public Task Static() => Returns("3 0 6", """
        class Row<int N> { public int Length => N; }
        class Counter<int N> : Row<N + 1>
        {
            public static int Count;
            public static readonly Counter<N> Shared = new();
            public Counter() => Count++;
        }
        class User<int M> { public int Read() { _ = new Counter<M>(); return Counter<M>.Count; } }

        static class P
        {
            public static object? Run()
            {
                _ = new Counter<5>();
                return $"{new User<5>().Read()} {Counter<6>.Count - 1} {Counter<5>.Shared.Length}";
            }
        }
        """);

    [Fact]
    public Task Recursion() => Returns("5321 6 ababab*", """
        class Row<int N> { public int Length => N; }
        class Tag<string S> { public string Text => S; }
        class Star<string S> : Tag<S + "*"> { }
        class Node<int N> : Row<N + 1>
        {
            public int Sum()
            {
                if (N > 0)
                {
                    return Length + new Node<(N > 0 ? N - 1 : 0)>().Sum();
                }

                return Length;
            }
        }
        static class Repeat
        {
            public static string Join<int N>()
            {
                if (N > 0)
                {
                    return $"{new Node<N>().Length}{Join<(N > 1 ? N - 2 : 0)>()}";
                }

                return "1";
            }

            public static string Of<int N, string S>()
            {
                if (N > 0)
                {
                    return Of<(N > 0 ? N - 1 : 0), (N > 0 ? S + "ab" : S)>();
                }

                return new Star<S>().Text;
            }
        }

        static class P { public static object? Run() => $"{Repeat.Join<4>().Replace("1", "")}{new Node<2>().Sum() - 4}1 {new Node<2>().Sum()} {Repeat.Of<3, "">()}"; }
        """);

    [Fact]
    public Task Delegates() => Returns("6 6", """
        class Row<int N> { public int Length => N; }
        class Longer<int N> : Row<N + 1> { }
        delegate Row<N + 1> Make<int N>();
        delegate int Read<T, int N>(T row) where T : Row<N + 1>;

        static class P
        {
            public static object? Run()
            {
                Make<5> make = () => new Longer<5>();
                Read<Longer<5>, 5> read = row => row.Length;
                return $"{make().Length} {read(new Longer<5>())}";
            }
        }
        """);

    [Fact]
    public Task Names() => Returns("Longer`1 Longer`1 Longer<5>", """
        class Row<int N> { }
        class Longer<int N> : Row<N + 1> { }

        static class P { public static object? Run() => $"{typeof(Longer<>).Name} {typeof(Longer<5>).Name} {nameof(Longer<>)}<5>"; }
        """);

    [Fact]
    public Task InAttribute() => Returns("Longer`1 6", """
        class Row<int N> { public int Length => N; }
        class Longer<int N> : Row<N + 1> { }
        class ForAttribute(Type type) : Attribute { public Type Type => type; }
        [For(typeof(Longer<5>))]
        class User { }

        static class P
        {
            public static object? Run()
            {
                Type type = typeof(User).GetCustomAttributes(false).OfType<ForAttribute>().Single().Type;
                return $"{type.Name} {((Row<6>)Activator.CreateInstance(type)!).Length}";
            }
        }
        """);

    [Fact]
    public Task FileLocal() => Returns("6", """
        class Row<int N> { public int Length => N; }
        file class Longer<int N> : Row<N + 1> { }

        static class P { public static object? Run() => new Longer<5>().Length; }
        """);

    [Fact]
    public Task RefStruct() => Returns("6 5", """
        struct Cells<int N> { public int Length => N; }
        ref struct View<int N>
        {
            public Cells<N + 1> Cells;
            public int Length => Cells.Length;
            public int Own => N;
        }

        static class P
        {
            public static object? Run()
            {
                var view = new View<5>();
                return $"{view.Length} {view.Own}";
            }
        }
        """);
}

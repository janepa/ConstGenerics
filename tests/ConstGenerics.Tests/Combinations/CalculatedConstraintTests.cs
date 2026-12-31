using System.Threading.Tasks;
using Xunit;

namespace ConstGenerics.Tests.Combinations;

/// <summary>Calculated constants in constraints: <c>where T : Row&lt;N + 1></c>.</summary>
public sealed class CalculatedConstraintTests : CombinationTests
{
    [Fact]
    public Task OnType() => Returns("6 6", """
        class Row<int N> { public int Length => N; }
        class Longer<int N> : Row<N + 1> { }
        class Reader<T, int N> where T : Row<N + 1> { public int Read(T row) => row.Length; }

        static class P { public static object? Run() => $"{new Reader<Row<6>, 5>().Read(new())} {new Reader<Longer<5>, 5>().Read(new())}"; }
        """);

    [Fact]
    public Task PassedOn() => Returns("6 5 6", """
        class Row<int N> { public int Length => N; }
        class Other<T, int M> where T : Row<M> { public string Read(T row) => $"{row.Length}"; }
        class Reader<T, int N> where T : Row<N + 1>
        {
            private readonly Other<T, N + 1> _other = new();
            public string Read(T row)
            {
                Other<T, N + 1> other = new();
                return $"{_other.Read(row)} {N} {other.Read(row)}";
            }
        }

        static class P { public static object? Run() => new Reader<Row<6>, 5>().Read(new()); }
        """);

    [Fact]
    public Task OnlyKnownWhenItRuns() => Returns("6 9", """
        class Row<int N> { public int Length => N; }
        class Longer<int N> : Row<N + 1> { }
        class Reader<T, int N> where T : Row<N + 1> { public int Read(T row) => row.Length; }
        class User<int M>
        {
            public int One() => new Reader<Longer<M>, M>().Read(new());
            public static int Two<int K>() => new Reader<Longer<K>, K>().Read(new());
        }

        static class P { public static object? Run() => $"{new User<5>().One()} {User<5>.Two<8>()}"; }
        """);

    [Fact]
    public Task OnMethod() => Returns("6 6 7", """
        class Row<int N> { public int Length => N; }
        class Longer<int N> : Row<N + 1> { }
        class Reader<int K>
        {
            public static int Read<T, int N>(T row) where T : Row<N + 1> => row.Length;
            public int ReadOther<T, int N>(T row) where T : Row<N + K> => row.Length;
        }

        static class P
        {
            public static object? Run() => $"{Reader<1>.Read<Row<6>, 5>(new())} {Reader<1>.Read<Longer<5>, 5>(new())} {new Reader<2>().ReadOther<Row<7>, 5>(new())}";
        }
        """);

    [Fact]
    public Task OnMethodOnlyKnownWhenItRuns() => Returns("6 6 9 6", """
        class Row<int N> { public int Length => N; }
        class Longer<int N> : Row<N + 1> { }
        static class Reader { public static int Read<T, int N>(T row) where T : Row<N + 1> => row.Length; }
        class User<int M>
        {
            public int One() => Reader.Read<Longer<M>, M>(new());
            public int Two() => Reader.Read<Row<M + 1>, M>(new());
            public static int Three<int K>()
            {
                Func<Longer<K>, int> read = Reader.Read<Longer<K>, K>;
                return read(new());
            }
            public int Four()
            {
                Func<int> read = () => Reader.Read<Longer<M>, M>(new());
                return read();
            }
        }

        static class P { public static object? Run() => $"{new User<5>().One()} {new User<5>().Two()} {User<5>.Three<8>()} {new User<5>().Four()}"; }
        """);

    [Fact]
    public Task OnMethodWithMore() => Returns("6 7 6 6 6", """
        class Row<int N> { public int Length => N; }
        static class Reader
        {
            public static int Lambda<T, int N>(T row) where T : Row<N + 1>
            {
                Func<int> read = () => row.Length;
                return read();
            }

            public static int Other<T, int N>(T row) where T : Row<N + 1>
            {
                Row<N + 2> other = new();
                Func<int> read = () => other.Length + row.Length;
                return read() - row.Length;
            }

            public static async Task<int> Wait<T, int N>(T row) where T : Row<N + 1>
            {
                await Task.Yield();
                return row.Length;
            }

            public static IEnumerable<int> All<T, int N>(T row) where T : Row<N + 1>
            {
                yield return row.Length;
            }

            public static int Recursive<T, int N>(T row, int depth) where T : Row<N + 1> => depth == 0 ? row.Length : Recursive<T, N>(row, depth - 1);
        }

        static class P
        {
            public static async Task<object?> Run() =>
                $"{Reader.Lambda<Row<6>, 5>(new())} {Reader.Other<Row<6>, 5>(new())} {await Reader.Wait<Row<6>, 5>(new())} {Reader.All<Row<6>, 5>(new()).Single()} {Reader.Recursive<Row<6>, 5>(new(), 3)}";
        }
        """);

    [Fact]
    public Task OnLocalFunction() => Returns("6 6", """
        class Row<int N> { public int Length => N; }
        class User<int M>
        {
            public int Read<int N>()
            {
                return Local(new Row<N + 1>());
                int Local<T>(T row) where T : Row<N + 1> => row.Length;
            }

            public int ReadOwn()
            {
                return Local<Row<6>, 5>(new());
                static int Local<T, int K>(T row) where T : Row<K + 1> => row.Length;
            }
        }

        static class P { public static object? Run() => $"{new User<1>().Read<5>()} {new User<1>().ReadOwn()}"; }
        """);

    [Fact]
    public Task Overridden() => Returns("6, 16 26 36", """
        class Row<int N> { public int Length => N; }
        interface IReader { int Read<T, int N>(T row) where T : Row<N + 1>; }
        abstract class Reader { public abstract int Read<T, int N>(T row) where T : Row<N + 1>; }
        class Ten : Reader, IReader { public override int Read<T, int K>(T row) => row.Length + 10; }
        class Twenty : Ten { public override int Read<T, int N>(T row) => row.Length + 20; }
        class Thirty : IReader { int IReader.Read<T, int M>(T row) => row.Length + 30; }

        static class P
        {
            public static object? Run()
            {
                IReader[] readers = [new Ten(), new Twenty(), new Thirty()];
                return $"6, {string.Join(" ", readers.Select(reader => reader.Read<Row<6>, 5>(new())))}";
            }
        }
        """);

    [Fact]
    public Task ImplementedInAnotherOrder() => Returns("6 7", """
        class Row<int N> { public int Length => N; }
        interface ISize<int N> { int Size => N; }
        class Both : Row<6>, ISize<7> { }
        interface IReader { string Read<T, U, int N>(T row, U other) where T : Row<N + 1> where U : ISize<N + 2>, ISize<N * 2>; }
        class Reader : IReader { public string Read<T, U, int N>(T row, U other) where T : Row<N + 1> where U : ISize<N * 2>, ISize<N + 2> => $"{row.Length} {((ISize<N + 2>)other).Size}"; }
        class Sizes : ISize<7>, ISize<10> { }

        static class P { public static object? Run() => ((IReader)new Reader()).Read<Both, Sizes, 5>(new(), new()); }
        """);

    [Fact]
    public Task WithParameterOfInterface() => Returns("7", """
        class Row<int N> { public int Length => N; }
        interface IReader<int K> { int Read<int N>(Row<N + K> row); }
        class Two : IReader<2> { public int Read<int N>(Row<N + 2> row) => row.Length; }

        static class P { public static object? Run() => ((IReader<2>)new Two()).Read<5>(new()); }
        """);

    [Fact]
    public Task WithConstantOfInterface() => Returns("7 12", """
        class Row<int N> { public int Length => N; }
        interface IReader<int K> { int Read<T, int N>(T row) where T : Row<N + K>; }
        class Two : IReader<2> { public int Read<T, int N>(T row) where T : Row<N + 2> => row.Length; }
        abstract class Base<int K> { public abstract int Read<T, int N>(T row) where T : Row<N * K + 1>; }
        class Seven : Base<2> { public override int Read<T, int N>(T row) => row.Length + 1; }

        static class P { public static object? Run() => $"{((IReader<2>)new Two()).Read<Row<7>, 5>(new())} {((Base<2>)new Seven()).Read<Row<11>, 5>(new())}"; }
        """);

    [Fact]
    public Task ExtensionMembers() => Returns("6 6 6", """
        class Row<int N> { public int Length => N; }
        class Longer<int N> : Row<N + 1> { }
        static class Extensions
        {
            public static int Read<T, int N>(this T row, Longer<N> other) where T : Row<N + 1> => row.Length;

            extension<int N>(Longer<N> row)
            {
                public int Count => ((Row<N + 1>)row).Length;
                public int ReadIt<T>(T other) where T : Row<N + 1> => other.Length;
            }
        }

        static class P { public static object? Run() => $"{new Row<6>().Read<Row<6>, 5>(new())} {new Longer<5>().Count} {new Longer<5>().ReadIt(new Row<6>())}"; }
        """);

    [Fact]
    public Task WithInterfacesAndNew() => Returns("6 abc", """
        interface IShape<T> { T Get(); }
        class Row<int N> { public int Length => N; }
        class Tag<string S> : IShape<string> { public string Get() => S; }
        class Reader<T, int N> where T : Row<N + 1>, new() { public int Read() => new T().Length; }
        class Tags<T, string S> where T : Tag<S + "c">, IShape<string>, new() { public string Read() => new T().Get(); }

        static class P { public static object? Run() => $"{new Reader<Row<6>, 5>().Read()} {new Tags<Tag<"abc">, "ab">().Read()}"; }
        """);

    [Fact]
    public Task InLambdaAndLocalFunction() => Returns("5 5 6 7", """
        class Row<int N, long M> { public int Length => N; }
        class Longer<int N> : Row<N + 1, 5> { }
        static class Reader
        {
            public static int Read<T, int N>(T row) where T : Row<(N > 4 ? 5 : N), N + 1L> => row.Length;
            public static int ReadLonger<T, int N>(T row) where T : Longer<N ^ 1> => row.Length;
        }
        class User<int K>
        {
            public int Local()
            {
                return Local(1);
                int Local(int one) => Reader.Read<Row<((K / 2) > 4 ? 5 : (K / 2)), (K / 2) + 1L>, K / 2>(new()) * one;
            }

            public int Lambda()
            {
                int one = 1;
                Func<int, int> outer = x =>
                {
                    Func<int, int> inner = y => Reader.Read<Row<((K / 2) > 4 ? 5 : (K / 2)), (K / 2) + 1L>, K / 2>(new()) * one * x;
                    return inner(1);
                };
                return outer(1);
            }

            public int Type()
            {
                int one = 1;
                Func<int> read = () => new Longer<K / 2>().Length * one;
                return read();
            }

            public int Both()
            {
                Func<int, int> read = one => Reader.ReadLonger<Longer<(K / 2) ^ 1>, K / 2>(new()) * one;
                return read(1);
            }
        }

        static class P { public static object? Run() => $"{new User<11>().Local()} {new User<12>().Lambda()} {new User<10>().Type()} {new User<15>().Both()}"; }
        """);

    [Fact]
    public Task WithConstantAfterIt() => Returns("6 1.50 7 x", """
        class Row<int N> { public int Length => N; }
        static class Reader
        {
            public static string Read<T, int N, decimal D>(T row) where T : Row<N + 1> => $"{row.Length} {D.ToString(CultureInfo.InvariantCulture)}";
            public static string ReadText<T, int N, string S>(T row) where T : Row<N + 1> => $"{row.Length} {S}";
        }
        class User<int K> { public string Go() => $"{Reader.Read<Row<K + 1>, K, 1.50m>(new())} {Reader.ReadText<Row<K + 2>, K + 1, "x">(new())}"; }

        static class P { public static object? Run() => new User<5>().Go(); }
        """);

    [Fact]
    public Task Struct() => Returns("6", """
        interface ISize<int N> { int Size => N; }
        struct Cells : ISize<6> { }
        class Reader<T, int N> where T : struct, ISize<N + 1> { public int Read(T cells) => ((ISize<N + 1>)cells).Size; }

        static class P { public static object? Run() => new Reader<Cells, 5>().Read(default); }
        """);
}

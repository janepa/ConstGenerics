using System.Threading.Tasks;
using Xunit;

namespace ConstGenerics.Tests.Combinations;

/// <summary>
/// Lambdas and local functions that use <c>this</c>, parameters and variables, in methods with calculated constants. The code
/// of those is compiled in another method (<c>HiddenMethod</c>).
/// </summary>
public sealed class CaptureTests : CombinationTests
{
    [Fact]
    public Task This() => Returns("3", """
        class Row<int N>
        {
            public int X = 1;
            public Row<N + 1> Longer() => Row<N + 1>.Make(i => i + X);
            public static Row<N> Make(Func<int, int> f) => new() { X = f(2) };
        }

        static class P { public static object? Run() => new Row<3>().Longer().X; }
        """);

    [Fact]
    public Task ThisAndParameter() => Returns("4", """
        class Row<int N>
        {
            public int X = 1;
            public Row<N + M> Join<int M>(Row<M> other) => Row<N + M>.Make(i => i + X + other.X);
            public static Row<N> Make(Func<int, int> f) => new() { X = f(2) };
        }

        static class P { public static object? Run() => new Row<3>().Join(new Row<4>()).X; }
        """);

    [Fact]
    public Task ThisAndConstants() => Returns("10", """
        class Row<int N>
        {
            public int X = 1;
            public Row<N + M> Join<int M>(Row<M> other) => Row<N + M>.Make(i => i + X + N + M);
            public static Row<N> Make(Func<int, int> f) => new() { X = f(2) };
        }

        static class P { public static object? Run() => new Row<3>().Join(new Row<4>()).X; }
        """);

    [Fact]
    public Task LocalFunction() => Returns("5", """
        class Row<int N>
        {
            public int X = 1;

            public Buffer<int, N + 1> Longer(int count)
            {
                return new() { Data = new int[Length()] };

                int Length() => X + count;
            }
        }

        static class P { public static object? Run() => new Row<3>().Longer(4).Data.Length; }
        """);

    [Fact]
    public Task LocalFunctionInALambda() => Returns("9", """
        class Row<int N>
        {
            public int X = 1;

            public int Longer(int count)
            {
                Func<int, int> f = i =>
                {
                    return Add(i) + count;

                    int Add(int k) => k + X + N;
                };
                return f(1) + new Buffer<int, N - 2>().Length;
            }
        }

        static class P { public static object? Run() => new Row<3>().Longer(3); }
        """);

    [Fact]
    public Task LambdaInALambda() => Returns("6", """
        class Row<int N>
        {
            public int X = 1;

            public int Longer(int count)
            {
                Func<int, int> f = i =>
                {
                    Func<int> g = () => X + X + count;
                    return i + g();
                };
                return f(1) + new Buffer<int, N - 2>().Length;
            }
        }

        static class P { public static object? Run() => new Row<3>().Longer(2); }
        """);

    [Fact]
    public Task Async() => Returns("7", """
        class Row<int N>
        {
            public int X = 1;

            public async Task<Buffer<int, N + 1>> Longer(int count)
            {
                await Task.Yield();
                Func<int> f = () => X + count;
                return new() { Data = new int[f()] };
            }
        }

        static class P { public static async Task<object?> Run() => (await new Row<3>().Longer(6)).Data.Length; }
        """);

    [Fact]
    public Task Iterator() => Returns("1 2", """
        class Row<int N>
        {
            public int X = 1;

            public IEnumerable<Buffer<int, N + 1>> Longer()
            {
                Func<int, int> f = i => X + i;
                yield return new() { Data = new int[f(0)] };
                yield return new() { Data = new int[f(1)] };
            }
        }

        static class P { public static object? Run() => string.Join(" ", new Row<3>().Longer().Select(b => b.Data.Length)); }
        """);

    [Fact]
    public Task Query() => Returns("2 4", """
        class Row<int N>
        {
            private int _x = 1;

            public Buffer<int, N + 1>[] Longer() =>
                (from i in Enumerable.Range(0, 5) let y = i + _x where y % 2 == 0 select new Buffer<int, N + 1> { Data = new int[y] }).ToArray();
        }

        static class P { public static object? Run() => string.Join(" ", new Row<3>().Longer().Select(b => b.Data.Length)); }
        """);

    [Fact]
    public Task Constructor() => Returns("3 4", """
        class Row<int N>
        {
            public int X = 1;
            public Buffer<int, N + 1> Longer;

            public Row(int count)
            {
                Func<int> f = () => X + count;
                Longer = new();
                X = f();
            }
        }

        static class P { public static object? Run() => $"{new Row<3>(2).X} {new Row<3>(2).Longer.Length}"; }
        """);

    [Fact]
    public Task PrimaryConstructor() => Returns("6", """
        class Row<int N>(int x)
        {
            public Func<int> Longer()
            {
                var b = new Buffer<int, N + 1>();
                return () => x + b.Length;
            }
        }

        static class P { public static object? Run() => new Row<3>(2).Longer()(); }
        """);

    [Fact]
    public Task BaseCall() => Returns("7", """
        class Base { public virtual int V() => 5; }
        class Row<int N> : Base
        {
            public override int V()
            {
                Func<int> f = () => base.V() + 1;
                return f() + new Buffer<int, N - 2>().Length;
            }
        }

        static class P { public static object? Run() => new Row<3>().V(); }
        """);

    [Fact]
    public Task CopyOfAStruct() => Returns("3", """
        struct Row<int N>
        {
            public int X;

            public Buffer<int, N + 1> Longer()
            {
                Row<N> copy = this;
                Func<int> f = () => copy.X + 1;
                return new() { Data = new int[f()] };
            }
        }

        static class P { public static object? Run() => new Row<3> { X = 2 }.Longer().Data.Length; }
        """);

    [Fact]
    public Task ExpressionTree() => Returns("4", """
        class Row<int N>
        {
            private int _x = 3;

            public int Longer()
            {
                Expression<Func<int>> f = () => _x;
                return f.Compile()() + new Buffer<int, N - 2>().Length;
            }
        }

        static class P { public static object? Run() => new Row<3>().Longer(); }
        """);
}

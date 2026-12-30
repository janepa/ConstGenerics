using System.Threading.Tasks;
using Xunit;

namespace ConstGenerics.Tests.Combinations;

/// <summary>Constants in expression trees, which can't have the member of an interface that <c>N</c> stands for.</summary>
public sealed class ExpressionTreeTests : CombinationTests
{
    [Fact]
    public Task ExpressionTree() => Returns("6", """
        class A<int N> { public Expression<Func<int, int>> E = x => x + N; }

        static class P { public static object? Run() => new A<5>().E.Compile()(1); }
        """);

    [Fact]
    public Task ExpressionTreeInLinq() => Returns("1", """
        class A<int N> { public int C(IQueryable<int> q) => q.Where(x => x > N).Count(); }

        static class P { public static object? Run() => new A<2>().C(new[] { 1, 2, 3 }.AsQueryable()); }
        """);

    [Fact]
    public Task ExpressionTreeGenericMethod() => Returns("1", """
        static class U
        {
            public static int C<T, int N>(IQueryable<T> q, Func<T, int> f)
            {
                Expression<Func<T, bool>> e = x => 3 > N;
                return q.Count(e);
            }
        }

        static class P { public static object? Run() => U.C<string, 2>(new[] { "a" }.AsQueryable(), x => 1); }
        """);

    [Fact]
    public Task ExpressionTreeClosureOfAllKinds() => Returns("12", """
        class A<T, int N, string S>
        {
            public int M<int K>(int l)
            {
                Expression<Func<int, int>> e = x => x + N + K + l + S.Length;
                return e.Compile()(1);
            }
        }

        static class P { public static object? Run() => new A<int, 2, "abc">().M<4>(2); }
        """);

    [Fact]
    public Task ExpressionTreeNestedLambda() => Returns("3", """
        class A<int N>
        {
            public int M()
            {
                Expression<Func<int[], int>> e = a => a.Select(x => x * N).Sum();
                return e.Compile()([1, 2]);
            }
        }

        static class P { public static object? Run() => new A<1>().M(); }
        """);

    [Fact]
    public Task ExpressionTreeLocalFunction() => Returns("6", """
        static class P
        {
            public static object? Run()
            {
                int F<int N>()
                {
                    Expression<Func<int>> e = () => N + 1;
                    return e.Compile()();
                }
                return F<5>();
            }
        }
        """);

    [Fact]
    public Task ExpressionTreeConstantIsParameterFree() => Returns("Reader`2", """
        class A<int N> { public Expression<Func<int>> E = () => N; }

        static class P
        {
            public static object? Run() => ((MemberExpression)new A<5>().E.Body).Member.DeclaringType!.Name;
        }
        """);

    [Fact]
    public Task ExpressionTreeConversionAndEnum() => Returns("True", """
        class A<Color C, long L>
        {
            public Expression<Func<Color, object, bool>> E = (c, o) => c == C && L > 3 && !(o == (object)C);
        }

        static class P { public static object? Run() => new A<Color.Green, 5>().E.Compile()(Color.Green, 1); }
        """);

    [Fact]
    public Task ExpressionTreeNullableValueOfT() => Returns("True", """
        class A<T, T V> { public Expression<Func<T, bool>> E = c => Equals(c, V); }

        static class P { public static object? Run() => new A<int?, 5>().E.Compile()(5); }
        """);
}

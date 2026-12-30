namespace ConstGenerics;

/// <summary>
/// A type that stands for a constant. The compiler gives a parameter such as <c>int N</c> the constraint
/// <c>where N : struct, IConst&lt;int&gt;</c>, and reads <see cref="Value"/> where the code uses <c>N</c>.
/// </summary>
/// <typeparam name="T">The type of the constant.</typeparam>
public interface IConst<T>
{
    /// <summary>The constant.</summary>
    static abstract T Value { get; }
}

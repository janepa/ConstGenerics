using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Text;

namespace ConstGenerics;

/// <summary>A constant of type <c>string</c>: four digits for each character.</summary>
[EditorBrowsable(EditorBrowsableState.Never)]
public readonly struct Str<TDigits> : IConst<string>
    where TDigits : struct, IDigits
{
    /// <inheritdoc/>
    public static string Value { get; } = Read();

    private static string Read()
    {
        var text = new StringBuilder();
        TDigits.Append(text, 0, 0);
        return text.ToString();
    }
}

/// <summary>A constant of type <c>decimal</c>: the four numbers that <see cref="decimal.GetBits(decimal)"/> returns.</summary>
[EditorBrowsable(EditorBrowsableState.Never)]
public readonly struct Dec<TLow, TMiddle, THigh, TFlags> : IConst<decimal>
    where TLow : struct, IConst<int>
    where TMiddle : struct, IConst<int>
    where THigh : struct, IConst<int>
    where TFlags : struct, IConst<int>
{
    /// <inheritdoc/>
    public static decimal Value { get; } = new([TLow.Value, TMiddle.Value, THigh.Value, TFlags.Value]);
}

/// <summary>A constant of an enum.</summary>
[EditorBrowsable(EditorBrowsableState.Never)]
public readonly struct EnumConst<TEnum, TNumber, TConst> : IConst<TEnum>
    where TEnum : struct
    where TNumber : struct
    where TConst : struct, IConst<TNumber>
{
    /// <inheritdoc/>
    public static TEnum Value
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get => Unsafe.BitCast<TNumber, TEnum>(TConst.Value);
    }
}

/// <summary><c>null</c>, or <c>default</c> of a type that has no other constants.</summary>
[EditorBrowsable(EditorBrowsableState.Never)]
public readonly struct Default<T> : IConst<T?>
{
    /// <inheritdoc/>
    public static T? Value
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get => default;
    }
}

/// <summary>A constant as an <c>object</c>.</summary>
[EditorBrowsable(EditorBrowsableState.Never)]
public readonly struct Boxed<T, TConst> : IConst<object>
    where TConst : struct, IConst<T>
{
    /// <inheritdoc/>
    public static object Value { get; } = TConst.Value!;
}

/// <summary>A constant of a nullable type, other than <c>null</c>.</summary>
[EditorBrowsable(EditorBrowsableState.Never)]
public readonly struct Some<T, TConst> : IConst<T?>
    where T : struct
    where TConst : struct, IConst<T>
{
    /// <inheritdoc/>
    public static T? Value
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get => TConst.Value;
    }
}

/// <summary>Reads a constant in an expression tree, where C# allows no static abstract members, such as <see cref="IConst{T}.Value"/>.</summary>
[EditorBrowsable(EditorBrowsableState.Never)]
public static class Reader<T, TConst>
    where TConst : struct, IConst<T>
{
    /// <summary>The constant.</summary>
    public static T Value => TConst.Value;
}

/// <summary>What the compiler reads <c>null</c> as, until it knows the type of the parameter.</summary>
[EditorBrowsable(EditorBrowsableState.Never)]
public readonly struct NullLiteral;

/// <summary>What the compiler reads <c>default</c> as, until it knows the type of the parameter.</summary>
[EditorBrowsable(EditorBrowsableState.Never)]
public readonly struct DefaultLiteral;

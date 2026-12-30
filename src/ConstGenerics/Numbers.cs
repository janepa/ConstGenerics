using System;
using System.ComponentModel;
using System.Runtime.CompilerServices;

namespace ConstGenerics;

// One struct for each type of number. The compiler extension knows their names (Constants.cs).

/// <summary>A constant of type <c>bool</c>.</summary>
[EditorBrowsable(EditorBrowsableState.Never)]
public readonly struct Bool<TDigits> : IConst<bool>
    where TDigits : struct, IDigits
{
    /// <inheritdoc/>
    public static bool Value
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get => TDigits.Append(0) != 0;
    }
}

/// <summary>A constant of type <c>char</c>.</summary>
[EditorBrowsable(EditorBrowsableState.Never)]
public readonly struct Char<TDigits> : IConst<char>
    where TDigits : struct, IDigits
{
    /// <inheritdoc/>
    public static char Value
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get => unchecked((char)TDigits.Append(0));
    }
}

/// <summary>A constant of type <c>sbyte</c>.</summary>
[EditorBrowsable(EditorBrowsableState.Never)]
public readonly struct SByte<TDigits> : IConst<sbyte>
    where TDigits : struct, IDigits
{
    /// <inheritdoc/>
    public static sbyte Value
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get => unchecked((sbyte)TDigits.Append(0));
    }
}

/// <summary>A constant of type <c>byte</c>.</summary>
[EditorBrowsable(EditorBrowsableState.Never)]
public readonly struct Byte<TDigits> : IConst<byte>
    where TDigits : struct, IDigits
{
    /// <inheritdoc/>
    public static byte Value
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get => unchecked((byte)TDigits.Append(0));
    }
}

/// <summary>A constant of type <c>short</c>.</summary>
[EditorBrowsable(EditorBrowsableState.Never)]
public readonly struct Short<TDigits> : IConst<short>
    where TDigits : struct, IDigits
{
    /// <inheritdoc/>
    public static short Value
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get => unchecked((short)TDigits.Append(0));
    }
}

/// <summary>A constant of type <c>ushort</c>.</summary>
[EditorBrowsable(EditorBrowsableState.Never)]
public readonly struct UShort<TDigits> : IConst<ushort>
    where TDigits : struct, IDigits
{
    /// <inheritdoc/>
    public static ushort Value
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get => unchecked((ushort)TDigits.Append(0));
    }
}

/// <summary>A constant of type <c>int</c>.</summary>
[EditorBrowsable(EditorBrowsableState.Never)]
public readonly struct Int<TDigits> : IConst<int>
    where TDigits : struct, IDigits
{
    /// <inheritdoc/>
    public static int Value
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get => unchecked((int)TDigits.Append(0));
    }
}

/// <summary>A constant of type <c>uint</c>.</summary>
[EditorBrowsable(EditorBrowsableState.Never)]
public readonly struct UInt<TDigits> : IConst<uint>
    where TDigits : struct, IDigits
{
    /// <inheritdoc/>
    public static uint Value
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get => unchecked((uint)TDigits.Append(0));
    }
}

/// <summary>A constant of type <c>long</c>.</summary>
[EditorBrowsable(EditorBrowsableState.Never)]
public readonly struct Long<TDigits> : IConst<long>
    where TDigits : struct, IDigits
{
    /// <inheritdoc/>
    public static long Value
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get => unchecked((long)TDigits.Append(0));
    }
}

/// <summary>A constant of type <c>ulong</c>.</summary>
[EditorBrowsable(EditorBrowsableState.Never)]
public readonly struct ULong<TDigits> : IConst<ulong>
    where TDigits : struct, IDigits
{
    /// <inheritdoc/>
    public static ulong Value
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get => TDigits.Append(0);
    }
}

/// <summary>A constant of type <c>float</c>.</summary>
[EditorBrowsable(EditorBrowsableState.Never)]
public readonly struct Float<TDigits> : IConst<float>
    where TDigits : struct, IDigits
{
    /// <inheritdoc/>
    public static float Value
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get => BitConverter.UInt32BitsToSingle((uint)TDigits.Append(0));
    }
}

/// <summary>A constant of type <c>double</c>.</summary>
[EditorBrowsable(EditorBrowsableState.Never)]
public readonly struct Double<TDigits> : IConst<double>
    where TDigits : struct, IDigits
{
    /// <inheritdoc/>
    public static double Value
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get => BitConverter.UInt64BitsToDouble(TDigits.Append(0));
    }
}

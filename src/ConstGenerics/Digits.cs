using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Text;

namespace ConstGenerics;

// Two uses of the same constant must be the same type, also in different assemblies. So a constant is written with types:
// 404 is 0x194, and that is Int<Hex<D1, Hex<D9, Hex<D4, End>>>>. The JIT compiler turns it back into the number, because
// all of these types are structs and all of the methods are small.

/// <summary>The hexadecimal digits of a constant: <see cref="Hex{TDigit, TRest}"/> or <see cref="End"/>.</summary>
[EditorBrowsable(EditorBrowsableState.Never)]
public interface IDigits
{
    /// <summary>Appends these digits to the number that the digits before them make.</summary>
    static abstract ulong Append(ulong number);

    /// <summary>Appends the characters that these digits stand for, four digits each.</summary>
    /// <param name="text">The text so far.</param>
    /// <param name="character">The number that the digits of the current character make so far.</param>
    /// <param name="count">How many digits of the current character there were.</param>
    static abstract void Append(StringBuilder text, int character, int count);
}

/// <summary>One hexadecimal digit.</summary>
[EditorBrowsable(EditorBrowsableState.Never)]
public interface IDigit
{
    /// <summary>0 to 15.</summary>
    static abstract int Value { get; }
}

/// <summary>The end of the digits.</summary>
[EditorBrowsable(EditorBrowsableState.Never)]
public readonly struct End : IDigits
{
    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static ulong Append(ulong number) => number;

    /// <inheritdoc/>
    public static void Append(StringBuilder text, int character, int count)
    {
    }
}

/// <summary>A digit and those after it.</summary>
[EditorBrowsable(EditorBrowsableState.Never)]
public readonly struct Hex<TDigit, TRest> : IDigits
    where TDigit : struct, IDigit
    where TRest : struct, IDigits
{
    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static ulong Append(ulong number) => TRest.Append((number * 16) + (ulong)TDigit.Value);

    /// <inheritdoc/>
    public static void Append(StringBuilder text, int character, int count)
    {
        character = (character * 16) + TDigit.Value;
        if (++count == 4)
        {
            text.Append((char)character);
            character = count = 0;
        }

        TRest.Append(text, character, count);
    }
}

/// <summary>The digit 0.</summary>
[EditorBrowsable(EditorBrowsableState.Never)]
public readonly struct D0 : IDigit
{
    /// <inheritdoc/>
    public static int Value => 0x0;
}

/// <summary>The digit 1.</summary>
[EditorBrowsable(EditorBrowsableState.Never)]
public readonly struct D1 : IDigit
{
    /// <inheritdoc/>
    public static int Value => 0x1;
}

/// <summary>The digit 2.</summary>
[EditorBrowsable(EditorBrowsableState.Never)]
public readonly struct D2 : IDigit
{
    /// <inheritdoc/>
    public static int Value => 0x2;
}

/// <summary>The digit 3.</summary>
[EditorBrowsable(EditorBrowsableState.Never)]
public readonly struct D3 : IDigit
{
    /// <inheritdoc/>
    public static int Value => 0x3;
}

/// <summary>The digit 4.</summary>
[EditorBrowsable(EditorBrowsableState.Never)]
public readonly struct D4 : IDigit
{
    /// <inheritdoc/>
    public static int Value => 0x4;
}

/// <summary>The digit 5.</summary>
[EditorBrowsable(EditorBrowsableState.Never)]
public readonly struct D5 : IDigit
{
    /// <inheritdoc/>
    public static int Value => 0x5;
}

/// <summary>The digit 6.</summary>
[EditorBrowsable(EditorBrowsableState.Never)]
public readonly struct D6 : IDigit
{
    /// <inheritdoc/>
    public static int Value => 0x6;
}

/// <summary>The digit 7.</summary>
[EditorBrowsable(EditorBrowsableState.Never)]
public readonly struct D7 : IDigit
{
    /// <inheritdoc/>
    public static int Value => 0x7;
}

/// <summary>The digit 8.</summary>
[EditorBrowsable(EditorBrowsableState.Never)]
public readonly struct D8 : IDigit
{
    /// <inheritdoc/>
    public static int Value => 0x8;
}

/// <summary>The digit 9.</summary>
[EditorBrowsable(EditorBrowsableState.Never)]
public readonly struct D9 : IDigit
{
    /// <inheritdoc/>
    public static int Value => 0x9;
}

/// <summary>The digit A.</summary>
[EditorBrowsable(EditorBrowsableState.Never)]
public readonly struct DA : IDigit
{
    /// <inheritdoc/>
    public static int Value => 0xA;
}

/// <summary>The digit B.</summary>
[EditorBrowsable(EditorBrowsableState.Never)]
public readonly struct DB : IDigit
{
    /// <inheritdoc/>
    public static int Value => 0xB;
}

/// <summary>The digit C.</summary>
[EditorBrowsable(EditorBrowsableState.Never)]
public readonly struct DC : IDigit
{
    /// <inheritdoc/>
    public static int Value => 0xC;
}

/// <summary>The digit D.</summary>
[EditorBrowsable(EditorBrowsableState.Never)]
public readonly struct DD : IDigit
{
    /// <inheritdoc/>
    public static int Value => 0xD;
}

/// <summary>The digit E.</summary>
[EditorBrowsable(EditorBrowsableState.Never)]
public readonly struct DE : IDigit
{
    /// <inheritdoc/>
    public static int Value => 0xE;
}

/// <summary>The digit F.</summary>
[EditorBrowsable(EditorBrowsableState.Never)]
public readonly struct DF : IDigit
{
    /// <inheritdoc/>
    public static int Value => 0xF;
}

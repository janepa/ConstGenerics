using System;
using System.Collections.Generic;
using System.Linq;

namespace ConstGenerics;

/// <summary>
/// What constants are in the runtime library, and which of them C# converts to another type. The compiler extension and the
/// Rider plugin share this, so that both read the same code in the same way.
/// </summary>
internal static class Values
{
    private const TypeCode I8 = TypeCode.SByte, U8 = TypeCode.Byte, I16 = TypeCode.Int16, U16 = TypeCode.UInt16;
    private const TypeCode I32 = TypeCode.Int32, U32 = TypeCode.UInt32, I64 = TypeCode.Int64, U64 = TypeCode.UInt64;
    private const TypeCode F32 = TypeCode.Single, F64 = TypeCode.Double, Dec = TypeCode.Decimal;

    /// <summary>The types in <c>Numbers.cs</c> of the runtime library.</summary>
    public static readonly Dictionary<TypeCode, string> Structs = new()
    {
        [TypeCode.Boolean] = "Bool",
        [TypeCode.Char] = "Char",
        [TypeCode.SByte] = "SByte",
        [TypeCode.Byte] = "Byte",
        [TypeCode.Int16] = "Short",
        [TypeCode.UInt16] = "UShort",
        [TypeCode.Int32] = "Int",
        [TypeCode.UInt32] = "UInt",
        [TypeCode.Int64] = "Long",
        [TypeCode.UInt64] = "ULong",
        [TypeCode.Single] = "Float",
        [TypeCode.Double] = "Double",
    };

    public static TypeCode TypeOf(object value) => Type.GetTypeCode(value.GetType());

    /// <summary>The digits of a number or a <c>string</c>, for <c>Hex&lt;D1, Hex&lt;D9, End&gt;&gt;</c>.</summary>
    public static string ToDigits(object value) =>
        value is string text ? string.Concat(text.Select(c => ((int)c).ToString("X4"))) : ToBits(value).ToString("X");

    /// <summary>The number or <c>string</c> with these digits, or null if there is none.</summary>
    /// <param name="name">The type in the runtime library, such as <c>Int</c>.</param>
    /// <param name="digits">Its hexadecimal digits.</param>
    public static object? FromDigits(string name, string digits)
    {
        if (name == "Str")
        {
            return string.Concat(Enumerable.Range(0, digits.Length / 4).Select(i => (char)System.Convert.ToInt32(digits.Substring(i * 4, 4), 16)));
        }

        TypeCode type = Structs.FirstOrDefault(pair => pair.Value == name).Key;
        return type == TypeCode.Empty || digits.Length is 0 or > 16 ? null : FromBits(type, System.Convert.ToUInt64(digits, 16));
    }

    /// <summary>The value of <c>default</c>.</summary>
    public static object Zero(TypeCode type) => FromBits(type, 0);

    /// <summary>C#'s implicit conversions between numbers, for every value of the type.</summary>
    public static bool Converts(TypeCode source, TypeCode target) => source switch
    {
        I8 => target is I16 or I32 or I64 or F32 or F64 or Dec,
        U8 => target is I16 or U16 or I32 or U32 or I64 or U64 or F32 or F64 or Dec,
        I16 => target is I32 or I64 or F32 or F64 or Dec,
        U16 => target is I32 or U32 or I64 or U64 or F32 or F64 or Dec,
        TypeCode.Char => target is U16 or I32 or U32 or I64 or U64 or F32 or F64 or Dec,
        I32 => target is I64 or F32 or F64 or Dec,
        U32 => target is I64 or U64 or F32 or F64 or Dec,
        I64 or U64 => target is F32 or F64 or Dec,
        F32 => target is F64,
        _ => false,
    };

    /// <summary>C#'s implicit conversions between numbers. A constant <c>int</c> also converts to a smaller type if it fits.</summary>
    /// <returns>Null if there is none.</returns>
    public static object? Convert(object value, TypeCode target)
    {
        bool isSmaller = (value is int && target is I8 or U8 or I16 or U16 or U32 or U64) || (value is long && target is U64);
        if (!isSmaller && !Converts(TypeOf(value), target))
        {
            return null;
        }

        if (value is char character)
        {
            value = (int)character;
        }

        try
        {
            return target switch
            {
                I8 => System.Convert.ToSByte(value),
                U8 => System.Convert.ToByte(value),
                I16 => System.Convert.ToInt16(value),
                U16 => System.Convert.ToUInt16(value),
                I32 => System.Convert.ToInt32(value),
                U32 => System.Convert.ToUInt32(value),
                I64 => System.Convert.ToInt64(value),
                U64 => System.Convert.ToUInt64(value),
                F32 => System.Convert.ToSingle(value),
                F64 => System.Convert.ToDouble(value),
                _ => (object)System.Convert.ToDecimal(value),
            };
        }
        catch (OverflowException)
        {
            return null;
        }
    }

    private static ulong ToBits(object value) => unchecked(value switch
    {
        bool b => b ? 1u : 0u,
        char c => c,
        sbyte s => (byte)s,
        byte b => b,
        short s => (ushort)s,
        ushort u => u,
        int i => (uint)i,
        uint u => u,
        long l => (ulong)l,
        ulong u => u,
        float f => BitConverter.ToUInt32(BitConverter.GetBytes(f), 0),
        double d => (ulong)BitConverter.DoubleToInt64Bits(d),
        _ => throw new InvalidOperationException($"{value.GetType()} is not a number."),
    });

    private static object FromBits(TypeCode type, ulong bits) => unchecked(type switch
    {
        TypeCode.Boolean => bits != 0,
        TypeCode.Char => (char)bits,
        TypeCode.SByte => (sbyte)bits,
        TypeCode.Byte => (byte)bits,
        TypeCode.Int16 => (short)bits,
        TypeCode.UInt16 => (ushort)bits,
        TypeCode.Int32 => (int)bits,
        TypeCode.UInt32 => (uint)bits,
        TypeCode.Int64 => (long)bits,
        TypeCode.UInt64 => (object)bits,
        TypeCode.Single => BitConverter.ToSingle(BitConverter.GetBytes((uint)bits), 0),
        TypeCode.Double => BitConverter.Int64BitsToDouble((long)bits),
        _ => throw new InvalidOperationException($"{type} is not a number."),
    });
}

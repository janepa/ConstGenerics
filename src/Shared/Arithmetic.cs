using System;
using System.Numerics;

namespace ConstGenerics;

/// <summary>
/// Calculates with constants as C# does in a constant expression, so with a check for overflow. The compiler extension, the
/// Rider plugin and the runtime library share this, because all of them must get the same result for <c>N + 1</c>.
/// </summary>
internal static class Arithmetic
{
    /// <summary>The result, or null if there is none: it doesn't fit the type, or this divides by zero.</summary>
    /// <param name="operation">What to do with them.</param>
    /// <param name="left">A number, <c>bool</c> or <c>string</c>.</param>
    /// <param name="right">A value of the same type. C# has converted them.</param>
    public static object? Calculate(Operator operation, object left, object right)
    {
        switch (left)
        {
            case bool a:
                bool b = (bool)right;
                return operation switch
                {
                    Operator.And => a && b,
                    Operator.Or => a || b,
                    Operator.Xor or Operator.NotEqual => a != b,
                    Operator.Equal => a == b,
                    _ => null,
                };
            case string text:
                return operation switch
                {
                    Operator.Add => text + (string)right,
                    Operator.Equal => text == (string)right,
                    Operator.NotEqual => text != (string)right,
                    _ => null,
                };
            case float or double:
                double x = Convert.ToDouble(left), y = Convert.ToDouble(right);
                double? real = operation switch
                {
                    Operator.Add => x + y,
                    Operator.Subtract => x - y,
                    Operator.Multiply => x * y,
                    Operator.Divide => x / y,
                    Operator.Remainder => x % y,
                    _ => null,
                };
                return real is { } result ? left is float ? (float)result : (object)result
                    : operation switch
                    {
                        Operator.Equal => x == y,
                        Operator.NotEqual => x != y,
                        Operator.Less => x < y,
                        Operator.LessOrEqual => x <= y,
                        Operator.Greater => x > y,
                        Operator.GreaterOrEqual => x >= y,
                        _ => null,
                    };
            case decimal d:
                return Calculate(operation, d, (decimal)right);
        }

        TypeCode type = Type.GetTypeCode(left.GetType());
        return ToInteger(left) is { } first && ToInteger(right) is { } second ? Calculate(operation, first, second, type) : null;
    }

    /// <summary>What <c>(byte)N</c> is, or null if it doesn't fit.</summary>
    public static object? Cast(object value, TypeCode target)
    {
        if (Type.GetTypeCode(value.GetType()) == target)
        {
            return value;
        }

        try
        {
            if (value is float or double)
            {
                double real = Convert.ToDouble(value);
                return target switch
                {
                    TypeCode.Single => (float)real,
                    TypeCode.Double => real,
                    TypeCode.Decimal => value is float single ? (decimal)single : (decimal)real,
                    _ => double.IsNaN(real) || double.IsInfinity(real) ? null : FromInteger(new BigInteger(Math.Truncate(real)), target),
                };
            }

            if (value is decimal number)
            {
                return target switch
                {
                    TypeCode.Single => (float)number,
                    TypeCode.Double => (double)number,
                    _ => FromInteger(new BigInteger(decimal.Truncate(number)), target),
                };
            }

            return ToInteger(value) is not { } integer ? null : target switch
            {
                TypeCode.Single => value is ulong u ? (float)u : (float)Convert.ToInt64(integer.ToString()),
                TypeCode.Double => value is ulong u ? (double)u : (double)Convert.ToInt64(integer.ToString()),
                TypeCode.Decimal => (decimal)integer,
                _ => FromInteger(integer, target),
            };
        }
        catch (OverflowException)
        {
            return null;
        }
    }

    /// <summary>The number as a value of an integer type, or null if it doesn't fit.</summary>
    public static object? FromInteger(BigInteger value, TypeCode type)
    {
        (BigInteger least, BigInteger most) = type switch
        {
            TypeCode.SByte => (sbyte.MinValue, sbyte.MaxValue),
            TypeCode.Byte => (byte.MinValue, byte.MaxValue),
            TypeCode.Int16 => (short.MinValue, short.MaxValue),
            TypeCode.UInt16 => (ushort.MinValue, ushort.MaxValue),
            TypeCode.Char => (char.MinValue, char.MaxValue),
            TypeCode.Int32 => (int.MinValue, int.MaxValue),
            TypeCode.UInt32 => (uint.MinValue, uint.MaxValue),
            TypeCode.Int64 => (long.MinValue, long.MaxValue),
            TypeCode.UInt64 => (ulong.MinValue, ulong.MaxValue),
            _ => (BigInteger.One, BigInteger.Zero),
        };
        return value < least || value > most ? null : type switch
        {
            TypeCode.SByte => (sbyte)value,
            TypeCode.Byte => (byte)value,
            TypeCode.Int16 => (short)value,
            TypeCode.UInt16 => (ushort)value,
            TypeCode.Char => (char)(ushort)value,
            TypeCode.Int32 => (int)value,
            TypeCode.UInt32 => (uint)value,
            TypeCode.Int64 => (long)value,
            _ => (object)(ulong)value,
        };
    }

    public static BigInteger? ToInteger(object value) => value switch
    {
        sbyte s => s,
        byte b => b,
        short s => s,
        ushort u => u,
        char c => c,
        int i => i,
        uint u => u,
        long l => l,
        ulong u => u,
        _ => null,
    };

    private static object? Calculate(Operator operation, BigInteger left, BigInteger right, TypeCode type)
    {
        int bits = type is TypeCode.Int64 or TypeCode.UInt64 ? 64 : 32;
        switch (operation)
        {
            case Operator.Divide or Operator.Remainder when right.IsZero:
                return null;
            case Operator.Equal:
                return left == right;
            case Operator.NotEqual:
                return left != right;
            case Operator.Less:
                return left < right;
            case Operator.LessOrEqual:
                return left <= right;
            case Operator.Greater:
                return left > right;
            case Operator.GreaterOrEqual:
                return left >= right;
            case Operator.ShiftLeft:
                // C# leaves out what doesn't fit here, also in a constant expression
                BigInteger shifted = (left << Distance()) & ((BigInteger.One << bits) - 1);
                bool isNegative = type is TypeCode.Int32 or TypeCode.Int64 && shifted >> (bits - 1) == BigInteger.One;
                return FromInteger(isNegative ? shifted - (BigInteger.One << bits) : shifted, type);
            case Operator.UnsignedShiftRight when left.Sign < 0:
                BigInteger moved = (left + (BigInteger.One << bits)) >> Distance();
                return FromInteger(moved >> (bits - 1) == BigInteger.One ? moved - (BigInteger.One << bits) : moved, type);
        }

        BigInteger? result = operation switch
        {
            Operator.Add => left + right,
            Operator.Subtract => left - right,
            Operator.Multiply => left * right,
            Operator.Divide => BigInteger.Divide(left, right),
            Operator.Remainder => BigInteger.Remainder(left, right),
            Operator.ShiftRight or Operator.UnsignedShiftRight => left >> Distance(),
            Operator.And => left & right,
            Operator.Or => left | right,
            Operator.Xor => left ^ right,
            _ => null,
        };
        return result is { } value ? FromInteger(value, type) : null;

        int Distance() => (int)(right & (bits - 1));
    }

    private static object? Calculate(Operator operation, decimal left, decimal right)
    {
        try
        {
            return operation switch
            {
                Operator.Add => left + right,
                Operator.Subtract => left - right,
                Operator.Multiply => left * right,
                Operator.Divide => left / right,
                Operator.Remainder => left % right,
                Operator.Equal => left == right,
                Operator.NotEqual => left != right,
                Operator.Less => left < right,
                Operator.LessOrEqual => left <= right,
                Operator.Greater => left > right,
                Operator.GreaterOrEqual => left >= right,
                _ => null,
            };
        }
        catch (Exception e) when (e is OverflowException or DivideByZeroException)
        {
            return null;
        }
    }
}

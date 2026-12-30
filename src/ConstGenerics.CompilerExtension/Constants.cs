using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Globalization;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Symbols;

namespace ConstGenerics;

/// <summary>Turns constants into the types of the runtime library that stand for them, and back.</summary>
internal static class Constants
{
    /// <summary>The value of the literal <c>null</c>, and of <c>default</c>. They only get a type once the parameter is known.</summary>
    public static readonly object Null = new Literal(), Default = new Literal();

    /// <summary>The types in <c>Numbers.cs</c> of the runtime library.</summary>
    private static readonly Dictionary<SpecialType, string> Numbers = new()
    {
        [SpecialType.System_Boolean] = "Bool",
        [SpecialType.System_Char] = "Char",
        [SpecialType.System_SByte] = "SByte",
        [SpecialType.System_Byte] = "Byte",
        [SpecialType.System_Int16] = "Short",
        [SpecialType.System_UInt16] = "UShort",
        [SpecialType.System_Int32] = "Int",
        [SpecialType.System_UInt32] = "UInt",
        [SpecialType.System_Int64] = "Long",
        [SpecialType.System_UInt64] = "ULong",
        [SpecialType.System_Single] = "Float",
        [SpecialType.System_Double] = "Double",
    };

    private sealed class Literal;

    /// <summary>The runtime library, or null if the project doesn't reference it (yet).</summary>
    public static AssemblySymbol? FindLibrary(CSharpCompilation compilation) =>
        compilation.GetTypeByMetadataName(Names.Namespace + ".End")?.ContainingAssembly;

    /// <summary><c>IConst&lt;T&gt;</c></summary>
    public static NamedTypeSymbol MakeInterface(AssemblySymbol library, TypeSymbol type) => Make(library, "IConst", type);

    /// <summary>The type <c>T</c> of <c>IConst&lt;T&gt;</c>.</summary>
    public static bool IsInterface(object? symbol, out TypeSymbol type)
    {
        if (symbol is NamedTypeSymbol { Name: "IConst", Arity: 1 } named && IsInLibrary(named))
        {
            type = named.TypeArgumentsWithAnnotationsNoUseSiteDiagnostics[0].Type;
            return true;
        }

        type = null!;
        return false;
    }

    /// <summary>The type that stands for a constant.</summary>
    /// <param name="enumType">The enum that the value belongs to, if any.</param>
    public static NamedTypeSymbol Encode(AssemblySymbol library, object value, TypeSymbol? enumType = null)
    {
        if (value == Null)
        {
            return Find(library, "NullLiteral");
        }

        if (value == Default)
        {
            return Find(library, "DefaultLiteral");
        }

        if (enumType is { TypeKind: TypeKind.Enum })
        {
            return Make(library, "EnumConst", enumType, library.GetSpecialType(TypeOf(value)), Encode(library, value));
        }

        if (value is decimal number)
        {
            return Make(library, "Dec", decimal.GetBits(number).Select(part => (TypeSymbol)Encode(library, part)).ToArray());
        }

        return value is string text
            ? Make(library, "Str", Digits(string.Concat(text.Select(c => ((int)c).ToString("X4")))))
            : Make(library, Numbers[TypeOf(value)], Digits(ToBits(value).ToString("X")));

        NamedTypeSymbol Digits(string digits) => digits.Reverse().Aggregate(Find(library, "End"), (rest, digit) => Make(library, "Hex", Find(library, "D" + digit), rest));
    }

    /// <summary>Whether a type stands for a constant.</summary>
    public static bool IsConstant(TypeSymbol? type) => TryDecode(type, out _, out _);

    /// <summary>The constant that a type stands for, and the enum that it belongs to, if any.</summary>
    public static bool TryDecode(TypeSymbol? type, out object value, out TypeSymbol? enumType)
    {
        enumType = null;
        value = null!;
        if (type is not NamedTypeSymbol named || !IsInLibrary(named))
        {
            return false;
        }

        TypeSymbol[] arguments = named.TypeArgumentsWithAnnotationsNoUseSiteDiagnostics.Select(argument => argument.Type).ToArray();
        switch (named.Name)
        {
            case "NullLiteral":
                value = Null;
                return true;
            case "DefaultLiteral":
                value = Default;
                return true;
            case "Default" when arguments.Length == 1:
                value = arguments[0].IsReferenceType || arguments[0].IsNullableType() ? Null : Default;
                return true;
            case "Boxed" or "Some" when arguments.Length == 2:
                return TryDecode(arguments[1], out value, out enumType);
            case "EnumConst" when arguments.Length == 3:
                enumType = arguments[0];
                return TryDecode(arguments[2], out value, out _);
            case "Dec" when arguments.Length == 4:
                var parts = new int[4];
                for (int i = 0; i < 4; i++)
                {
                    if (!TryDecode(arguments[i], out object part, out _) || part is not int number)
                    {
                        return false;
                    }

                    parts[i] = number;
                }

                value = new decimal(parts);
                return true;
        }

        if (arguments.Length != 1 || ReadDigits(arguments[0]) is not { } digits)
        {
            return false;
        }

        if (named.Name == "Str")
        {
            value = string.Concat(Enumerable.Range(0, digits.Length / 4).Select(i => (char)Convert.ToInt32(digits.Substring(i * 4, 4), 16)));
            return true;
        }

        SpecialType kind = Numbers.FirstOrDefault(pair => pair.Value == named.Name).Key;
        if (kind == SpecialType.None || digits.Length is 0 or > 16)
        {
            return false;
        }

        value = FromBits(kind, Convert.ToUInt64(digits, 16));
        return true;
    }

    /// <summary>
    /// The type that stands for a constant as a value of the parameter's type, or null if C# has no implicit conversion:
    /// <c>5</c> for a <c>long</c> is <c>5L</c>, and for an <c>object</c> a boxed <c>5</c>.
    /// </summary>
    public static NamedTypeSymbol? ConvertTo(AssemblySymbol library, TypeSymbol constant, TypeSymbol target)
    {
        if (!TryDecode(constant, out object value, out TypeSymbol? enumType))
        {
            return null;
        }

        if (value == Null)
        {
            return target.IsReferenceType || target.IsNullableType() ? Make(library, "Default", target) : null;
        }

        if (target.IsNullableType())
        {
            TypeSymbol underlying = target.GetNullableUnderlyingType();
            return value == Default ? Make(library, "Default", target)
                : ConvertTo(library, constant, underlying) is { } converted ? Make(library, "Some", underlying, converted)
                : null;
        }

        // default of a number is 0: Container<int, default> and Container<int, 0> are the same type
        TypeSymbol? targetEnum = target.TypeKind == TypeKind.Enum ? target : null;
        SpecialType number = (targetEnum?.GetEnumUnderlyingType() ?? target).SpecialType;
        if (value == Default)
        {
            return number == SpecialType.System_Decimal ? Encode(library, 0m)
                : Numbers.ContainsKey(number) ? Encode(library, FromBits(number, 0), targetEnum)
                : Make(library, "Default", target);
        }

        TypeSymbol natural = enumType ?? library.GetSpecialType(TypeOf(value));
        if (TypeSymbol.Equals(natural, target, TypeCompareKind.AllIgnoreOptions))
        {
            return Encode(library, value, enumType);
        }

        if (target.SpecialType == SpecialType.System_Object)
        {
            return Make(library, "Boxed", natural, Encode(library, value, enumType));
        }

        if (enumType is not null)
        {
            return null;
        }

        if (targetEnum is not null)
        {
            return value is 0 ? Encode(library, FromBits(number, 0), targetEnum) : null;
        }

        return ConvertNumber(value, number) is { } result ? Encode(library, result) : null;
    }

    /// <summary>How a constant looks in code.</summary>
    public static (SymbolDisplayPartKind Kind, string Text)? Display(TypeSymbol type)
    {
        if (!TryDecode(type, out object value, out TypeSymbol? enumType))
        {
            return null;
        }

        if (enumType is not null)
        {
            FieldSymbol? field = enumType.GetMembers().OfType<FieldSymbol>().FirstOrDefault(f => f.HasConstantValue && Equals(f.ConstantValue, value));
            return (SymbolDisplayPartKind.EnumMemberName, field is null ? $"({enumType.Name}){value}" : $"{enumType.Name}.{field.Name}");
        }

        CultureInfo culture = CultureInfo.InvariantCulture;
        return value switch
        {
            Literal => (SymbolDisplayPartKind.Keyword, value == Null ? "null" : "default"),
            bool b => (SymbolDisplayPartKind.Keyword, b ? "true" : "false"),
            string s => (SymbolDisplayPartKind.StringLiteral, SymbolDisplay.FormatLiteral(s, quote: true)),
            char c => (SymbolDisplayPartKind.StringLiteral, SymbolDisplay.FormatLiteral(c, quote: true)),
            float f => (SymbolDisplayPartKind.NumericLiteral, f.ToString("R", culture) + "f"),
            double d => (SymbolDisplayPartKind.NumericLiteral, d.ToString("R", culture) is var text && text.All(c => char.IsDigit(c) || c == '-') ? text + "d" : text),
            decimal m => (SymbolDisplayPartKind.NumericLiteral, m.ToString(culture) + "m"),
            uint u => (SymbolDisplayPartKind.NumericLiteral, u + "u"),
            long l => (SymbolDisplayPartKind.NumericLiteral, l + "L"),
            ulong u => (SymbolDisplayPartKind.NumericLiteral, u + "ul"),
            _ => (SymbolDisplayPartKind.NumericLiteral, Convert.ToString(value, culture)),
        };
    }

    private static NamedTypeSymbol Find(AssemblySymbol library, string name) =>
        library.GetTypeByMetadataName($"{Names.Namespace}.{name}") ?? throw new InvalidOperationException($"{library} has no type '{name}'.");

    private static NamedTypeSymbol Make(AssemblySymbol library, string name, params TypeSymbol[] arguments) =>
        Find(library, $"{name}`{arguments.Length}").Construct(arguments.Select(argument => TypeWithAnnotations.Create(argument)).ToImmutableArray(), unbound: false);

    private static bool IsInLibrary(NamedTypeSymbol type) =>
        type is { ContainingType: null, ContainingNamespace: { Name: Names.Namespace, ContainingNamespace.IsGlobalNamespace: true } };

    /// <summary>The digits that <c>Hex&lt;D1, Hex&lt;D9, End&gt;&gt;</c> stands for.</summary>
    private static string? ReadDigits(TypeSymbol type)
    {
        string digits = "";
        var rest = type as NamedTypeSymbol;
        for (; rest is { Name: "Hex", Arity: 2 }; rest = rest.TypeArgumentsWithAnnotationsNoUseSiteDiagnostics[1].Type as NamedTypeSymbol)
        {
            digits += rest.TypeArgumentsWithAnnotationsNoUseSiteDiagnostics[0].Type.Name.Substring(1);
        }

        return rest is { Name: "End" } ? digits : null;
    }

    private static SpecialType TypeOf(object value) => value switch
    {
        bool => SpecialType.System_Boolean,
        char => SpecialType.System_Char,
        sbyte => SpecialType.System_SByte,
        byte => SpecialType.System_Byte,
        short => SpecialType.System_Int16,
        ushort => SpecialType.System_UInt16,
        int => SpecialType.System_Int32,
        uint => SpecialType.System_UInt32,
        long => SpecialType.System_Int64,
        ulong => SpecialType.System_UInt64,
        float => SpecialType.System_Single,
        double => SpecialType.System_Double,
        decimal => SpecialType.System_Decimal,
        string => SpecialType.System_String,
        _ => throw new InvalidOperationException($"C# has no constants of type {value.GetType()}."),
    };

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

    private static object FromBits(SpecialType type, ulong bits) => unchecked(type switch
    {
        SpecialType.System_Boolean => bits != 0,
        SpecialType.System_Char => (char)bits,
        SpecialType.System_SByte => (sbyte)bits,
        SpecialType.System_Byte => (byte)bits,
        SpecialType.System_Int16 => (short)bits,
        SpecialType.System_UInt16 => (ushort)bits,
        SpecialType.System_Int32 => (int)bits,
        SpecialType.System_UInt32 => (uint)bits,
        SpecialType.System_Int64 => (long)bits,
        SpecialType.System_UInt64 => (object)bits,
        SpecialType.System_Single => BitConverter.ToSingle(BitConverter.GetBytes((uint)bits), 0),
        SpecialType.System_Double => BitConverter.Int64BitsToDouble((long)bits),
        _ => throw new InvalidOperationException($"{type} is not a number."),
    });

    /// <summary>C#'s implicit conversions between numbers. A constant <c>int</c> also converts to a smaller type if it fits.</summary>
    private static object? ConvertNumber(object value, SpecialType target)
    {
        const SpecialType I8 = SpecialType.System_SByte, U8 = SpecialType.System_Byte, I16 = SpecialType.System_Int16, U16 = SpecialType.System_UInt16;
        const SpecialType I32 = SpecialType.System_Int32, U32 = SpecialType.System_UInt32, I64 = SpecialType.System_Int64, U64 = SpecialType.System_UInt64;
        const SpecialType F32 = SpecialType.System_Single, F64 = SpecialType.System_Double, Dec = SpecialType.System_Decimal;
        bool converts = value switch
        {
            sbyte => target is I16 or I32 or I64 or F32 or F64 or Dec,
            byte => target is I16 or U16 or I32 or U32 or I64 or U64 or F32 or F64 or Dec,
            short => target is I32 or I64 or F32 or F64 or Dec,
            ushort => target is I32 or U32 or I64 or U64 or F32 or F64 or Dec,
            char => target is U16 or I32 or U32 or I64 or U64 or F32 or F64 or Dec,
            int => target is I8 or U8 or I16 or U16 or U32 or U64 or I64 or F32 or F64 or Dec,
            uint => target is I64 or U64 or F32 or F64 or Dec,
            long => target is U64 or F32 or F64 or Dec,
            ulong => target is F32 or F64 or Dec,
            float => target is F64,
            _ => false,
        };
        if (!converts)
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
                I8 => Convert.ToSByte(value),
                U8 => Convert.ToByte(value),
                I16 => Convert.ToInt16(value),
                U16 => Convert.ToUInt16(value),
                I32 => Convert.ToInt32(value),
                U32 => Convert.ToUInt32(value),
                I64 => Convert.ToInt64(value),
                U64 => Convert.ToUInt64(value),
                F32 => Convert.ToSingle(value),
                F64 => Convert.ToDouble(value),
                _ => (object)Convert.ToDecimal(value),
            };
        }
        catch (OverflowException)
        {
            return null;
        }
    }
}

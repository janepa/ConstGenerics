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

    /// <summary>The types that have constants, as .NET and as the compiler name them.</summary>
    private static readonly Dictionary<SpecialType, TypeCode> Codes = Values.Structs.Keys.Concat([TypeCode.Decimal, TypeCode.String])
        .ToDictionary(code => (SpecialType)Enum.Parse(typeof(SpecialType), "System_" + code));

    private sealed class Literal;

    /// <summary>The runtime library, or null if the project doesn't reference it (yet).</summary>
    public static AssemblySymbol? FindLibrary(CSharpCompilation compilation) =>
        compilation.GetTypeByMetadataName(Names.Namespace + ".End")?.ContainingAssembly;

    /// <summary><c>IConst&lt;T&gt;</c></summary>
    public static NamedTypeSymbol MakeInterface(AssemblySymbol library, TypeSymbol type) => Make(library, "IConst", type);

    /// <summary><c>Reader&lt;T, TConst&gt;</c></summary>
    public static NamedTypeSymbol MakeReader(AssemblySymbol library, TypeSymbol type, TypeSymbol constant) => Make(library, "Reader", type, constant);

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

        return Make(library, value is string ? "Str" : Values.Structs[Values.TypeOf(value)], Digits(Values.ToDigits(value)));

        NamedTypeSymbol Digits(string digits) => digits.Reverse().Aggregate(Find(library, "End"), (rest, digit) => Make(library, "Hex", Find(library, "D" + digit), rest));
    }

    /// <summary>Whether a type stands for a constant, or for a calculation such as <c>N + 1</c>.</summary>
    public static bool IsConstant(TypeSymbol? type) => TryDecode(type, out _, out _) || Calculations.IsCalculation(type);

    /// <summary>The kind of number (or <c>string</c>) that a type has. For an enum, that of the type below it. <c>Empty</c> if it has no constants.</summary>
    public static TypeCode CodeOf(TypeSymbol type) =>
        Codes.TryGetValue(((type.TypeKind == TypeKind.Enum ? type.GetEnumUnderlyingType() : null) ?? type).SpecialType, out TypeCode code) ? code : TypeCode.Empty;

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

        if (arguments.Length != 1 || ReadDigits(arguments[0]) is not { } digits || Values.FromDigits(named.Name, digits) is not { } found)
        {
            return false;
        }

        value = found;
        return true;
    }

    /// <summary>
    /// The type that stands for a constant as a value of the parameter's type, or null if C# has no implicit conversion:
    /// <c>5</c> for a <c>long</c> is <c>5L</c>, and for an <c>object</c> a boxed <c>5</c>.
    /// </summary>
    public static TypeSymbol? ConvertTo(AssemblySymbol library, TypeSymbol constant, TypeSymbol target)
    {
        if (Calculations.IsCalculation(constant))
        {
            return Calculations.ConvertTo(library, constant, target);
        }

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
        TypeCode number = CodeOf(target);
        if (value == Default)
        {
            return number == TypeCode.Decimal ? Encode(library, 0m)
                : Values.Structs.ContainsKey(number) ? Encode(library, Values.Zero(number), targetEnum)
                : Make(library, "Default", target);
        }

        TypeSymbol natural = enumType ?? library.GetSpecialType(TypeOf(value));
        if (TypeSymbol.Equals(natural, target, TypeCompareKind.AllIgnoreOptions))
        {
            return Encode(library, value, enumType);
        }

        if (target.SpecialType == SpecialType.System_Object || target.TypeKind == TypeKind.Dynamic)
        {
            return Make(library, "Boxed", natural, Encode(library, value, enumType));
        }

        if (enumType is not null)
        {
            return null;
        }

        if (targetEnum is not null)
        {
            return value is 0 ? Encode(library, Values.Zero(number), targetEnum) : null;
        }

        return Values.Convert(value, number) is { } result ? Encode(library, result) : null;
    }

    /// <summary>How a constant looks in code.</summary>
    public static (SymbolDisplayPartKind Kind, string Text)? Display(TypeSymbol type)
    {
        if (Calculations.IsCalculation(type))
        {
            return Calculations.Display(type) is { } calculation ? (SymbolDisplayPartKind.NumericLiteral, calculation) : null;
        }

        if (type is NamedTypeSymbol { Name: "Boxed" or "Some", Arity: 2 } outer && IsInLibrary(outer) && Calculations.IsIn(outer))
        {
            return Display(Calculations.Arguments(outer)[1]);
        }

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

    public static NamedTypeSymbol Find(AssemblySymbol library, string name) =>
        library.GetTypeByMetadataName($"{Names.Namespace}.{name}") ?? throw new InvalidOperationException($"{library} has no type '{name}'.");

    public static NamedTypeSymbol Make(AssemblySymbol library, string name, params TypeSymbol[] arguments) =>
        Make(library, name, [.. arguments.Select(argument => TypeWithAnnotations.Create(argument))]);

    public static NamedTypeSymbol Make(AssemblySymbol library, string name, params ImmutableArray<TypeWithAnnotations> arguments) =>
        Find(library, $"{name}`{arguments.Length}").Construct(arguments, unbound: false);

    public static bool IsInLibrary(NamedTypeSymbol type) =>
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

    private static SpecialType TypeOf(object value)
    {
        TypeCode code = Values.TypeOf(value);
        return Codes.First(pair => pair.Value == code).Key;
    }
}

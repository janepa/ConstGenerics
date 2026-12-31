using System;
using System.Linq;
using JetBrains.ReSharper.Psi;
using JetBrains.ReSharper.Psi.Modules;
using JetBrains.ReSharper.Psi.Resolve;
using JetBrains.ReSharper.Psi.Util;

namespace ConstGenerics.Rider;

/// <summary>
/// Turns constants into the types of the runtime library that stand for them, and back. The same as <c>Constants.cs</c> of the
/// compiler extension, with the types of Rider's engine.
/// </summary>
internal static class Constants
{
    /// <summary>The value of the literal <c>null</c>, and of <c>default</c>. They only get a type once the parameter is known.</summary>
    public static readonly object Null = new Literal(), Default = new Literal();

    private sealed class Literal;

    /// <summary><c>IConst&lt;T&gt;</c>, or null if the project doesn't have the runtime library (yet).</summary>
    public static IDeclaredType? MakeInterface(IPsiModule module, IType type) => Make(module, "IConst", type);

    /// <summary>The type <c>T</c> of <c>IConst&lt;T&gt;</c>.</summary>
    public static bool IsInterface(IType? type, out IType value)
    {
        value = null!;
        return type is IDeclaredType declared && declared.GetTypeElement() is IInterface { ShortName: "IConst" } element && IsInLibrary(element)
            && (value = ArgumentsOf(declared, element).Single()) is not null;
    }

    /// <summary>The type that stands for a constant, or null if the project doesn't have the runtime library.</summary>
    /// <param name="enumType">The enum that the value belongs to, if any.</param>
    public static IDeclaredType? Encode(IPsiModule module, object value, IType? enumType = null)
    {
        if (value == Null || value == Default)
        {
            return Make(module, value == Null ? "NullLiteral" : "DefaultLiteral");
        }

        if (enumType is not null && enumType.IsEnumType())
        {
            return Make(module, "EnumConst", enumType, SystemType(module, Values.TypeOf(value)), Encode(module, value));
        }

        return value is decimal number
            ? Make(module, "Dec", [.. decimal.GetBits(number).Select(part => Encode(module, part))])
            : Make(module, value is string ? "Str" : Values.Structs[Values.TypeOf(value)], Digits(Values.ToDigits(value)));

        IType? Digits(string digits) => digits.Reverse().Aggregate(Make(module, "End"), (rest, digit) => Make(module, "Hex", Make(module, "D" + digit), rest));
    }

    /// <summary>Whether a type stands for a constant.</summary>
    public static bool IsConstant(IType? type) => TryDecode(type, out _, out _);

    /// <summary>The constant that a type stands for, and the enum that it belongs to, if any.</summary>
    public static bool TryDecode(IType? type, out object value, out IType? enumType)
    {
        enumType = null;
        value = null!;
        if (type is not IDeclaredType declared || declared.GetTypeElement() is not IStruct element || !IsInLibrary(element))
        {
            return false;
        }

        IType[] arguments = ArgumentsOf(declared, element);
        switch (element.ShortName)
        {
            case "NullLiteral":
                value = Null;
                return true;
            case "DefaultLiteral":
                value = Default;
                return true;
            case "Default" when arguments.Length == 1:
                value = arguments[0].IsReferenceType() || arguments[0].IsNullable() ? Null : Default;
                return true;
            case "Boxed" or "Some" when arguments.Length == 2:
                return TryDecode(arguments[1], out value, out enumType);
            case "EnumConst" when arguments.Length == 3:
                enumType = arguments[0];
                return TryDecode(arguments[2], out value, out _);
            case "Dec" when arguments.Length == 4:
                object?[] parts = [.. arguments.Select(argument => TryDecode(argument, out object part, out _) ? part : null)];
                if (parts.Any(part => part is not int))
                {
                    return false;
                }

                value = new decimal([.. parts.Cast<int>()]);
                return true;
        }

        if (arguments.Length != 1 || ReadDigits(arguments[0]) is not { } digits || Values.FromDigits(element.ShortName, digits) is not { } found)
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
    public static IType? ConvertTo(IPsiModule module, IType constant, IType target)
    {
        if (Calculations.IsCalculation(constant))
        {
            return Calculations.ConvertTo(module, constant, target);
        }

        if (!TryDecode(constant, out object value, out IType? enumType))
        {
            return null;
        }

        bool isNullable = target.IsNullable();
        if (value == Null)
        {
            return isNullable || target.IsReferenceType() ? Make(module, "Default", target) : null;
        }

        if (isNullable)
        {
            IType underlying = target.GetNullableUnderlyingType()!;
            return value == Default ? Make(module, "Default", target)
                : ConvertTo(module, constant, underlying) is { } converted ? Make(module, "Some", underlying, converted)
                : null;
        }

        // default of a number is 0: Container<int, default> and Container<int, 0> are the same type
        IType? targetEnum = target.IsEnumType() ? target : null;
        TypeCode number = CodeOf(targetEnum is null ? target : (targetEnum.GetTypeElement() as IEnum)?.GetUnderlyingType());
        if (value == Default)
        {
            return number == TypeCode.Decimal ? Encode(module, 0m)
                : Values.Structs.ContainsKey(number) ? Encode(module, Values.Zero(number), targetEnum)
                : Make(module, "Default", target);
        }

        IType natural = enumType ?? SystemType(module, Values.TypeOf(value));
        if (Equals(natural.GetTypeElement(), target.GetTypeElement()))
        {
            return Encode(module, value, enumType);
        }

        if (target.IsObject())
        {
            return Make(module, "Boxed", natural, Encode(module, value, enumType));
        }

        if (enumType is not null)
        {
            return null;
        }

        if (targetEnum is not null)
        {
            return value is 0 ? Encode(module, Values.Zero(number), targetEnum) : null;
        }

        return Values.Convert(value, number) is { } result ? Encode(module, result) : null;
    }

    public static TypeCode CodeOf(IType? type) =>
        type is IDeclaredType declared && declared.GetClrName().FullName is ['S', 'y', 's', 't', 'e', 'm', '.', .. var name] && Enum.TryParse(name, out TypeCode code)
            ? code
            : TypeCode.Empty;

    public static IDeclaredType SystemType(IPsiModule module, TypeCode code) => TypeFactory.CreateTypeByCLRName("System." + code, module);

    public static IDeclaredType? Make(IPsiModule module, string name, params IType?[] arguments)
    {
        string fullName = $"{Names.Namespace}.{name}{(arguments.Length == 0 ? "" : "`" + arguments.Length)}";
        return arguments.Contains(null) || TypeFactory.CreateTypeByCLRName(fullName, module).GetTypeElement() is not { } element ? null
            : TypeFactory.CreateType(element, EmptySubstitution.INSTANCE.Extend(element.TypeParameters, arguments!));
    }

    public static bool IsInLibrary(ITypeElement element) => element.GetContainingType() is null && element.GetContainingNamespace().QualifiedName == Names.Namespace;

    public static IType[] ArgumentsOf(IType type) => ArgumentsOf((IDeclaredType)type, type.GetTypeElement()!);

    private static IType[] ArgumentsOf(IDeclaredType type, ITypeElement element)
    {
        ISubstitution substitution = type.GetSubstitution();
        return [.. element.TypeParameters.Select(parameter => substitution[parameter])];
    }

    /// <summary>The digits that <c>Hex&lt;D1, Hex&lt;D9, End&gt;&gt;</c> stands for.</summary>
    private static string? ReadDigits(IType type)
    {
        string digits = "";
        while (type is IDeclaredType declared && declared.GetTypeElement() is IStruct { ShortName: "Hex" } element && ArgumentsOf(declared, element) is [var digit, var rest])
        {
            digits += digit.GetTypeElement()?.ShortName[1..];
            type = rest;
        }

        return type.GetTypeElement() is { ShortName: "End" } ? digits : null;
    }
}

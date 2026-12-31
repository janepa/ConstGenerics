using System;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Symbols;
using Calculation = ConstGenerics.Calculation<Microsoft.CodeAnalysis.CSharp.Symbols.TypeSymbol>;

namespace ConstGenerics;

/// <summary>
/// The <c>Rows + 1</c> of <c>Matrix&lt;Rows + 1, Columns&gt;</c>. To C# it is the type <c>Binary&lt;…, Rows, Int&lt;…&gt;&gt;</c> of the
/// runtime library, which becomes the constant <c>3</c> as soon as <c>Rows</c> is known to be 2.
/// </summary>
internal static class Calculations
{
    /// <summary>Whether there can be any in this process, because there have been const generics. If not, there is no need to look for them.</summary>
    public static bool Exist { get; set; }

    public static bool IsCalculation(TypeSymbol? type) =>
        Exist && type is NamedTypeSymbol { Name: "Binary" or "Cast" or "Choice", Arity: 3 or 4 or 5 } named && Constants.IsInLibrary(named);

    /// <summary>
    /// Whether a type is or has one that .NET doesn't know, such as <c>List&lt;Matrix&lt;Rows + 1, Columns&gt;&gt;</c>. It knows those
    /// with an extra parameter: see <see cref="ExtraParameters"/>.
    /// </summary>
    public static bool IsIn(TypeSymbol? type) => Exist && Any(type, ExtraParameters.IsUnknown);

    /// <summary>Whether a type or one in it is what is asked for. This doesn't look into calculations.</summary>
    public static bool Any(TypeSymbol? type, Func<TypeSymbol, bool> isMatch)
    {
        if (type is null || isMatch(type))
        {
            return type is not null;
        }

        return type switch
        {
            NamedTypeSymbol named when !IsCalculation(named) => Any(named.ContainingType, isMatch) || named.TypeArgumentsWithAnnotationsNoUseSiteDiagnostics.Any(argument => Any(argument.Type, isMatch)),
            ArrayTypeSymbol array => Any(array.ElementType, isMatch),
            PointerTypeSymbol pointer => Any(pointer.PointedAtType, isMatch),
            FunctionPointerTypeSymbol { Signature: var signature } => Any(signature.ReturnType, isMatch) || signature.Parameters.Any(parameter => Any(parameter.Type, isMatch)),
            _ => false,
        };
    }

    /// <summary>The type of the result, such as <c>int</c>.</summary>
    public static TypeSymbol TypeOf(TypeSymbol calculation) => Arguments(calculation)[calculation.Name == "Choice" ? 0 : 1];

    public static TypeSymbol[] Arguments(TypeSymbol type) =>
        [.. ((NamedTypeSymbol)type).TypeArgumentsWithAnnotationsNoUseSiteDiagnostics.Select(argument => argument.Type)];

    /// <summary>What a type stands for: a parameter, a constant or a calculation. Null if it's none of them.</summary>
    /// <param name="valueType">The type of its value, such as <c>int</c>.</param>
    /// <param name="replace">What to do with each parameter first.</param>
    public static Calculation? Read(TypeSymbol type, TypeSymbol valueType, Func<TypeParameterSymbol, TypeSymbol, Calculation?>? replace = null)
    {
        TypeCode code = Constants.CodeOf(valueType);
        if (code == TypeCode.Empty)
        {
            return null;
        }

        if (type is TypeParameterSymbol parameter)
        {
            return replace?.Invoke(parameter, valueType) ?? new Calculation.Parameter(parameter, parameter.Name, OrderOf(parameter), valueType, code);
        }

        if (!IsCalculation(type))
        {
            return Constants.TryDecode(type, out object value, out _) && Type.GetTypeCode(value.GetType()) == code
                ? new Calculation.Constant(value, valueType, code) { Text = Constants.Display(type)?.Text }
                : null;
        }

        TypeSymbol[] arguments = Arguments(type);
        switch (type.Name)
        {
            case "Binary":
                return Read(arguments[3], arguments[0], replace) is { } left && Read(arguments[4], arguments[0], replace) is { } right && Constants.TryDecode(arguments[2], out object operation, out _)
                    ? Calculation.Create((Operator)operation, left, right, valueType, code)
                    : null;
            case "Cast":
                return Read(arguments[2], arguments[0], replace) is { } operand ? Calculation.Cast(operand, valueType, code) : null;
            default:
                return Read(arguments[1], type.ContainingAssembly.GetSpecialType(SpecialType.System_Boolean), replace) is { } condition
                    && Read(arguments[2], valueType, replace) is { } whenTrue
                    && Read(arguments[3], valueType, replace) is { } whenFalse
                    ? Calculation.Choose(condition, whenTrue, whenFalse)
                    : null;
        }

        // The same for the N of a method and that of the one that overrides it.
        static string OrderOf(TypeParameterSymbol parameter)
        {
            int depth = 0;
            for (Symbol? container = parameter.TypeParameterKind == TypeParameterKind.Cref ? null : parameter.ContainingSymbol; container is not null and not NamespaceSymbol; container = container.ContainingSymbol)
            {
                depth++;
            }

            return $"{depth:D2}.{parameter.Ordinal:D3}.{parameter.Name}";
        }
    }

    /// <summary>The type that stands for it.</summary>
    public static TypeSymbol Write(AssemblySymbol library, Calculation calculation)
    {
        switch (calculation)
        {
            case Calculation.Parameter parameter:
                return (TypeSymbol)parameter.Symbol;
            case Calculation.Constant constant:
                return Constants.Encode(library, constant.Value, constant.Type);
        }

        Exist = true;
        return calculation switch
        {
            Calculation.Binary binary => Constants.Make(
                library, "Binary", binary.Left.Type, binary.Type, Constants.Encode(library, (int)binary.Operation), Write(library, binary.Left), Write(library, binary.Right)),
            Calculation.Conversion conversion => Constants.Make(library, "Cast", conversion.Operand.Type, conversion.Type, Write(library, conversion.Operand)),
            Calculation.Choice choice => Constants.Make(
                library, "Choice", choice.Type, Write(library, choice.Condition), Write(library, choice.WhenTrue), Write(library, choice.WhenFalse)),
            _ => throw new InvalidOperationException($"'{calculation}' is not a calculation."),
        };
    }

    /// <summary>
    /// The type that stands for a calculation as a value of the parameter's type, or null if C# has no implicit conversion.
    /// </summary>
    public static TypeSymbol? ConvertTo(AssemblySymbol library, TypeSymbol calculation, TypeSymbol target)
    {
        TypeSymbol type = TypeOf(calculation);
        if (TypeSymbol.Equals(type, target, TypeCompareKind.AllIgnoreOptions))
        {
            return calculation;
        }

        if (target.IsNullableType())
        {
            TypeSymbol underlying = target.GetNullableUnderlyingType();
            return ConvertTo(library, calculation, underlying) is { } converted ? Constants.Make(library, "Some", underlying, converted) : null;
        }

        if (target.SpecialType == SpecialType.System_Object || target.TypeKind == TypeKind.Dynamic)
        {
            return Constants.Make(library, "Boxed", type, calculation);
        }

        return type.TypeKind != TypeKind.Enum && target.TypeKind != TypeKind.Enum && Values.Converts(Constants.CodeOf(type), Constants.CodeOf(target))
            && Read(calculation, type) is { } read
            ? Write(library, Calculation.Cast(read, target, Constants.CodeOf(target)))
            : null;
    }

    /// <summary>How it looks in code.</summary>
    public static string? Display(TypeSymbol calculation) => Read(calculation, TypeOf(calculation))?.ToString();

    /// <summary>The same with other types for its parameters, or null if one of them is no constant.</summary>
    public static TypeSymbol? Substitute(TypeSymbol calculation, AbstractTypeMap map)
    {
        TypeSymbol type = map.SubstituteType(TypeOf(calculation)).Type;

        // In a hidden method, each calculation has a type parameter.
        HiddenMethod? method = HiddenMethod.Find(map);
        return Read(calculation, type, Replace) is not { } result ? null
            : result is Calculation.Constant or Calculation.Parameter ? Write(calculation.ContainingAssembly, result)
            : method?.GetParameter(result) ?? Write(calculation.ContainingAssembly, result);

        Calculation? Replace(TypeParameterSymbol parameter, TypeSymbol valueType) =>
            map.SubstituteType(parameter).Type is var other && !ReferenceEquals(other, parameter) ? Read(other, valueType, (inner, _) => Expand(inner)) : null;

        Calculation? Expand(TypeParameterSymbol parameter)
        {
            HiddenMethod? owner = HiddenMethod.Find(parameter);
            method ??= owner;
            return owner?.GetCalculation(parameter);
        }
    }

    // ---- From the code

    /// <summary>What an expression calculates if it only consists of constants and parameters, or null.</summary>
    /// <param name="library">The runtime library.</param>
    /// <param name="findConstant">For a <c>const</c> with a value such as <c>N + 1</c>, the type that stands for it.</param>
    public static Calculation? FromExpression(AssemblySymbol library, BoundExpression expression, Func<Symbol, TypeSymbol?> findConstant)
    {
        return Convert(expression);

        Calculation? Convert(BoundExpression node)
        {
            if (node.Type is not { } type || Constants.CodeOf(type) is var code && code == TypeCode.Empty)
            {
                return null;
            }

            if (node.ConstantValueOpt is { } constant)
            {
                return constant.IsBad || constant.Value is not { } value ? null : MakeConstant(value, type, code);
            }

            switch (node)
            {
                case BoundPropertyAccess property when Patches.IsParameterValue(property):
                    return Read(property.ReceiverOpt!.Type!, type);
                case BoundLocal { LocalSymbol: { IsConst: true } local }:
                    return findConstant(local) is { } found ? Read(found, type) : null;
                case BoundFieldAccess { FieldSymbol: { IsConst: true } field }:
                    return findConstant(field) is { } stored ? Read(stored, type) : null;
                case BoundConversion { Conversion.Kind: ConversionKind.Identity } conversion:
                    return Convert(conversion.Operand);
                case BoundConversion { Conversion.Kind: ConversionKind.ImplicitNumeric or ConversionKind.ExplicitNumeric or ConversionKind.ExplicitEnumeration or ConversionKind.ImplicitConstant } conversion:
                    return Convert(conversion.Operand) is { } operand ? CastTo(operand, type) : null;
                case BoundConditionalOperator { IsRef: false } choice:
                    return Convert(choice.Condition) is { } condition && Convert(choice.Consequence) is { } whenTrue && Convert(choice.Alternative) is { } whenFalse
                        ? Calculation.Choose(condition, whenTrue, whenFalse)
                        : null;
                case BoundUnaryOperator { MethodOpt: null } unary when !unary.OperatorKind.IsLifted():
                    return Convert(unary.Operand) is { } only ? ConvertUnary(unary.OperatorKind.Operator(), only) : null;
                case BoundBinaryOperator { BinaryOperatorMethod: null } binary when !binary.OperatorKind.IsLifted():
                    return Convert(binary.Left) is { } left && Convert(binary.Right) is { } right ? ConvertBinary(binary.OperatorKind.Operator(), binary.OperatorKind.IsLogical(), left, right, type) : null;
                default:
                    return null;
            }
        }

        Calculation MakeConstant(object value, TypeSymbol type, TypeCode code) =>
            new Calculation.Constant(value, type, code) { Text = Constants.Display(Constants.Encode(library, value, type))?.Text };

        static Calculation CastTo(Calculation operand, TypeSymbol type) => TypeSymbol.Equals(operand.Type, type, TypeCompareKind.AllIgnoreOptions) ? operand : Calculation.Cast(operand, type, Constants.CodeOf(type));

        Calculation? ConvertUnary(UnaryOperatorKind operation, Calculation operand)
        {
            Calculation Number(int number) => MakeConstant(Arithmetic.Cast(number, operand.Code)!, operand.Type, operand.Code);

            bool isReal = operand.Code is TypeCode.Single or TypeCode.Double;
            return operation switch
            {
                UnaryOperatorKind.UnaryPlus => operand,
                UnaryOperatorKind.UnaryMinus when isReal => Calculation.Create(Operator.Multiply, operand, Number(-1), operand.Type, operand.Code), // 0 - 0 has another sign
                UnaryOperatorKind.UnaryMinus => Calculation.Create(Operator.Subtract, Number(0), operand, operand.Type, operand.Code),
                UnaryOperatorKind.LogicalNegation => Calculation.Create(Operator.Equal, operand, MakeConstant(false, operand.Type, operand.Code), operand.Type, operand.Code),
                UnaryOperatorKind.BitwiseComplement when operand.Type.TypeKind != TypeKind.Enum =>
                    Calculation.Create(Operator.Xor, operand, operand.Code is TypeCode.UInt32 ? MakeConstant(uint.MaxValue, operand.Type, operand.Code) : operand.Code is TypeCode.UInt64 ? MakeConstant(ulong.MaxValue, operand.Type, operand.Code) : Number(-1), operand.Type, operand.Code),
                _ => null,
            };
        }

        Calculation? ConvertBinary(BinaryOperatorKind kind, bool isLogical, Calculation left, Calculation right, TypeSymbol type)
        {
            if (isLogical)
            {
                Calculation known = MakeConstant(kind == BinaryOperatorKind.Or, type, TypeCode.Boolean);
                return kind == BinaryOperatorKind.Or ? Calculation.Choose(left, known, right) : Calculation.Choose(left, right, known);
            }

            Operator operation = kind switch
            {
                BinaryOperatorKind.Addition => Operator.Add,
                BinaryOperatorKind.Subtraction => Operator.Subtract,
                BinaryOperatorKind.Multiplication => Operator.Multiply,
                BinaryOperatorKind.Division => Operator.Divide,
                BinaryOperatorKind.Remainder => Operator.Remainder,
                BinaryOperatorKind.LeftShift => Operator.ShiftLeft,
                BinaryOperatorKind.RightShift => Operator.ShiftRight,
                BinaryOperatorKind.UnsignedRightShift => Operator.UnsignedShiftRight,
                BinaryOperatorKind.And => Operator.And,
                BinaryOperatorKind.Or => Operator.Or,
                BinaryOperatorKind.Xor => Operator.Xor,
                BinaryOperatorKind.Equal => Operator.Equal,
                BinaryOperatorKind.NotEqual => Operator.NotEqual,
                BinaryOperatorKind.LessThan => Operator.Less,
                BinaryOperatorKind.LessThanOrEqual => Operator.LessOrEqual,
                BinaryOperatorKind.GreaterThan => Operator.Greater,
                BinaryOperatorKind.GreaterThanOrEqual => Operator.GreaterOrEqual,
                _ => 0,
            };
            if (operation is Operator.ShiftLeft or Operator.ShiftRight or Operator.UnsignedShiftRight)
            {
                // The distance is an int. The bits that C# ignores could make it too large for the other type.
                int bits = left.Code is TypeCode.Int64 or TypeCode.UInt64 ? 63 : 31;
                right = CastTo(Calculation.Create(Operator.And, right, MakeConstant(bits, right.Type, right.Code), right.Type, right.Code), left.Type);
            }

            // Mode.Fast | Mode.Safe, and Mode.Fast + 1: with the numbers below them
            left = WithoutEnum(left);
            right = WithoutEnum(right);
            if (operation == 0 || left.Code != right.Code)
            {
                return null;
            }

            if (type.TypeKind != TypeKind.Enum)
            {
                return Calculation.Create(operation, left, right, type, Constants.CodeOf(type));
            }

            return CastTo(Calculation.Create(operation, left, right, left.Type, left.Code), type);
        }

        static Calculation WithoutEnum(Calculation operand) => operand.Type.GetEnumUnderlyingType() is { } underlying ? CastTo(operand, underlying) : operand;
    }
}

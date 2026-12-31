using System;
using System.Linq;
using JetBrains.Metadata.Reader.API;
using JetBrains.ReSharper.Psi;
using JetBrains.ReSharper.Psi.CSharp;
using JetBrains.ReSharper.Psi.CSharp.Parsing;
using JetBrains.ReSharper.Psi.CSharp.Tree;
using JetBrains.ReSharper.Psi.Modules;
using JetBrains.ReSharper.Psi.Parsing;
using JetBrains.ReSharper.Psi.Resolve;
using JetBrains.ReSharper.Psi.Tree;
using JetBrains.ReSharper.Psi.Util;
using Calculation = ConstGenerics.Calculation<JetBrains.ReSharper.Psi.IType>;

namespace ConstGenerics.Rider;

/// <summary>
/// The <c>Rows + 1</c> of <c>Matrix&lt;Rows + 1, Columns&gt;</c>. The same as <c>Calculations.cs</c> of the compiler extension, with
/// the types of Rider's engine.
/// </summary>
internal static class Calculations
{
    /// <summary>Whether a type is <c>Binary&lt;…&gt;</c>, <c>Cast&lt;…&gt;</c> or <c>Choice&lt;…&gt;</c> of the runtime library.</summary>
    public static bool IsCalculation(IType? type) =>
        type is IDeclaredType declared && declared.GetTypeElement() is IStruct { ShortName: "Binary" or "Cast" or "Choice", TypeParameters.Count: 3 or 4 or 5 } element && Constants.IsInLibrary(element);

    /// <summary>The type of the result, such as <c>int</c>.</summary>
    public static IType TypeOf(IType calculation) => Constants.ArgumentsOf(calculation)[calculation.GetTypeElement()!.ShortName == "Choice" ? 0 : 1];

    /// <summary>What a type stands for: a parameter, a constant or a calculation. Null if it's none of them.</summary>
    /// <param name="valueType">The type of its value, such as <c>int</c>.</param>
    public static Calculation? Read(IType type, IType valueType)
    {
        TypeCode code = CodeOf(valueType);
        if (code == TypeCode.Empty)
        {
            return null;
        }

        if (type.GetTypeElement() is ITypeParameter parameter)
        {
            return new Calculation.Parameter(type, parameter.ShortName, OrderOf(parameter), valueType, code);
        }

        // To compare methods, Rider replaces their type parameters with this type.
        if (type.WithNullableAnnotation(NullableAnnotation.Unknown) is EqualitySubstitutionTypeParameterType { myTypeParameter: var compared, myIndex: var index })
        {
            return new Calculation.Parameter(type, compared.ShortName, $"99.{index:D3}", valueType, code);
        }

        if (!IsCalculation(type))
        {
            return Constants.TryDecode(type, out object value, out IType? enumType) && Type.GetTypeCode(value.GetType()) == code ? MakeConstant(value, enumType ?? valueType, code) : null;
        }

        IType[] arguments = Constants.ArgumentsOf(type);
        switch (type.GetTypeElement()!.ShortName)
        {
            case "Binary":
                return Read(arguments[3], arguments[0]) is { } left && Read(arguments[4], arguments[0]) is { } right && Constants.TryDecode(arguments[2], out object operation, out _)
                    ? Calculation.Create((Operator)operation, left, right, valueType, code)
                    : null;
            case "Cast":
                return Read(arguments[2], arguments[0]) is { } operand ? Calculation.Cast(operand, valueType, code) : null;
            default:
                return Read(arguments[1], type.Module.GetPredefinedType().Bool) is { } condition && Read(arguments[2], valueType) is { } whenTrue && Read(arguments[3], valueType) is { } whenFalse
                    ? Calculation.Choose(condition, whenTrue, whenFalse)
                    : null;
        }
    }

    /// <summary>The type that stands for it, or null if the project doesn't have the runtime library.</summary>
    public static IType? Write(IPsiModule module, Calculation calculation) => calculation switch
    {
        Calculation.Parameter parameter => (IType)parameter.Symbol,
        Calculation.Constant constant => Constants.Encode(module, constant.Value, constant.Type),
        Calculation.Binary binary => Constants.Make(
            module, "Binary", binary.Left.Type, binary.Type, Constants.Encode(module, (int)binary.Operation), Write(module, binary.Left), Write(module, binary.Right)),
        Calculation.Conversion conversion => Constants.Make(module, "Cast", conversion.Operand.Type, conversion.Type, Write(module, conversion.Operand)),
        Calculation.Choice choice => Constants.Make(module, "Choice", choice.Type, Write(module, choice.Condition), Write(module, choice.WhenTrue), Write(module, choice.WhenFalse)),
        _ => null,
    };

    /// <summary>The type that stands for a calculation as a value of the parameter's type, or null if C# has no implicit conversion.</summary>
    public static IType? ConvertTo(IPsiModule module, IType calculation, IType target)
    {
        IType type = TypeOf(calculation);
        if (Equals(type.GetTypeElement(), target.GetTypeElement()))
        {
            return calculation;
        }

        if (target.IsNullable())
        {
            IType underlying = target.GetNullableUnderlyingType()!;
            return ConvertTo(module, calculation, underlying) is { } converted ? Constants.Make(module, "Some", underlying, converted) : null;
        }

        if (target.IsObject())
        {
            return Constants.Make(module, "Boxed", type, calculation);
        }

        return !type.IsEnumType() && !target.IsEnumType() && Values.Converts(CodeOf(type), CodeOf(target)) && Read(calculation, type) is { } read
            ? Write(module, Calculation.Cast(read, target, CodeOf(target)))
            : null;
    }

    /// <summary>Whether it surely has no result, such as <c>Rows / 0</c>.</summary>
    public static bool IsImpossible(IType calculation) => Read(calculation, TypeOf(calculation)) is { IsImpossible: true };

    /// <summary>How it looks in code.</summary>
    public static string? Display(IType calculation) => Read(calculation, TypeOf(calculation))?.ToString();

    /// <summary>
    /// What an expression calculates if it only consists of constants and parameters, or null. Rider's engine calculates
    /// those that only have constants by itself.
    /// </summary>
    public static Calculation? FromExpression(ICSharpExpression? expression)
    {
        if (expression is IParenthesizedExpression { Expression: var inner })
        {
            return FromExpression(inner);
        }

        if (expression is null)
        {
            return null;
        }

        IType type = expression.Type();
        if (CodeOf(type) is var code && code == TypeCode.Empty)
        {
            return null;
        }

        ConstantValue constant = expression.ConstantValue;
        if (!constant.IsErrorOrNonCompileTimeConstantValue())
        {
            return constant.Value is { } value && Type.GetTypeCode(value.GetType()) == code ? MakeConstant(value, type, code) : null;
        }

        switch (expression)
        {
            case IReferenceExpression reference when EnginePatches.FindValueType(reference) is not null:
                return Read(TypeFactory.CreateType((ITypeParameter)reference.Reference.Resolve().DeclaredElement!), type);
            case IReferenceExpression reference:
                IResolveResult found = reference.Reference.Resolve().Result;
                return FromConstant(found.DeclaredElement, found.Substitution, reference.GetPsiModule());
            case ICastExpression cast:
                return FromExpression(cast.Op) is { } operand ? CastTo(operand, type) : null;
            case IConditionalTernaryExpression { IsRefConditional: false } choice:
                return FromExpression(choice.ConditionOperand) is { } condition && FromExpression(choice.ThenResult) is { } whenTrue && FromExpression(choice.ElseResult) is { } whenFalse
                    ? Calculation.Choose(condition, CastTo(whenTrue, type), CastTo(whenFalse, type))
                    : null;
            case IUnaryOperatorExpression unary:
                return FromExpression(unary.Operand) is { } only ? ConvertUnary(unary.UnaryOperatorType, unary.UnaryOperatorType == UnaryOperatorType.EXCL ? only : CastTo(only, type)) : null;
            case IBinaryExpression binary:
                return FromExpression(binary.LeftOperand) is { } left && FromExpression(binary.RightOperand) is { } right ? ConvertBinary(binary, left, right, type) : null;
            default:
                return null;
        }
    }

    /// <summary>The value of a <c>const</c> that contains parameters: <c>const int Next = N + 1;</c></summary>
    /// <param name="substitution">For <c>Box&lt;5&gt;.Next</c>, that <c>N</c> is 5.</param>
    public static Calculation? FromConstant(IDeclaredElement? element, ISubstitution substitution, IPsiModule module)
    {
        (ICSharpExpression? value, IType? type) = element?.GetDeclarations().FirstOrDefault() switch
        {
            IConstantDeclaration { ValueExpression: var expression, DeclaredElement.Type: var fieldType } => (expression, fieldType),
            ILocalConstantDeclaration { ValueExpression: var expression, DeclaredElement.Type: var localType } => (expression, localType),
            _ => default,
        };
        if (value is null || type is null || CodeOf(type) == TypeCode.Empty || FromExpression(value) is not { } calculation || Write(module, CastTo(calculation, type)) is not { } written)
        {
            return null;
        }

        return Read(substitution.Apply(written), type);
    }

    private static Calculation CastTo(Calculation operand, IType type) =>
        Equals(operand.Type.GetTypeElement(), type.GetTypeElement()) ? operand : Calculation.Cast(operand, type, CodeOf(type));

    private static Calculation MakeConstant(object value, IType type, TypeCode code) =>
        new Calculation.Constant(value, type, code) { Text = ConstantText.Of(value, type.IsEnumType() ? type : null) };

    private static Calculation? ConvertUnary(UnaryOperatorType operation, Calculation operand)
    {
        Calculation Number(object number) => MakeConstant(Arithmetic.Cast(number, operand.Code)!, operand.Type, operand.Code);

        return operation switch
        {
            UnaryOperatorType.PLUS => operand,
            UnaryOperatorType.MINUS when operand.Code is TypeCode.Single or TypeCode.Double => Calculation.Create(Operator.Multiply, operand, Number(-1), operand.Type, operand.Code),
            UnaryOperatorType.MINUS => Calculation.Create(Operator.Subtract, Number(0), operand, operand.Type, operand.Code),
            UnaryOperatorType.EXCL => Calculation.Create(Operator.Equal, operand, MakeConstant(false, operand.Type, operand.Code), operand.Type, operand.Code),
            UnaryOperatorType.TILDE when !operand.Type.IsEnumType() => Calculation.Create(
                Operator.Xor, operand, operand.Code switch { TypeCode.UInt32 => Number(uint.MaxValue), TypeCode.UInt64 => Number(ulong.MaxValue), _ => Number(-1) }, operand.Type, operand.Code),
            _ => null,
        };
    }

    private static Calculation? ConvertBinary(IBinaryExpression expression, Calculation left, Calculation right, IType type)
    {
        TokenNodeType? sign = expression.OperatorSign?.GetTokenType();
        if (sign == CSharpTokenType.ANDAND || sign == CSharpTokenType.OROR)
        {
            Calculation known = MakeConstant(sign == CSharpTokenType.OROR, type, TypeCode.Boolean);
            return sign == CSharpTokenType.OROR ? Calculation.Choose(left, known, right) : Calculation.Choose(left, right, known);
        }

        Operator operation =
            sign == CSharpTokenType.PLUS ? Operator.Add
            : sign == CSharpTokenType.MINUS ? Operator.Subtract
            : sign == CSharpTokenType.ASTERISK ? Operator.Multiply
            : sign == CSharpTokenType.DIV ? Operator.Divide
            : sign == CSharpTokenType.PERC ? Operator.Remainder
            : sign == CSharpTokenType.LTLT ? Operator.ShiftLeft
            : sign == CSharpTokenType.GTGT ? Operator.ShiftRight
            : sign == CSharpTokenType.GTGTGT ? Operator.UnsignedShiftRight
            : sign == CSharpTokenType.AND ? Operator.And
            : sign == CSharpTokenType.OR ? Operator.Or
            : sign == CSharpTokenType.XOR ? Operator.Xor
            : sign == CSharpTokenType.EQEQ ? Operator.Equal
            : sign == CSharpTokenType.NE ? Operator.NotEqual
            : sign == CSharpTokenType.LT ? Operator.Less
            : sign == CSharpTokenType.LE ? Operator.LessOrEqual
            : sign == CSharpTokenType.GT ? Operator.Greater
            : sign == CSharpTokenType.GE ? Operator.GreaterOrEqual
            : 0;
        if (operation is Operator.ShiftLeft or Operator.ShiftRight or Operator.UnsignedShiftRight)
        {
            // The distance is an int. The bits that C# ignores could make it too large for the other type.
            left = CastTo(left, type);
            int bits = left.Code is TypeCode.Int64 or TypeCode.UInt64 ? 63 : 31;
            right = CastTo(Calculation.Create(Operator.And, right, MakeConstant(bits, right.Type, right.Code), right.Type, right.Code), left.Type);
        }

        // Mode.Fast | Mode.Safe, and Mode.Fast + 1: with the numbers below them
        left = WithoutEnum(left);
        right = WithoutEnum(right);
        TypeCode code = Promote(left, right);
        if (operation == 0 || code == TypeCode.Empty)
        {
            return null;
        }

        IType operandType = left.Code == code ? left.Type : right.Code == code ? right.Type : Constants.SystemType(expression.GetPsiModule(), code);
        left = CastTo(left, operandType);
        right = CastTo(right, operandType);
        return type.IsEnumType()
            ? CastTo(Calculation.Create(operation, left, right, operandType, code), type)
            : Calculation.Create(operation, left, right, type, CodeOf(type));
    }

    /// <summary>The type that C# calculates with: <c>byte + byte</c> is an <c>int</c>, and <c>int + long</c> a <c>long</c>.</summary>
    private static TypeCode Promote(Calculation left, Calculation right)
    {
        TypeCode a = left.Code, b = right.Code;
        if (a is TypeCode.Boolean or TypeCode.String || b is TypeCode.Boolean or TypeCode.String)
        {
            return a == b ? a : TypeCode.Empty;
        }

        foreach (TypeCode code in new[] { TypeCode.Decimal, TypeCode.Double, TypeCode.Single })
        {
            if (a == code || b == code)
            {
                return code;
            }
        }

        if (a == TypeCode.UInt64 || b == TypeCode.UInt64)
        {
            return TypeCode.UInt64;
        }

        if (a == TypeCode.Int64 || b == TypeCode.Int64)
        {
            return TypeCode.Int64;
        }

        if (a == TypeCode.UInt32 || b == TypeCode.UInt32)
        {
            return IsUnsigned(left) && IsUnsigned(right) ? TypeCode.UInt32 : TypeCode.Int64;
        }

        return TypeCode.Int32;

        // The 1 in N + 1 becomes a uint if N is one.
        static bool IsUnsigned(Calculation operand) =>
            operand.Code is TypeCode.UInt32 or TypeCode.UInt16 or TypeCode.Byte or TypeCode.Char || operand is Calculation.Constant { Value: int and >= 0 };
    }

    private static Calculation WithoutEnum(Calculation operand) =>
        operand.Type.GetTypeElement() is IEnum element ? CastTo(operand, element.GetUnderlyingType()) : operand;

    private static TypeCode CodeOf(IType type) => Constants.CodeOf(type.GetTypeElement() is IEnum element ? element.GetUnderlyingType() : type);

    /// <summary>The same for the <c>N</c> of a method and that of the one that overrides it.</summary>
    private static string OrderOf(ITypeParameter parameter)
    {
        int depth = parameter.OwnerType is null ? 1 : 0;
        ITypeElement? container = parameter.OwnerType ?? parameter.OwnerFunction?.GetContainingType();
        while (container is not null)
        {
            depth++;
            container = container.GetContainingType();
        }

        return $"{depth:D2}.{parameter.Index:D3}.{parameter.ShortName}";
    }
}

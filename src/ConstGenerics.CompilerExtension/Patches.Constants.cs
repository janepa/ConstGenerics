using System;
using System.Linq;
using System.Runtime.CompilerServices;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Symbols;
using Calculation = ConstGenerics.Calculation<Microsoft.CodeAnalysis.CSharp.Symbols.TypeSymbol>;

namespace ConstGenerics;

// N as a constant: const int Next = N + 1;
internal static partial class Patches
{
    /// <summary>For each <c>const</c> with a value that isn't known yet, the type that stands for it.</summary>
    private static readonly ConditionalWeakTable<Symbol, TypeSymbol> UnknownConstants = new();

    /// <summary>Instead of the error that <c>N + 1</c> is not a constant. The <c>const</c> has no value for C# then.</summary>
    private static bool KeepCalculation(BoundExpression boundValue, Symbol thisSymbol, ref ConstantValue? __result)
    {
        if (boundValue.HasAnyErrors
            || boundValue.ConstantValueOpt is not null
            || thisSymbol is not (LocalSymbol or FieldSymbol { ContainingType.TypeKind: not TypeKind.Enum, Type.SpecialType: not SpecialType.System_Decimal }) // to .NET, a const decimal is an attribute with its value
            || Constants.FindLibrary(thisSymbol.DeclaringCompilation) is not { } library
            || Calculations.FromExpression(library, boundValue, FindConstant) is not { } calculation)
        {
            return true;
        }

        UnknownConstants.GetValue(thisSymbol, _ => Calculations.Write(library, calculation));
        __result = null;
        return false;
    }

    internal static TypeSymbol? FindUnknownConstant(FieldSymbol field) => FindConstant(field);

    /// <summary>The type that stands for such a <c>const</c>. For <c>Parser&lt;5&gt;.Next</c>, that is the constant 6.</summary>
    internal static TypeSymbol? FindConstant(Symbol constant)
    {
        switch (constant)
        {
            case LocalSymbol local:
                return UnknownConstants.TryGetValue(local, out TypeSymbol? type) ? type : null;
            case FieldSymbol { IsConst: true } field when field.GetConstantValue(ConstantFieldsInProgress.Empty, earlyDecodingWellKnownAttributes: false) is null:
                return !UnknownConstants.TryGetValue(field.OriginalDefinition, out TypeSymbol? found) ? null
                    : field.ContainingType.TypeSubstitution is { } map ? map.SubstituteType(found).Type
                    : found;
            default:
                return null;
        }
    }

    /// <summary>Compiles the use of such a <c>const</c> as its value: <c>Next</c> as <c>N.Value + 1</c>.</summary>
    private static void ReadConstant(LocalRewriter __instance, ref BoundExpression node)
    {
        Symbol? constant = node switch
        {
            BoundLocal { LocalSymbol: { IsConst: true } local } => local,
            BoundFieldAccess { FieldSymbol: { IsConst: true } field } => field,
            _ => null,
        };
        if (constant is not null && node.ConstantValueOpt is null && FindConstant(constant) is { } type && Calculations.Read(type, node.Type!) is { } calculation)
        {
            node = MakeExpression(node.Syntax, __instance._compilation, calculation);
        }
    }

    /// <summary>The declaration of a <c>const</c> compiles to nothing.</summary>
    private static bool LeaveOutConstant(LocalSymbol localSymbol, ref BoundStatement? __result)
    {
        if (!localSymbol.IsConst || FindConstant(localSymbol) is null)
        {
            return true;
        }

        __result = null;
        return false;
    }

    /// <summary>The code of a calculation. Like constants in C#, it is checked for overflow.</summary>
    private static BoundExpression MakeExpression(SyntaxNode syntax, CSharpCompilation compilation, Calculation calculation)
    {
        TypeSymbol type = calculation.Type;
        BoundExpression result = calculation switch
        {
            Calculation.Constant constant => BoundNodes.Make<BoundLiteral>(syntax, ConstantValue.Create(constant.Value, ConstantValue.GetDiscriminator(type.EnumUnderlyingTypeOrSelf().SpecialType)), type),
            Calculation.Parameter parameter => ReadValue(syntax, compilation, (TypeSymbol)parameter.Symbol, type),
            Calculation.Conversion conversion => BoundNodes.Make<BoundConversion>(
                syntax, MakeExpression(syntax, compilation, conversion.Operand),
                type.TypeKind == TypeKind.Enum || conversion.Operand.Type.TypeKind == TypeKind.Enum ? Conversion.ExplicitEnumeration : Conversion.ExplicitNumeric,
                /* isBaseConversion: */ false, /* checked: */ true, /* explicitCastInCode: */ true, /* constantValueOpt: */ null, /* conversionGroupOpt: */ null, default(InConversionGroupFlags), type),
            Calculation.Choice choice => BoundNodes.Make<BoundConditionalOperator>(
                syntax, /* isRef: */ false, MakeExpression(syntax, compilation, choice.Condition), MakeExpression(syntax, compilation, choice.WhenTrue), MakeExpression(syntax, compilation, choice.WhenFalse),
                /* constantValueOpt: */ null, type, /* wasTargetTyped: */ false, type),
            Calculation.Binary binary => MakeBinary(binary),
            _ => throw new InvalidOperationException($"'{calculation}' has no code."),
        };
        result.WasCompilerGenerated = true;
        return result;

        BoundExpression MakeBinary(Calculation.Binary binary)
        {
            BinaryOperatorKind operation = binary.Operation switch
            {
                Operator.Add when binary.Code == TypeCode.String => BinaryOperatorKind.Addition,
                Operator.Add => BinaryOperatorKind.Addition | BinaryOperatorKind.Checked,
                Operator.Subtract => BinaryOperatorKind.Subtraction | BinaryOperatorKind.Checked,
                Operator.Multiply => BinaryOperatorKind.Multiplication | BinaryOperatorKind.Checked,
                Operator.Divide => BinaryOperatorKind.Division,
                Operator.Remainder => BinaryOperatorKind.Remainder,
                Operator.ShiftLeft => BinaryOperatorKind.LeftShift,
                Operator.ShiftRight => BinaryOperatorKind.RightShift,
                Operator.UnsignedShiftRight => BinaryOperatorKind.UnsignedRightShift,
                Operator.And => BinaryOperatorKind.And,
                Operator.Or => BinaryOperatorKind.Or,
                Operator.Xor => BinaryOperatorKind.Xor,
                Operator.Equal => BinaryOperatorKind.Equal,
                Operator.NotEqual => BinaryOperatorKind.NotEqual,
                Operator.Less => BinaryOperatorKind.LessThan,
                Operator.LessOrEqual => BinaryOperatorKind.LessThanOrEqual,
                Operator.Greater => BinaryOperatorKind.GreaterThan,
                _ => BinaryOperatorKind.GreaterThanOrEqual,
            };
            BoundExpression left = MakeExpression(syntax, compilation, binary.Left);
            Calculation distance = binary.Operation is Operator.ShiftLeft or Operator.ShiftRight or Operator.UnsignedShiftRight
                ? Calculation.Cast(binary.Right, compilation.GetSpecialType(SpecialType.System_Int32), TypeCode.Int32)
                : binary.Right;
            BoundExpression right = MakeExpression(syntax, compilation, distance);
            return MakeOperation(syntax, operation | KindOf(binary.Left.Type), left, right, type);
        }
    }

    private static BoundExpression MakeOperation(SyntaxNode syntax, BinaryOperatorKind operation, BoundExpression left, BoundExpression right, TypeSymbol type)
    {
        BoundExpression result = BoundNodes.Make<BoundBinaryOperator>(
            syntax, operation, /* constantValueOpt: */ null, /* methodOpt: */ null, /* constrainedToTypeOpt: */ null, LookupResultKind.Viable, left, right, type);
        result.WasCompilerGenerated = true;
        return result;
    }

    /// <summary><c>N.Value</c></summary>
    private static BoundExpression ReadValue(SyntaxNode syntax, CSharpCompilation compilation, TypeSymbol constant, TypeSymbol type)
    {
        var value = (PropertySymbol)Constants.MakeInterface(Constants.FindLibrary(compilation)!, type).GetMembers("Value").Single();
        return BoundNodes.Make<BoundPropertyAccess>(
            syntax, BoundNodes.Make<BoundTypeExpression>(syntax, /* aliasOpt: */ null, constant), /* initialBindingReceiverIsSubjectToCloning: */ ThreeState.False, value, AccessorKind.Unknown, LookupResultKind.Viable, type);
    }
}

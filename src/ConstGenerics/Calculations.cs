using System;
using System.ComponentModel;

namespace ConstGenerics;

// The type arguments of Matrix<Rows + 1, Columns>. While Rows isn't known, that is Binary<int, int, …, Rows, Int<…>>. The
// compiler replaces it with the constant once it is, and Method<…> does the same when the program runs.

/// <summary>What an operator makes of two constants, such as <c>N + 1</c>.</summary>
/// <typeparam name="TOperand">The type of both operands.</typeparam>
/// <typeparam name="T">The type of the result.</typeparam>
/// <typeparam name="TOperator">The number of the operator.</typeparam>
/// <typeparam name="TLeft">The left operand.</typeparam>
/// <typeparam name="TRight">The right operand.</typeparam>
[EditorBrowsable(EditorBrowsableState.Never)]
public readonly struct Binary<TOperand, T, TOperator, TLeft, TRight> : IConst<T>
    where TOperator : struct, IConst<int>
    where TLeft : struct, IConst<TOperand>
    where TRight : struct, IConst<TOperand>
{
    /// <inheritdoc/>
    public static T Value { get; } = Result.Of<T>(Arithmetic.Calculate((Operator)TOperator.Value, TLeft.Value!, TRight.Value!));
}

/// <summary>A constant that is converted to another type, such as <c>(byte)N</c>.</summary>
[EditorBrowsable(EditorBrowsableState.Never)]
public readonly struct Cast<TFrom, T, TConst> : IConst<T>
    where TConst : struct, IConst<TFrom>
{
    /// <inheritdoc/>
    public static T Value { get; } = Result.Of<T>(Arithmetic.Cast(Result.WithoutEnum(TConst.Value!), Type.GetTypeCode(typeof(T))));
}

/// <summary>One of two constants, such as <c>N > 0 ? N : 1</c>. Only the one that is chosen is calculated.</summary>
[EditorBrowsable(EditorBrowsableState.Never)]
public readonly struct Choice<T, TCondition, TTrue, TFalse> : IConst<T>
    where TCondition : struct, IConst<bool>
    where TTrue : struct, IConst<T>
    where TFalse : struct, IConst<T>
{
    /// <inheritdoc/>
    public static T Value { get; } = TCondition.Value ? TTrue.Value : TFalse.Value;
}

internal static class Result
{
    public static T Of<T>(object? value) => value switch
    {
        null => throw new OverflowException($"A calculated constant doesn't fit '{typeof(T)}', or it divides by zero."),
        _ when typeof(T).IsEnum => (T)Enum.ToObject(typeof(T), value),
        _ => (T)value,
    };

    public static object WithoutEnum(object value) =>
        value.GetType().IsEnum ? Convert.ChangeType(value, Enum.GetUnderlyingType(value.GetType()), provider: null) : value;
}

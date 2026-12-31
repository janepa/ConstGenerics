using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;

namespace ConstGenerics;

/// <summary>
/// A constant expression that contains parameters: the <c>Rows + 1</c> of <c>Matrix&lt;Rows + 1, Columns&gt;</c>. Equal ones have to
/// be the same type, so they're simplified: <c>1 + N</c> and <c>N + 2 - 1</c> are both <c>N + 1</c>. The compiler extension and the
/// Rider plugin share this, each with the types of its own engine (<typeparamref name="TType"/>).
/// </summary>
/// <param name="type">The type of the result, such as <c>int</c>.</param>
/// <param name="code">The number or <c>string</c> that it is. For an enum, the one below it.</param>
internal abstract class Calculation<TType>(TType type, TypeCode code)
{
    public TType Type => type;

    public TypeCode Code => code;

    /// <summary>The same for equal expressions, and different for others.</summary>
    public abstract string Key { get; }

    /// <summary>The parameters in it.</summary>
    public virtual IEnumerable<Parameter> Parameters => [];

    /// <summary>Whether it surely has no result: <c>N / 0</c>, or <c>255 + 1</c> as a <c>byte</c>.</summary>
    public virtual bool IsImpossible => !Parameters.Any();

    /// <summary>How strongly the outermost operator binds. An operand that binds less needs parentheses.</summary>
    private protected virtual int Precedence => 20;

    private bool IsInteger => Code is TypeCode.Int32 or TypeCode.UInt32 or TypeCode.Int64 or TypeCode.UInt64;

    /// <summary><c>left + right</c>, as a constant if both are.</summary>
    public static Calculation<TType> Create(Operator operation, Calculation<TType> left, Calculation<TType> right, TType type, TypeCode code)
    {
        if (left is Constant { Value: { } a } && right is Constant { Value: { } b } && Arithmetic.Calculate(operation, a, b) is { } value)
        {
            return new Constant(value, type, code);
        }

        var result = new Binary(operation, left, right, type, code);
        return operation is Operator.Add or Operator.Subtract or Operator.Multiply && result.IsInteger ? Sum.Simplify(result) : result;
    }

    /// <summary><c>(byte)operand</c>, or the same as an implicit conversion.</summary>
    public static Calculation<TType> Cast(Calculation<TType> operand, TType type, TypeCode code) =>
        operand is Constant { Value: { } value } && Arithmetic.Cast(value, code) is { } result ? new Constant(result, type, code) : new Conversion(operand, type, code);

    /// <summary><c>condition ? whenTrue : whenFalse</c></summary>
    public static Calculation<TType> Choose(Calculation<TType> condition, Calculation<TType> whenTrue, Calculation<TType> whenFalse) =>
        condition is Constant { Value: bool value } ? value ? whenTrue : whenFalse : new Choice(condition, whenTrue, whenFalse);

    private protected string Show(int precedence) => Precedence < precedence ? $"({this})" : ToString()!;

    /// <summary>A known value.</summary>
    public sealed class Constant(object value, TType type, TypeCode code) : Calculation<TType>(type, code)
    {
        public object Value => value;

        /// <summary>Set by the engine, which knows the names of enum members.</summary>
        public string? Text { get; set; }

        public override bool IsImpossible => false;

        public override string Key => $"={value.GetType().Name}:{Convert.ToString(value, System.Globalization.CultureInfo.InvariantCulture)}";

        public override string ToString() => Text ?? Convert.ToString(value, System.Globalization.CultureInfo.InvariantCulture)!;
    }

    /// <summary>A parameter <c>int N</c>.</summary>
    /// <param name="order">Where it is declared, to have an order for <c>Rows + Columns</c>.</param>
    public sealed class Parameter(object symbol, string name, string order, TType type, TypeCode code) : Calculation<TType>(type, code)
    {
        public object Symbol => symbol;

        public override IEnumerable<Parameter> Parameters => [this];

        public override string Key => order;

        public override string ToString() => name;
    }

    public sealed class Binary(Operator operation, Calculation<TType> left, Calculation<TType> right, TType type, TypeCode code) : Calculation<TType>(type, code)
    {
        public Operator Operation => operation;

        public Calculation<TType> Left => left;

        public Calculation<TType> Right => right;

        public override IEnumerable<Parameter> Parameters => left.Parameters.Concat(right.Parameters);

        public override string Key => $"({left.Key} {operation} {right.Key})";

        public override bool IsImpossible => base.IsImpossible || left.IsImpossible || right.IsImpossible
            || operation is Operator.Divide or Operator.Remainder && right is Constant { Value: var divisor } && Arithmetic.ToInteger(divisor) is { IsZero: true };

        private protected override int Precedence => operation switch
        {
            Operator.Multiply or Operator.Divide or Operator.Remainder => 12,
            Operator.Add or Operator.Subtract => 11,
            Operator.ShiftLeft or Operator.ShiftRight or Operator.UnsignedShiftRight => 10,
            Operator.Less or Operator.LessOrEqual or Operator.Greater or Operator.GreaterOrEqual => 9,
            Operator.Equal or Operator.NotEqual => 8,
            Operator.And => 7,
            Operator.Xor => 6,
            _ => 5,
        };

        public override string ToString()
        {
            string symbol = operation switch
            {
                Operator.Add => "+",
                Operator.Subtract => "-",
                Operator.Multiply => "*",
                Operator.Divide => "/",
                Operator.Remainder => "%",
                Operator.ShiftLeft => "<<",
                Operator.ShiftRight => ">>",
                Operator.UnsignedShiftRight => ">>>",
                Operator.And => "&",
                Operator.Or => "|",
                Operator.Xor => "^",
                Operator.Equal => "==",
                Operator.NotEqual => "!=",
                Operator.Less => "<",
                Operator.LessOrEqual => "<=",
                Operator.Greater => ">",
                _ => ">=",
            };
            return $"{left.Show(Precedence)} {symbol} {right.Show(Precedence + 1)}";
        }
    }

    public sealed class Conversion(Calculation<TType> operand, TType type, TypeCode code) : Calculation<TType>(type, code)
    {
        public Calculation<TType> Operand => operand;

        public override IEnumerable<Parameter> Parameters => operand.Parameters;

        public override string Key => $"{Code}({operand.Key})";

        public override bool IsImpossible => base.IsImpossible || operand.IsImpossible;

        public override string ToString() => operand.ToString()!;
    }

    public sealed class Choice(Calculation<TType> condition, Calculation<TType> whenTrue, Calculation<TType> whenFalse) : Calculation<TType>(whenTrue.Type, whenTrue.Code)
    {
        public Calculation<TType> Condition => condition;

        public Calculation<TType> WhenTrue => whenTrue;

        public Calculation<TType> WhenFalse => whenFalse;

        public override IEnumerable<Parameter> Parameters => condition.Parameters.Concat(whenTrue.Parameters).Concat(whenFalse.Parameters);

        public override string Key => $"({condition.Key} ? {whenTrue.Key} : {whenFalse.Key})";

        public override bool IsImpossible => condition.IsImpossible;

        private protected override int Precedence => whenFalse is Constant { Value: false } ? 4 : whenTrue is Constant { Value: true } ? 3 : 1;

        public override string ToString() =>
            whenFalse is Constant { Value: false } ? $"{condition.Show(4)} && {whenTrue.Show(4)}"
            : whenTrue is Constant { Value: true } ? $"{condition.Show(3)} || {whenFalse.Show(3)}"
            : $"{condition.Show(5)} ? {whenTrue.Show(2)} : {whenFalse.Show(1)}";
    }

    /// <summary>
    /// A sum of products, such as <c>2 * N * M + N - 1</c>. For <c>+</c>, <c>-</c> and <c>*</c> of integers, every expression can be
    /// written as exactly one of these.
    /// </summary>
    private sealed class Sum
    {
        /// <summary>For each product, its factors and how often it's there. The one without factors is the number at the end.</summary>
        private readonly SortedDictionary<string, (Calculation<TType>[] Factors, BigInteger Count)> _products = new(StringComparer.Ordinal);

        public static Calculation<TType> Simplify(Binary expression)
        {
            var sum = new Sum();
            sum.Add(expression, 1, []);
            return sum.Build(expression) ?? expression;
        }

        private void Add(Calculation<TType> part, BigInteger count, Calculation<TType>[] factors)
        {
            switch (part)
            {
                case Constant constant when Arithmetic.ToInteger(constant.Value) is { } number:
                    AddProduct(factors, count * number);
                    break;
                case Binary { Operation: Operator.Add, Left: var left, Right: var right } when part.IsInteger:
                    Add(left, count, factors);
                    Add(right, count, factors);
                    break;
                case Binary { Operation: Operator.Subtract, Left: var left, Right: var right } when part.IsInteger:
                    Add(left, count, factors);
                    Add(right, -count, factors);
                    break;
                case Binary { Operation: Operator.Multiply, Left: var left, Right: var right } when part.IsInteger:
                    // (N + 1) * (M + 2): each product of the first times each of the second
                    var first = new Sum();
                    first.Add(left, 1, []);
                    var second = new Sum();
                    second.Add(right, 1, []);
                    foreach (var a in first._products.Values)
                    {
                        foreach (var b in second._products.Values)
                        {
                            AddProduct([.. factors, .. a.Factors, .. b.Factors], count * a.Count * b.Count);
                        }
                    }

                    break;
                default:
                    AddProduct([.. factors, part], count);
                    break;
            }
        }

        private void AddProduct(Calculation<TType>[] factors, BigInteger count)
        {
            factors = [.. factors.OrderBy(factor => factor.Key, StringComparer.Ordinal)];

            // '~' comes after all other characters, so the number is the last one
            string key = factors.Length == 0 ? "~" : string.Join("*", factors.Select(factor => factor.Key));
            BigInteger total = count + (_products.TryGetValue(key, out var before) ? before.Count : 0);
            _products.Remove(key);
            if (!total.IsZero)
            {
                _products.Add(key, (factors, total));
            }
        }

        /// <returns>Null if one of the numbers doesn't fit the type.</returns>
        private Calculation<TType>? Build(Binary original)
        {
            Calculation<TType>? result = null;

            // What is added comes first: 1 - N, and not -N + 1. An unsigned type has no -N.
            foreach (var (factors, count) in _products.Values.OrderBy(product => product.Count.Sign < 0))
            {
                bool isNegative = count.Sign < 0;
                if (Number(BigInteger.Abs(count)) is not { } number)
                {
                    return null;
                }

                Calculation<TType>? product = BigInteger.Abs(count).IsOne && factors.Length > 0 ? null : number;
                foreach (Calculation<TType> factor in factors)
                {
                    product = product is null ? factor : new Binary(Operator.Multiply, product, factor, original.Type, original.Code);
                }

                result = result is null && !isNegative ? product
                    : new Binary(isNegative ? Operator.Subtract : Operator.Add, result ?? Number(0)!, product!, original.Type, original.Code);
            }

            return result ?? Number(0);

            Constant? Number(BigInteger value) => Arithmetic.FromInteger(value, original.Code) is { } number ? new Constant(number, original.Type, original.Code) : null;
        }
    }
}

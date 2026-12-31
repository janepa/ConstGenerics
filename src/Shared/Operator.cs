namespace ConstGenerics;

/// <summary>What a calculation such as <c>N + 1</c> does. The numbers are in compiled code, so they must not change.</summary>
internal enum Operator
{
    Add = 1,
    Subtract = 2,
    Multiply = 3,
    Divide = 4,
    Remainder = 5,
    ShiftLeft = 6,
    ShiftRight = 7,
    UnsignedShiftRight = 8,
    And = 9,
    Or = 10,
    Xor = 11,
    Equal = 12,
    NotEqual = 13,
    Less = 14,
    LessOrEqual = 15,
    Greater = 16,
    GreaterOrEqual = 17,
}

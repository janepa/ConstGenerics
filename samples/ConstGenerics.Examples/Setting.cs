namespace ConstGenerics.Examples;

/// <summary>A constant of any type.</summary>
public class Setting<T, T Value>
{
    public override string ToString() => (object?)Value is { } value ? $"{value} ({value.GetType().Name})" : "null";
}

public static class Limits
{
    public const int Max = 64;
}

public static class Units
{
    public static double Convert<int Factor>(double value) => value * Factor;
}

using System;

namespace ConstGenerics.Examples;

// Physical units that the compiler checks. The constants are exponents: a speed is meters¹ · seconds⁻¹, so it's a
// Quantity<1, 0, -1>. Multiplying adds the exponents and dividing subtracts them, and only equal units can be added.

internal static class QuantityExample
{
    public static void Run()
    {
        Quantity<1, 0, 0> distance = Units.Meters(100);
        Quantity<0, 0, 1> time = Units.Seconds(9.58);

        Quantity<1, 0, -1> speed = distance.Per(time);
        Quantity<1, 0, -2> acceleration = speed.Per(Units.Seconds(2));
        Quantity<1, 1, -2> force = Units.Kilograms(94).Times(acceleration);

        Console.WriteLine($"Speed: {speed}");
        Console.WriteLine($"Force: {force}");
        Console.WriteLine($"Energy: {force.Times(distance)}");
        Console.WriteLine($"Together: {distance + Units.Meters(50)}");   // distance + time doesn't compile
    }
}

public static class Units
{
    public static Quantity<1, 0, 0> Meters(double value) => new(value);

    public static Quantity<0, 1, 0> Kilograms(double value) => new(value);

    public static Quantity<0, 0, 1> Seconds(double value) => new(value);
}

public readonly record struct Quantity<int Meters, int Kilograms, int Seconds>(double Value)
{
    /// <summary>C# finds the constants of the other quantity by itself.</summary>
    public Quantity<Meters + M, Kilograms + Kg, Seconds + S> Times<int M, int Kg, int S>(Quantity<M, Kg, S> other) => new(Value * other.Value);

    public Quantity<Meters - M, Kilograms - Kg, Seconds - S> Per<int M, int Kg, int S>(Quantity<M, Kg, S> other) => new(Value / other.Value);

    public static Quantity<Meters, Kilograms, Seconds> operator +(Quantity<Meters, Kilograms, Seconds> left, Quantity<Meters, Kilograms, Seconds> right) =>
        new(left.Value + right.Value);

    public override string ToString() => FormattableString.Invariant($"{Value:0.##}{Unit(Kilograms, "kg")}{Unit(Meters, "m")}{Unit(Seconds, "s")}");

    private static string Unit(int exponent, string name) => exponent switch
    {
        0 => "",
        1 => $" {name}",
        _ => $" {name}^{exponent}",
    };
}

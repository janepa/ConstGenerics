using System;
using System.Numerics;

using Latitude = ConstGenerics.Examples.Bounded<double, -90.0, 90.0>;
using Percentage = ConstGenerics.Examples.Bounded<int, 0, 100>;
using Port = ConstGenerics.Examples.Bounded<ushort, 1, ushort.MaxValue>;

namespace ConstGenerics.Examples;

// Numbers that are always in their range. It's checked in one place, so a method that takes a Percentage doesn't have to.
// The type of the limits is a parameter too, with a constraint for the numbers of .NET.

internal static class BoundedExample
{
    public static void Run()
    {
        Percentage discount = 15;
        Console.WriteLine($"{200} with {discount} off: {Discounted(200, discount)}");

        Port port = 8080;
        Console.WriteLine($"Port {port}, allowed are {Port.Range}");

        Console.WriteLine($"Clamped: {Latitude.Clamp(123.4)}");
        try
        {
            Percentage wrong = 150;
            Console.WriteLine(wrong);
        }
        catch (ArgumentOutOfRangeException e)
        {
            Console.WriteLine($"{e.ActualValue} isn't in {Percentage.Range}");
        }
    }

    private static int Discounted(int price, Percentage discount) => price * (100 - discount) / 100;
}

public readonly record struct Bounded<T, T Min, T Max>
    where T : struct, INumber<T>
{
    private readonly T _value;

    public Bounded(T value) => _value = value >= Min && value <= Max ? value : throw new ArgumentOutOfRangeException(nameof(value), value, null);

    public static string Range => FormattableString.Invariant($"{Min} to {Max}");

    public static Bounded<T, Min, Max> Clamp(T value) => new(T.Clamp(value, Min, Max));

    public static implicit operator Bounded<T, Min, Max>(T value) => new(value);

    public static implicit operator T(Bounded<T, Min, Max> bounded) => bounded._value;

    public override string ToString() => FormattableString.Invariant($"{_value}");
}

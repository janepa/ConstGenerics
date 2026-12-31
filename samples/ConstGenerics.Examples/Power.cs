using System;
using System.Linq;
using System.Numerics;

namespace ConstGenerics.Examples;

// Recursion with constants. When .NET compiles Power<10>, every condition is already decided, so what remains is a few
// multiplications without a loop.

internal static class PowerExample
{
    public static void Run()
    {
        Console.WriteLine($"2^10 = {Power<10>.Of(2)}");
        Console.WriteLine(FormattableString.Invariant($"1.05^20 = {Power<20>.Of(1.05):0.000}"));
        Console.WriteLine($"3^40 = {Power<40>.Of(new BigInteger(3))}");

        Func<int, int> cube = Power<3>.Of;
        Console.WriteLine($"Cubes: {string.Join(" ", Enumerable.Range(1, 5).Select(cube))}");
    }
}

public static class Power<int Exponent>
{
    /// <summary>x¹⁰ is (x²)⁵, and x⁵ is x · x⁴.</summary>
    public static T Of<T>(T x)
        where T : INumberBase<T>
    {
        if (Exponent == 0)
        {
            return T.One;
        }

        return Exponent % 2 == 0 ? Power<Exponent / 2>.Of(x * x) : x * Power<Exponent - 1>.Of(x);
    }
}

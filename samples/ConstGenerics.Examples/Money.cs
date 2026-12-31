using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace ConstGenerics.Examples;

// The currency is part of the type, as text. Adding euros to dollars doesn't compile, and converting needs a rate for
// exactly these two currencies.

internal static class MoneyExample
{
    public static void Run()
    {
        Money<"EUR">[] basket = [new(19.99m), new(5.01m)];
        Money<"EUR"> total = basket.Total();
        Console.WriteLine($"Total: {total}");

        var toYen = new Rate<"EUR", "JPY">(160.5m);
        Money<"JPY"> yen = toYen.Convert(total);                // toYen.Convert(yen) doesn't compile
        Console.WriteLine($"In Japan: {yen}");

        var toDollars = new Rate<"JPY", "USD">(0.0068m);
        Console.WriteLine($"In the US: {toYen.Then(toDollars).Convert(total)}");
    }
}

public readonly record struct Money<string Currency>(decimal Amount)
{
    /// <summary>A constant can be used in patterns.</summary>
    private static int Digits => Currency switch
    {
        "JPY" or "KRW" => 0,
        "KWD" => 3,
        _ => 2,
    };

    public static Money<Currency> operator +(Money<Currency> left, Money<Currency> right) => new(left.Amount + right.Amount);

    public override string ToString() => $"{Currency} {Amount.ToString($"N{Digits}", CultureInfo.InvariantCulture)}";
}

public class Rate<string From, string To>(decimal value)
{
    public decimal Value => value;

    public Money<To> Convert(Money<From> money) => new(money.Amount * value);

    /// <summary>The other rate has to start where this one ends.</summary>
    public Rate<From, Last> Then<string Last>(Rate<To, Last> next) => new(value * next.Value);
}

public static class MoneyExtensions
{
    public static Money<Currency> Total<string Currency>(this IEnumerable<Money<Currency>> all) => new(all.Sum(money => money.Amount));
}

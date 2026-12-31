using System;
using ConstGenerics.Examples;

// A constant after the type
var ok = new Response<string, 200>("Hello");
var missing = new Response<string, 404>("Nothing here");
Console.WriteLine($"{ok.Code} {ok.IsError}, {missing.Code} {missing.IsError}"); // 200 False, 404 True
Console.WriteLine(Handler.Handle(missing));                                     // Try another page

// Sizes that are part of the type
var buffer = new RingBuffer<int, 4>();
for (int i = 1; i <= 6; i++)
{
    buffer.Add(i);
}

Console.WriteLine(string.Join(" ", buffer)); // 3 4 5 6

// Sizes that have to match: 'b.Times(b)' doesn't compile
var a = new Matrix<2, 3>([1, 2, 3, 4, 5, 6]);
var b = new Matrix<3, 1>([1, 0, 2]);
Matrix<2, 1> product = a.Times(b);
Console.WriteLine(product); // 2x1: 7 16

// Calculations: the compiler knows that there is one more row
Matrix<3, 1> longer = product.AddRow();
Console.WriteLine(longer); // 3x1: 7 16 0

// The type of the constant can be a parameter too
Console.WriteLine(new Setting<int, 400>());           // 400 (Int32)
Console.WriteLine(new Setting<object, 12.5f>());      // 12.5 (Single)
Console.WriteLine(new Setting<int, 'm'>());           // 109 (Int32)
Console.WriteLine(new Setting<string, "text">());     // text (String)
Console.WriteLine(new Setting<object?, null>());      // null
Console.WriteLine(new Setting<int, default>());       // 0 (Int32)
Console.WriteLine(new Setting<int, 2 * Limits.Max>()); // 128 (Int32)
Console.WriteLine(new Setting<DayOfWeek, DayOfWeek.Friday>()); // Friday (DayOfWeek)

// Methods
Console.WriteLine(Units.Convert<1000>(2.5)); // 2500

// A constant in patterns
Console.WriteLine(new Protocol<3>().Compare(4)); // one newer

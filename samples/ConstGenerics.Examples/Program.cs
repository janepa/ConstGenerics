using System;
using System.Linq;
using ConstGenerics.Examples;

// Each example has a file of its own.
//   dotnet run                       runs all of them
//   dotnet run -- Matrix Money       runs only these

(string Name, Action Run)[] examples =
[
    ("Response", ResponseExample.Run),
    ("Matrix", MatrixExample.Run),
    ("Quantity", QuantityExample.Run),
    ("Packet", PacketExample.Run),
    ("Money", MoneyExample.Run),
    ("Id", IdExample.Run),
    ("Order", OrderExample.Run),
    ("Bounded", BoundedExample.Run),
    ("Setting", SettingExample.Run),
    ("MessageBus", MessageBusExample.Run),
    ("RingBuffer", RingBufferExample.Run),
    ("SaveFile", SaveFileExample.Run),
    ("Power", PowerExample.Run),
];

foreach (string unknown in args.Except(examples.Select(e => e.Name), StringComparer.OrdinalIgnoreCase))
{
    Console.WriteLine($"There's no example '{unknown}'. Choose from: {string.Join(", ", examples.Select(e => e.Name))}");
}

foreach ((string name, Action run) in examples)
{
    if (args.Length == 0 || args.Contains(name, StringComparer.OrdinalIgnoreCase))
    {
        Console.WriteLine($"== {name} ==");
        run();
        Console.WriteLine();
    }
}

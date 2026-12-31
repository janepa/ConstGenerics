using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Linq;

using CustomerId = ConstGenerics.Examples.Id<"cus">;
using InvoiceId = ConstGenerics.Examples.Id<"inv">;

namespace ConstGenerics.Examples;

// Ids such as "cus_42" and "inv_7". A plain string can hold any of them, so nothing stops you from passing the wrong one.
// Here each kind is a type of its own, and all of them share one implementation. A 'using' gives each a name.

internal static class IdExample
{
    public static void Run()
    {
        CustomerId customer = CustomerId.Parse("cus_42", null);
        InvoiceId invoice = new("7");
        Console.WriteLine(Send(invoice, customer));             // Send(customer, invoice) doesn't compile

        foreach (string text in new[] { "inv_8", "cus_9", "8" })
        {
            Console.WriteLine($"{text} is {(InvoiceId.TryParse(text, null, out _) ? "an invoice" : "something else")}");
        }

        // It's IParsable, so methods for any such type accept it.
        Console.WriteLine(string.Join(", ", ParseAll<InvoiceId>("inv_1;inv_2;inv_3").Select(id => id.Value)));
    }

    private static string Send(InvoiceId invoice, CustomerId customer) => $"Sent {invoice} to {customer}";

    private static IEnumerable<T> ParseAll<T>(string list)
        where T : IParsable<T> => list.Split(';').Select(item => T.Parse(item, null));
}

public readonly record struct Id<string Prefix>(string Value) : IParsable<Id<Prefix>>
{
    private const string Start = Prefix + "_";

    public static Id<Prefix> Parse(string text, IFormatProvider? provider) =>
        TryParse(text, provider, out Id<Prefix> id) ? id : throw new FormatException($"'{text}' doesn't start with '{Start}'");

    public static bool TryParse([NotNullWhen(true)] string? text, IFormatProvider? provider, out Id<Prefix> id)
    {
        bool isValid = text?.StartsWith(Start, StringComparison.Ordinal) == true;
        id = isValid ? new(text![Start.Length..]) : default;
        return isValid;
    }

    public override string ToString() => Start + Value;
}

using System;

namespace ConstGenerics.Examples;

// An order that can only do what fits its state. The state is an enum in the type, so shipping an unpaid order doesn't
// compile. Usually that's a check in every method, and an exception for a mistake.

internal static class OrderExample
{
    public static void Run()
    {
        Order<OrderState.Draft> draft = Order.Create("T-Shirt").Add("Socks");
        Order<OrderState.Paid> paid = draft.Pay(12.5m);
        Order<OrderState.Shipped> shipped = paid.Ship("TRACK-1");

        // draft.Ship("…") and shipped.Pay(…) don't compile.
        Console.WriteLine(shipped);
        Console.WriteLine($"{draft.CanChange} {paid.CanChange}");
        Console.WriteLine(Refund(paid));
    }

    /// <summary>Either state is fine, but a draft isn't.</summary>
    private static string Refund<OrderState State>(Order<State> order) => State switch
    {
        OrderState.Paid => $"Money back for: {order.Text}",
        OrderState.Shipped => $"Send it back first: {order.Text}",
        _ => "Nothing was paid",
    };
}

public enum OrderState
{
    Draft,
    Paid,
    Shipped,
}

public class Order<OrderState State>(string text)
{
    public string Text => text;

    public bool CanChange => State == OrderState.Draft;

    public override string ToString() => $"{State}: {text}";
}

/// <summary>Extension methods for some constants only.</summary>
public static class Order
{
    public static Order<OrderState.Draft> Create(string item) => new(item);

    public static Order<OrderState.Draft> Add(this Order<OrderState.Draft> order, string item) => new($"{order.Text}, {item}");

    public static Order<OrderState.Paid> Pay(this Order<OrderState.Draft> order, decimal amount) =>
        new(FormattableString.Invariant($"{order.Text} for {amount}"));

    public static Order<OrderState.Shipped> Ship(this Order<OrderState.Paid> order, string tracking) => new($"{order.Text} as {tracking}");
}

using System;
using System.Collections.Generic;
using System.Linq;

namespace ConstGenerics.Examples;

// Handlers that say in their list of interfaces which topics they want. A class can implement the same interface for several
// topics, and the compiler checks that it has a method for each. With names in attributes or strings, a typo is only found
// when a message doesn't arrive.

internal static class MessageBusExample
{
    public static void Run()
    {
        var bus = new MessageBus();
        bus.Subscribe<Topics.OrderPaid>(new Warehouse());
        var audit = new Audit();
        bus.Subscribe<Topics.OrderPaid>(audit);
        bus.Subscribe<Topics.UserDeleted>(audit);       // new Warehouse() doesn't compile here

        bus.Publish(new Message<Topics.OrderPaid>("order 17"));
        bus.Publish(new Message<Topics.UserDeleted>("ann"));
        bus.Publish(new Message<"unknown">("nobody listens"));
        Console.WriteLine($"The audit has {audit.Count} entries");
    }
}

public static class Topics
{
    public const string OrderPaid = "order.paid";
    public const string UserDeleted = "user.deleted";
}

public record Message<string Topic>(string Text);

public interface IHandler<string Topic>
{
    void Handle(Message<Topic> message);
}

public class Warehouse : IHandler<Topics.OrderPaid>
{
    public void Handle(Message<Topics.OrderPaid> message) => Console.WriteLine($"Packing {message.Text}");
}

/// <summary>Has an overload for each of its topics.</summary>
public class Audit : IHandler<Topics.OrderPaid>, IHandler<Topics.UserDeleted>
{
    public int Count { get; private set; }

    public void Handle(Message<Topics.OrderPaid> message) => Write($"paid: {message.Text}");

    public void Handle(Message<Topics.UserDeleted> message) => Write($"deleted: {message.Text}");

    private void Write(string line) => Console.WriteLine($"{++Count}. {line}");
}

public class MessageBus
{
    private readonly List<object> _handlers = [];

    public void Subscribe<string Topic>(IHandler<Topic> handler) => _handlers.Add(new Subscription<Topic>(handler));

    public void Publish<string Topic>(Message<Topic> message)
    {
        // Each topic has a type of its own, so this only finds the subscriptions for it.
        foreach (Subscription<Topic> subscription in _handlers.OfType<Subscription<Topic>>())
        {
            subscription.Handler.Handle(message);
        }
    }

    private record Subscription<string Topic>(IHandler<Topic> Handler);
}

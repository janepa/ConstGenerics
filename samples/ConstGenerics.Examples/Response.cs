using System;

namespace ConstGenerics.Examples;

// A type for each status code. A method can then say which responses it accepts, and an overload or a pattern can pick one.
// With an ordinary 'int Status' property, every method would have to check it.

internal static class ResponseExample
{
    public static void Run()
    {
        foreach (string name in new[] { "ann", "bob", "" })
        {
            Console.WriteLine(Describe(FindUser(name)));
        }

        var created = new Response<User, 201>(new User("cleo"));
        Console.WriteLine(Welcome(created));        // Welcome(new Response<User, 200>(…)) doesn't compile
        Console.WriteLine(Retry.After(new Response<string, 429>("Slow down")));
        Console.WriteLine(Retry.After(new Response<string, 503>("Down for maintenance")));
    }

    private static Response FindUser(string name) => name switch
    {
        "ann" => new Response<User, 200>(new User("ann")),
        "" => new Response<string, 400>("The name is empty"),
        _ => new Response<string, 404>($"There's no user '{name}'"),
    };

    private static string Describe(Response response) => response switch
    {
        Response<User, 200> { Body: var user } => $"Found {user.Name}",
        Response<string, 404> missing => missing.Body,
        { IsError: true } => $"Error {response.Code}",
        _ => "Something else",
    };

    private static string Welcome(Response<User, 201> response) => $"Welcome, {response.Body.Name}!";
}

public record User(string Name);

/// <summary>What all responses have in common.</summary>
public abstract class Response
{
    public abstract int Code { get; }

    public bool IsError => Code >= 400;
}

public class Response<T, int Status>(T body) : Response
{
    public T Body => body;

    public override int Code => Status;
}

/// <summary>An overload for each constant.</summary>
public static class Retry
{
    public static TimeSpan After(Response<string, 429> response) => TimeSpan.FromSeconds(30);

    public static TimeSpan After(Response<string, 503> response) => TimeSpan.FromMinutes(5);
}

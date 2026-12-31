![ConstGenerics: constants as type arguments in C#](https://raw.githubusercontent.com/janepa/ConstGenerics/main/assets/icon-128.svg)

# Const generics for C#

Constants as type arguments, like in C++ templates

[![Build status](https://github.com/janepa/ConstGenerics/actions/workflows/ci.yml/badge.svg?branch=main)](https://github.com/janepa/ConstGenerics/actions/workflows/ci.yml) [![Tests](https://img.shields.io/endpoint?url=https%3A%2F%2Fraw.githubusercontent.com%2Fjanepa%2FConstGenerics%2Fbadges%2Ftests.json)](https://github.com/janepa/ConstGenerics/actions/workflows/ci.yml) [![License: Apache 2.0](https://img.shields.io/badge/license-Apache%202.0-blue)](https://github.com/janepa/ConstGenerics/blob/main/LICENSE.txt)

```csharp
var ok = new Response<string, 200>("Hello");
var missing = new Response<string, 404>("Nothing here");
Console.WriteLine(missing.IsError);          // True

public class Response<T, int Status>(T body)
{
    public T Body => body;
    public int Code => Status;
    public bool IsError => Status >= 400;
}

public static class Handler
{
    public static string Handle(Response<string, 200> response) => response.Body;
    public static string Handle(Response<string, 404> response) => "Try another page";
}
```

Constants can be numbers, characters, strings, booleans, enums, `null`, `default`, named constants, and expressions such as `2 * Limits.Max`. The type of the constant can be a parameter too: `class Setting<T, T Value>`.

You can calculate with them, and use them where C# asks for a constant:

```csharp
public class Grid<int Rows, int Columns>
{
    private const int Cells = Rows * Columns;

    public Grid<Rows + 1, Columns> AddRow() => new();
    public bool IsFull(int count) => count is Cells;
}
```

You only need to add the package. If you remove it, the project is ordinary C# again.

## Requirements

- **.NET SDK 11.0.1xx.** Projects can target .NET 8 or later.
- **Windows**, with Visual Studio 2026, VS Code with the C# extension, JetBrains Rider 2026.3, or builds from the command line.

In **JetBrains Rider**, restart Rider once after you add the package, and click **Accept** when it asks about the ConstGenerics plugin. The package adds the plugin by itself.

## Before you use it

This is a beta. C# has no official way to do this, and the package patches the C# compiler in memory while it compiles your project. A new SDK or a new version of an editor can break that until the package is updated.

The [full README](https://github.com/janepa/ConstGenerics#readme) has all of the syntax, the limitations, and how it works.

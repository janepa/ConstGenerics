<p align="center">
  <img alt="ConstGenerics: constants as type arguments in C#" src="assets/icon.svg" width="128">
</p>

<h1 align="center">Const generics for C#</h1>

<p align="center">Constants as type arguments, like in C++ templates</p>

<p align="center">
  <a href="https://github.com/janepa/ConstGenerics/actions/workflows/ci.yml"><img alt="Build status" src="https://github.com/janepa/ConstGenerics/actions/workflows/ci.yml/badge.svg?branch=main"></a>
  <a href="https://www.nuget.org/packages/ConstGenerics"><img alt="NuGet" src="https://img.shields.io/nuget/vpre/ConstGenerics?label=NuGet"></a>
  <a href="LICENSE.txt"><img alt="License: Apache 2.0" src="https://img.shields.io/badge/license-Apache%202.0-blue"></a>
</p>

![Visual Studio](assets/vs-screenshot.png)

```csharp
var ok = new Response<string, 200>("Hello");
var missing = new Response<string, 404>("Nothing here");
Console.WriteLine(missing.IsError);          // True
Console.WriteLine(ok.GetType() == missing.GetType()); // False: these are different types

public class Response<T, int Status>(T body)
{
    public T Body => body;
    public int Code => Status;
    public bool IsError => Status >= 400;
}
```

## Quick start

Add the package to a project that targets .NET 8 or later:

```
dotnet add package ConstGenerics --prerelease
```

That's all. If you remove the package, or comment out its `PackageReference`, the project is ordinary C# again.

## Examples

Sizes that are part of a type, and that have to match:

```csharp
var a = new Matrix<2, 3>();
var b = new Matrix<3, 4>();
Matrix<2, 4> product = a.Times(b);           // b.Times(a) doesn't compile

public class Matrix<int Rows, int Columns>
{
    private readonly double[] _cells = new double[Rows * Columns];

    public Matrix<Rows, Other> Times<int Other>(Matrix<Columns, Other> right)
    {
        var result = new Matrix<Rows, Other>();
        for (int row = 0; row < Rows; row++)
            for (int column = 0; column < Other; column++)
                for (int i = 0; i < Columns; i++)
                    result._cells[row * Other + column] += _cells[row * Columns + i] * right._cells[i * Other + column];
        return result;
    }
}
```

An overload for each constant:

```csharp
public static class Handler
{
    public static string Handle(Response<string, 200> response) => response.Body;
    public static string Handle(Response<string, 404> response) => "Try another page";
}
```

The type of the constant can be a parameter too:

```csharp
Console.WriteLine(new Setting<int, 400>().Get());
Console.WriteLine(new Setting<object, 12.5f>().Get());
Console.WriteLine(new Setting<string, "text">().Get());
Console.WriteLine(new Setting<object, null>().Get());
Console.WriteLine(new Setting<int, default>().Get());

public class Setting<T, T Value>
{
    public T Get() => Value;
}
```

The [samples](samples/ConstGenerics.Examples) have more.

## The syntax

### Parameters

Write the type of the constant before the name: `<int N>`. This works for classes, structs, records, interfaces, delegates, methods and local functions, next to ordinary type parameters and in any order.

In the type or method, `N` is a value of that type. You can use it in any expression, for example as the size of an array. It isn't a type.

```csharp
public interface IVersioned<int V> { int Version => V; }
public delegate double Scale<int Factor>(double value);
public record Named<string Name>(int Id) { public string Text => $"{Name} {Id}"; }
public struct Id<DayOfWeek Day> { public bool IsWeekend => Day is DayOfWeek.Saturday or DayOfWeek.Sunday; }

public static class Tools
{
    public static int Twice<int N>() => N * 2;                               // Tools.Twice<21>()
    public static int SizeOf<int Rows, int Columns>(Matrix<Rows, Columns> matrix) => Rows * Columns; // both are inferred: Tools.SizeOf(a)
}
```

### Arguments

| Type of the parameter | Arguments |
|---|---|
| Integers | `400`, `-1`, `0xFF`, `4_000_000_000`, `'m'` |
| `float`, `double`, `decimal` | `12.5f`, `3`, `-0.5`, `1.50m`, `float.NaN` |
| `bool`, `char` | `true`, `'\n'` |
| `string` | `"text"`, `@"C:\x"`, `"""raw"""`, `null` |
| Enums | `DayOfWeek.Friday`, `0` |
| Nullable types | `5`, `null` |
| `object` | Any constant, `null` |
| Any known type | `default` |

An argument can also be the name of a constant, or an expression that C# can calculate when it compiles:

```csharp
public class Packet
{
    private const int Header = 16;
    private Setting<int, Header>? _header;
    private Setting<int, 2 * Header>? _twice;
    private Setting<int, Header * 2 + 1>? _more;
    private Setting<int, (Header > 8 ? 1 : 0)>? _choice;    // < and > need parentheses
    private Setting<string, "a" + "b">? _text;
}
```

What counts is the value: `Setting<int, 'm'>`, `Setting<int, 109>` and `Setting<int, 100 + 9>` are the same type. `Setting<object, 5>` and `Setting<object, 5L>` are different types, because an `int` isn't a `long`.

### Limitations

- `N` is a value, not a constant expression. So `case N:`, `const int Copy = N;` and `[Attribute(N)]` don't compile.
- You can pass on a parameter as it is (`Matrix<Rows, Other>`), but you can't calculate with it: `Matrix<Rows + 1, Other>` gives error CS0150.
- A type has one body for all constants. There's nothing like template specialization in C++. Use `if (N == 404)`, overloads or derived classes.
- Two types with the same name need a different number of parameters, as always in C#. So there can't be both `A<int N>` and `A<string S>`.

## Errors

| Code | Meaning |
|---|---|
| CG0001 | The package can't extend this version of the C# compiler. Update the package. |
| CG0002 | The constant doesn't fit the parameter: `'Status' is a constant of type 'int', so it can't be "text"` |
| CG0003 | The project targets a framework older than .NET 8. |
| CG0004 | The package can't start the C# compiler. |

## Requirements

- **.NET SDK** 11.0.1xx. Projects can target .NET 8 or later.
- **Windows.** Builds on Linux and macOS use another way to start the compiler, which hasn't been tested on those systems yet.

| Editor | Status |
|---|---|
| Visual Studio 2026 | ✅ Supported. Tested with 18.13 |
| VS Code with the C# extension | ⚠️ Not tested yet |
| JetBrains Rider | ❌ Not supported yet: the editor shows errors, because it has a C# compiler of its own |

> [!WARNING]
> C# has no official way to do this. The package patches the C# compiler in memory while it compiles your project (see [How it works](#how-it-works)). A new SDK or a new Visual Studio can break that until the package is updated.

## Visual Studio

You only need the package. The editor accepts the same code as the build: errors, colours, completion, Go to Definition, Rename and the debugger work with const generics. Between the `<>`, completion also offers constants.

- When you add or remove the package while a solution is open, the errors in the editor follow after a few seconds. If you update it, Visual Studio uses the new version after its next start.
- In a solution with many projects, the open file can show errors for about a second while Visual Studio loads it.
- If you open a solution with the package in a Visual Studio in which you've had another solution open, errors can show for about two seconds.
- The Watch window doesn't accept constants as type arguments, such as `new Setting<int, 400>()`. Everything else works there, including `N`'s own expressions such as `response.Code`.

## Libraries

A library can have const generics in its public types. A project that uses such a library gets the syntax too, because NuGet also passes the package on. If you'd rather not pass it on, set `PrivateAssets="all"` on the reference to ConstGenerics, and also reference it in the projects that need the syntax.

Without the package, other code sees the types that stand for the constants (see below). So do reflection, stack traces and `typeof(…).Name`.

## How it works

.NET only has types as type arguments, and the package doesn't change that. It has a small runtime library with a type for each constant. `400` becomes `Int<Hex<D1, Hex<D9, Hex<D0, End>>>>`: 0x190, a digit at a time. All those types implement this interface:

```csharp
public interface IConst<T>
{
    static abstract T Value { get; }
}
```

`class Response<T, int Status>` becomes `class Response<T, Status> where Status : struct, IConst<int>`, and the compiler reads `Status.Value` where you write `Status`. .NET compiles separate code for every constant, and numbers end up in it directly, so they cost nothing at run time.

To make the C# compiler accept the syntax, the package extends it with [Harmony](https://github.com/pardeike/Harmony), a library that patches methods in memory. The files of your SDK and of Visual Studio never change.

- **In builds**, the compiler runs with a [startup hook](https://github.com/dotnet/runtime/blob/main/docs/design/features/host-startup-hook.md), an official feature of .NET. The hook patches it before it reads your code. It has a compiler server of its own, so other projects don't get the patched one.
- **In Visual Studio**, the service that checks your code gets the same hook when a project with the package loads.

In a patched compiler, the new syntax is only on for projects that have the package: it sets the symbol `CONST_GENERICS`, which the patches look for. If a patch doesn't fit the compiler, nothing is patched at all, and you get error CG0001.

There's more in [CONTRIBUTING.md](CONTRIBUTING.md#implementation-notes).

## Settings

| Property in the project file | Meaning |
|---|---|
| `ConstGenericsCompilerServer` | `false` compiles without a compiler server. This is slower, but leaves no process running. |

## License

[Apache 2.0](LICENSE.txt). Harmony has the MIT license, see [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md).

<p align="center">
  <img alt="ConstGenerics: constants as type arguments in C#" src="assets/icon.svg" width="128">
</p>

<h1 align="center">Const generics for C#</h1>

<p align="center">Constants as type arguments, like in C++ templates</p>

<p align="center">
  <a href="https://github.com/janepa/ConstGenerics/actions/workflows/ci.yml"><img alt="Build status" src="https://github.com/janepa/ConstGenerics/actions/workflows/ci.yml/badge.svg?branch=main"></a>
  <a href="https://github.com/janepa/ConstGenerics/actions/workflows/ci.yml"><img alt="Tests" src="https://img.shields.io/endpoint?url=https%3A%2F%2Fraw.githubusercontent.com%2Fjanepa%2FConstGenerics%2Fbadges%2Ftests.json"></a>
  <a href="https://www.nuget.org/packages/ConstGenerics"><img alt="NuGet" src="https://img.shields.io/nuget/vpre/ConstGenerics?label=NuGet"></a>
  <a href="LICENSE.txt"><img alt="License: Apache 2.0" src="https://img.shields.io/badge/license-Apache%202.0-blue"></a>
</p>

![Visual Studio](assets/vs-screenshot.png)

## Quick start

Add the package to a project that targets .NET 8 or later:

```
dotnet add package ConstGenerics --prerelease
```

If you use Rider, [restart it once](#jetbrains-rider) and accept the plugin that comes with the package.

If you remove the package, or comment out its `PackageReference`, the project is ordinary C# again.

## Examples

A different type for each status code:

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
Console.WriteLine(new Setting<object?, null>().Get());
Console.WriteLine(new Setting<int, default>().Get());

public class Setting<T, T Value>
{
    public T Get() => Value;
}
```

The [samples](samples/ConstGenerics.Examples) have more.

## Before you use it

Const generics can be helpful when:

- Values have to match, and you want the compiler to check it. You can only multiply a `Matrix<2, 3>` by a matrix with 3 rows, and a mistake is an error in the editor instead of an exception.
- The same class with another value should be another type. Then a method can accept only a `Response<string, 200>`, or have an overload for each status.
- Code has to be fast, and depends on a fixed number such as the size of a buffer. .NET compiles the code for each number separately, so it doesn't have to read the number from a field, and it can leave out branches that never run.
- You're porting code from C++, Rust or another language that has them.

> [!WARNING]
> C# has no official way to do this. The package patches the C# compiler in memory while it compiles your project (see [How it works](#how-it-works)). A new SDK or a new version of an editor can break that until the package is updated.

## Requirements

- **.NET SDK** 11.0.1xx. Projects can target .NET 8 or later.
- **Windows.** Builds on Linux and macOS use another way to start the compiler, which hasn't been tested on those systems yet.

| Editor | Status |
|---|---|
| Visual Studio 2026 | ✅ Supported. Tested with 18.13 |
| VS Code with the C# extension or the C# Dev Kit | ✅ Supported. Tested with C# extension 11.17.17 |
| JetBrains Rider 2026.3 | ✅ Supported, after you [restart Rider once](#jetbrains-rider). Tested with 2026.3.2 |

Each new Rider release needs a new version of the package.

## How it works

.NET only has types as type arguments, and the package doesn't change that. It has a small runtime library with a type for each constant. `400` becomes `Int<Hex<D1, Hex<D9, Hex<D0, End>>>>`: 0x190, a digit at a time. All those types implement this interface:

```csharp
public interface IConst<T>
{
    static abstract T Value { get; }
}
```

`class Response<T, int Status>` becomes `class Response<T, Status> where Status : struct, IConst<int>`, and the compiler reads `Status.Value` where you write `Status`. .NET compiles separate code for every constant, and numbers end up in it directly, so they cost nothing at run time.

To make the C# compiler accept the syntax, the package extends it with [Harmony](https://github.com/pardeike/Harmony), a library that patches methods in memory. The files of your SDK and of your editor never change.

- **In builds**, the compiler runs with a [startup hook](https://github.com/dotnet/runtime/blob/main/docs/design/features/host-startup-hook.md), an official feature of .NET. The hook patches it before it reads your code. It has a compiler server of its own, so other projects don't get the patched one.
- **In Visual Studio and VS Code**, the service that checks your code gets the same hook when a project with the package loads.
- **In JetBrains Rider**, a plugin teaches Rider's own C# engine the same rules.

In a patched compiler, the new syntax is only on for projects that have the package: it sets the symbol `CONST_GENERICS`, which the patches look for. If a patch doesn't fit the compiler, nothing is patched at all, and you get error CG0001.

There's more in [CONTRIBUTING.md](CONTRIBUTING.md#implementation-notes).

## The IDE experience

The editor accepts the same code as the build: errors, completion, tooltips and Go to Definition work with const generics, and so does Rename. Between the `<>`, completion also offers constants.

### Visual Studio

You only need the package. Colours and the debugger work with const generics too.

- When you add or remove the package while a solution is open, the errors in the editor follow after a few seconds. If you update it, Visual Studio uses the new version after its next start.
- In a solution with many projects, the open file can show errors for about a second while Visual Studio loads it.
- If you open a solution with the package in a Visual Studio in which you've had another solution open, errors can show for about two seconds.
- The Watch window doesn't accept constants as type arguments, such as `new Setting<int, 400>()`. Everything else works there, including `N`'s own expressions such as `response.Code`.

### VS Code

You only need the package. If the editor still shows errors after you've added or updated it, although the build succeeds, run **Developer: Reload Window**. Rename and the debugger haven't been tested there yet.

### JetBrains Rider

Rider doesn't use Microsoft's compiler to check your code. It has a C# engine of its own, which only a plugin can extend. The plugin is in the package, which adds it to Rider when Rider loads your project. You only have to do this once:

1. Restart Rider after you add the package.
2. Rider asks whether you want to use the ConstGenerics plugin. Click **Accept**.

Until you do, the editor shows errors, including CG0005, and builds in Rider stop with that error too. The plugin doesn't run before you accept it.

When you update the package, it also adds the new version of the plugin. Rider uses it after its next start, and doesn't ask again. The package only writes to Rider's settings folder, and the plugin changes nothing in projects that don't use the package. To get rid of it, first remove the package from your projects, then uninstall the plugin under **Settings | Plugins | Installed**.

This only happens for projects that reference the package themselves. If you just use a library that was built with it, nothing is added to your Rider. To use the syntax there as well, add the package to your project.

Each version of the package supports one Rider release, now 2026.3. If you update Rider before there's a new package, set the property `ConstGenericsRiderCheck` to `false` in your project file. You can then build, but the editor will show errors.

The debugger hasn't been tested in Rider yet.

## The syntax

### Parameters

Write the type of the constant before the name: `<int N>`. This works for classes, structs, records, interfaces, delegates, methods and local functions, next to ordinary type parameters and in any order.

In the type or method, `N` is a value of that type. You can use it in any expression, for example as the size of an array. It isn't a type.

It also works where C# asks for a constant: in a `case`, in patterns and as the value of a `const`. [Attributes](#limitations) are the exception.

```csharp
public class Protocol<int Version>
{
    private const int Next = Version + 1;

    public string Compare(int other) => other switch
    {
        Version => "the same",
        Next => "one newer",
        < Version => "older",
        _ => "much newer",
    };
}
```

The type of the constant is a single name. For `int?`, `string?` or `System.DayOfWeek`, use a parameter for the type too (`<T, T Value>`), or add a `using`.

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
| Integers (not `nint` and `nuint`) | `400`, `-1`, `0xFF`, `4_000_000_000`, `'m'` |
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
    private Setting<int, (Header > 8 ? 1 : 0)>? _choice;    // comparisons and ? : need parentheses
    private Setting<string, "a" + "b">? _text;
}
```

Comparisons, `&&`, `||` and `? :` need parentheses, because their `<`, `>` and `?` could also belong to the types.

### Calculations with parameters

An argument can also be calculated from parameters. The compiler knows the result as soon as it knows the parameters:

```csharp
Grid<3, 2> taller = new Grid<2, 2>().AddRow();
// Grid<4, 2> wrong = new Grid<2, 2>().AddRow();       // error: it's a Grid<3, 2>

public class Grid<int Rows, int Columns>
{
    public Grid<Rows + 1, Columns> AddRow() => new();
    public Grid<Rows, Columns * 2> Widen() => new();
}
```

Calculations also work in base classes, interfaces, constraints and the fields of structs:

```csharp
public class Text<int MaxLength>
{
    public int Max => MaxLength;
}

public class QuotedText<int MaxLength> : Text<MaxLength + 2>;       // two more, for the quotes

public class Column<T, int Size> where T : Text<Size - 1>           // the first byte has the length
{
    public string Definition(T text) => $"VARCHAR({text.Max})";
}
```

So `QuotedText<10>` is a `Text<12>`, and fits a `Column<QuotedText<10>, 13>`.

You can use the same operators as in other arguments, also with `string`, `bool` and enums. The compiler simplifies calculations with integers, so `Rows + 1 + 1`, `2 + Rows` and `Rows + 2` are the same type.

A type or method can use itself with another constant. This is calculated while the program compiles or runs, one step at a time:

```csharp
public static class Numbers
{
    public static int Sum<int N>() => N == 0 ? 0 : N + Sum<N - 1>();

    public static int FortyFive => Sum<9>();
    // public static int Endless => Sum<-1>();       // error CG0007: this never ends
}
```

The compiler follows such calls up to 10,000 steps, then it reports an error. It can't do that if a call depends on a value that is only known when the program runs. A recursion like that ends with a stack overflow if it never stops, as in ordinary C#.

A property that calls `new()` for itself never ends either, so create the value when it's needed:

```csharp
public class Tower<int Floors>
{
    private Tower<Floors + 1>? _higher;
    public Tower<Floors + 1> Higher => _higher ??= new();       // not { get; } = new();
}
```

### Equal constants

What counts is the value: `Setting<int, 'm'>`, `Setting<int, 109>` and `Setting<int, 100 + 9>` are the same type. `Setting<object, 5>` and `Setting<object, 5L>` are different types, because an `int` isn't a `long`.

### `null`

`null` needs a type that allows it, as everywhere in C#. `Setting<int, null>` is an error, and `Setting<object, null>` gives warning CS8625 if nullable reference types are on. Write `Setting<int?, null>` and `Setting<object?, null>`.

## Libraries

A library can have const generics in its public types. A project that uses such a library gets the syntax too, because NuGet also passes the package on. If you'd rather not pass it on, set `PrivateAssets="all"` on the reference to ConstGenerics, and also reference it in the projects that need the syntax.

Without the package, other code sees the types that stand for the constants (see [How it works](#how-it-works)). So do reflection, stack traces and `typeof(…).Name`. A calculated type in a signature, such as the `Matrix<Rows + 1, Columns>` of `AddRow()`, is an `object` for them.

A type or method with a calculated constant in a base class, an interface, a constraint or the field of a struct has one more type parameter for each such calculation in the compiled code: `QuotedText<int MaxLength> : Text<MaxLength + 2>` becomes `QuotedText<MaxLength, X> : Text<X>`. C# with the package never shows it, but reflection does. So `typeof(QuotedText<>).MakeGenericType(…)` needs two types, and a dependency injection container can't make a `QuotedText<>` that's registered as an open generic type. `QuotedText<10>` works as usual. If you add, change or remove such a calculation in a library, rebuild the projects that use it.

## Limitations

- `[Attribute(N)]` doesn't compile, because .NET stores the value of an attribute only once for all constants. For the same reason, `const decimal Copy = N;` doesn't compile. All other types do.
- The members of a `ref struct` can't use calculations such as `Rows + 1`, unless the struct also has the same one in an interface, a constraint or a field. The error is CG0006.
- A type can't be its own base class with another constant, as always in C#: `class Down<int N> : Down<N - 1>`. It also can't need itself with ever other constants in an interface, a constraint or a field of a struct: `class Step<int N> : INext<Step<N + 1>>` is error CG0007.
- C# infers `N` from a `Matrix<N, 2>`, but not from a `Matrix<N + 1, 2>`. Write the constant there: `Shrink<2>(matrix)`.
- C# can't know that `case N:` and `case 5:` are the same for `N` = 5. The first one that fits counts.
- The first use of a calculated type takes longer, because the program looks up the type when it runs. It hasn't been tested with Native AOT.
- A type has one body for all constants. There's nothing like template specialization in C++. Use `if (N == 404)`, overloads or derived classes.
- In an expression, don't write a space before the `<` of a constant: `Tools.Twice <5>()` is read as a comparison. Without spaces it's the other way round: the two comparisons in `F(a<9, b>(2))` are read as type arguments, as C# already does with `F(a<c, b>(2))`. Write `a < 9`.
- Two types with the same name need a different number of parameters, as always in C#. So there can't be both `A<int N>` and `A<string S>`.

## Diagnostics

| ID | Severity | What it means, and what to do |
|---|---|---|
| CG0001 | Error | The package can't extend this version of the C# compiler. Update the package |
| CG0002 | Error | The constant doesn't fit the parameter: `'Status' is a constant of type 'int', so it can't be "text"`. Use a [constant of the right type](#arguments) |
| CG0003 | Error | The project targets a framework older than .NET 8. Target .NET 8 or later |
| CG0004 | Error | The package didn't find the C# compiler of the .NET SDK, so it can't start it. The message shows where it looked |
| CG0005 | Error | Only in Rider: its [plugin](#jetbrains-rider) doesn't run yet. The message says what to do, usually to restart Rider and accept the plugin |
| CG0006 | Error | A [calculated constant](#calculations-with-parameters) such as `Rows + 1` can't be used here. The message says why. See [Limitations](#limitations) |
| CG0007 | Error | A [recursion](#calculations-with-parameters) never ends: `'Sum<-1>()' never ends`. Add a condition that ends it, or start with another constant. A type whose [base types, constraints or fields](#limitations) never end has this error too. Rider only shows this when you build |

## Settings

| Property in the project file | Meaning |
|---|---|
| `ConstGenericsCompilerServer` | `false` compiles without a compiler server. This is slower, but leaves no process running. |
| `ConstGenericsRiderCheck` | `false` doesn't add the plugin to [JetBrains Rider](#jetbrains-rider), and doesn't ask for it. |
| `ConstGenericsAddRiderPlugin` | `true` also adds the plugin for a project that only gets the package through a library. The library's package can set it in a `buildTransitive` file. |

## Contributing

[CONTRIBUTING.md](CONTRIBUTING.md) explains how the repository is organized, how to build and test it, and how to try your own build of the package in another solution.

## License

[Apache 2.0](LICENSE.txt). Harmony has the MIT license, see [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md).

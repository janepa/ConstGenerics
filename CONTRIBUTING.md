# Contributing

Bug reports are welcome. For a bug, please add a small example that shows it, and say which version of the package, the SDK and the editor you use.

**Before you start a pull request, please open an issue first**, so that we can agree on the change before you put work into it.

- [Build and test](#build-and-test)
- [Tests in Visual Studio](#tests-in-visual-studio)
- [Tests in VS Code and Rider](#tests-in-vs-code-and-rider)
- [The Rider plugin](#the-rider-plugin)
- [Projects](#projects)
- [Where to start](#where-to-start)
- [Try the package in another solution](#try-the-package-in-another-solution)
- [Find out what the extension does](#find-out-what-the-extension-does)
- [Releases](#releases)
- [Implementation notes](#implementation-notes)

## Build and test

You need the .NET 11 SDK.

```
dotnet build ConstGenerics.slnx
dotnet test --project tests/ConstGenerics.Tests
dotnet run --project samples/ConstGenerics.Examples
dotnet run --project samples/ConstGenerics.Examples -- Matrix Money
```

Build before you open the solution in Visual Studio. The sample uses the package from `artifacts/package`, and without a build it isn't there yet: then the sample has errors until you build and open the solution again. After a change in the extension, restart Visual Studio, because it keeps using the old one until then.

Most tests extend the compiler in their own process and compile a few lines with it, so they take milliseconds. To add one, add a line of data to `ConstantTests`, `DeclarationTests` or `ErrorTests`.

The tests in [Combinations](tests/ConstGenerics.Tests/Combinations) use const generics together with the other features of C#. Each is a small program. The tests of the editors also open the code of all of them, as one file, and none may show an error in it. So a test that you add there is also checked in Visual Studio, VS Code and Rider.

`RandomProgramTests` writes random programs in two ways: with const generics, and as ordinary C# with a class for each set of constants. Both must do the same. It also breaks the programs at random places, as typing does. A test that fails says the number of the program, which is always the same one. After a change in the extension, try many more:

```
$env:CONST_GENERICS_PROGRAMS = 1500
dotnet test --project tests/ConstGenerics.Tests
```

`PackageTests` packs the package, and runs real builds with it: it installs, comments out and removes the package, and compares the errors with those of ordinary C#. This takes about 20 seconds.

`OrdinaryCodeTests` checks that the extension changes nothing in ordinary C#: with and without the package, code must be parsed as by the original compiler. It uses the code of this repository. After a change in the parser, let it use much more:

```
$env:CONST_GENERICS_CORPUS = 'C:\repos'
dotnet test --project tests/ConstGenerics.Tests
```

## Tests in Visual Studio

These tests start the installed Visual Studio 2026, open a solution that uses a freshly packed package, and compare the Error List with the `//! error` marks in the code. They install, update, comment out and remove the package in an open solution. They also test typing, completion, tooltips, Go to Definition and the debugger. `RepositoryTests` opens and builds a copy of this repository itself.

```
dotnet test --project tests/ConstGenerics.VisualStudio.Tests
```

While you work on something, run only the tests for it. This also works in VS Code and Rider:

```
dotnet test --project tests/ConstGenerics.VisualStudio.Tests --filter-class "*EditorTests"
```

Visual Studio runs on a desktop that you don't see, next to any that you have open. Only one runs at a time, because each takes a few gigabytes of memory. Starting it and loading the solution takes most of the time, so most test classes share one. Give a test a Visual Studio of its own only if it needs one that hasn't seen the package before. They aren't part of the default build. Run them before a release, and after an update of Visual Studio. GitHub runs them every week ([visual-studio.yml](.github/workflows/visual-studio.yml)).

## Tests in VS Code and Rider

They do the same in the installed VS Code (with the C# extension) and Rider, with the same solution. Each uses settings folders of its own, so yours stay as they are. Here too, only one instance of each runs at a time. The three test projects can run at the same time, which needs about 8 GB of free memory.

```
dotnet test --project tests/ConstGenerics.VSCode.Tests
dotnet test --project tests/ConstGenerics.Rider.Tests
```

Rider only starts if it's activated. So its tests copy the file with your licence to their own settings folder, and delete the copy at the end. `InstallationTests` starts a Rider without the plugin, and checks that the package adds it. After the restart, that Rider also types what `CompletionTests` checks. GitHub runs the tests in VS Code every week ([vscode.yml](.github/workflows/vscode.yml)), but can't run those in Rider.

## The Rider plugin

The plugin is compiled against an installed Rider, so it isn't part of the default build:

```
dotnet build src/ConstGenerics.Rider -c Release -t:BuildRiderPlugin -p:Version=1.0.0-local.1
dotnet pack src/ConstGenerics.Package -c Release -o artifacts/feed -p:Version=1.0.0-local.1 -p:RiderPlugin=C:\...\artifacts\rider\ConstGenerics.Rider.1.0.0-local.1.zip
```

A package without `-p:RiderPlugin` works everywhere except in Rider. Both need the same version.

The sample in this repository uses the files of the package without NuGet, so nothing adds the plugin for it. To open it in Rider, install the zip with **Settings | Plugins | ⚙ | Install Plugin from Disk**.

The task `AddRiderPlugin` adds the plugin when Rider loads a project ([RiderPlugin.cs](src/ConstGenerics.BuildTasks/RiderPlugin.cs)). It does what Rider's own installer does, so Rider asks the user before it runs the plugin:

| In Rider's settings folder | |
|---|---|
| `plugins/ConstGenerics-<version>` | The plugin. Each version has its own folder, because Rider has the files of the running one open. The new version deletes the old ones. |
| `alien_plugins.txt` | The plugins that Rider asks about at its next start. Not for an update of a plugin that runs. |
| `disabled_plugins.txt` | Only read: a plugin that the user disabled stays disabled. |
| `options/pluginUpdateSources.xml` | Where each plugin comes from. Without it, Rider warns that it can't update the plugin. |

The plugin repeats the rules of the compiler extension for Rider's engine. If you change one, change the other. If part of the engine isn't what the plugin expects, it patches nothing, and builds in Rider stop with CG0005.

Rider keeps what it has read from the files when it closes. `OutdatedFiles` has it read them again after the package or the plugin was added, updated or removed.

On Windows, the engine can only be patched if .NET ignores the machine code it ships with and compiles it when Rider starts. That has to include every assembly that builds on the patched ones. Otherwise .NET places some fields differently than the remaining machine code expects, and Rider reads wrong values or crashes. [AssembliesToCompile.txt](src/ConstGenerics.Rider/Rider/org/janepa/constgenerics/AssembliesToCompile.txt) lists them, and a test compares the list with the installed Rider.

For a new Rider release, change `RiderVersion` and `RiderBuild` in the project file and the version in [rider.yml](.github/workflows/rider.yml), then run the tests in Rider.

## Projects

| Folder | What it is |
|---|---|
| `src/ConstGenerics` | The runtime library (`net8.0` and `net11.0`): `IConst<T>` and the types that stand for constants. |
| `src/ConstGenerics.CompilerExtension` | The patches for the C# compiler, and the analyzer that reports CG0001 and CG0002 (`netstandard2.0`, Roslyn 5.12). Harmony is embedded in it. |
| `src/ConstGenerics.Editor` | What only an editor needs: completion of constants, and everything that lets a running compiler service switch to const generics without showing false errors. |
| `src/ConstGenerics.StartupHook` | Loads the extension into the compiler, its server or the service of an editor (`net8.0` and `net11.0`). Builds use the one for .NET 11. Editors use the one for .NET 8, because Visual Studio and VS Code run the compiler on .NET 10, which can't load the other. |
| `src/ConstGenerics.Compiler` | A small program that builds on Windows run instead of the compiler (`net11.0`). It runs the real one with the startup hook. |
| `src/ConstGenerics.BuildTasks` | The build tasks that editors run when they load a project: `ExtendEditor` for Visual Studio and VS Code, `AddRiderPlugin` for Rider. |
| `src/ConstGenerics.Package` | Packs all of this into the NuGet package, with the MSBuild targets. |
| `src/ConstGenerics.Rider` | See [The Rider plugin](#the-rider-plugin). |
| `src/Shared` | Names and the log, compiled into several projects. |
| `samples/ConstGenerics.Examples` | Runnable examples, one in each file. `Program.cs` runs all of them, or only those you name. |
| `tests/ConstGenerics.Tests` | See [Build and test](#build-and-test). |
| `tests/ConstGenerics.VisualStudio.Tests` | See [Tests in Visual Studio](#tests-in-visual-studio). |
| `tests/ConstGenerics.VSCode.Tests`, `tests/ConstGenerics.Rider.Tests` | See [Tests in VS Code and Rider](#tests-in-vs-code-and-rider). |
| `tests/Shared` | The solution that the tests open in the editors, and how they start one on a hidden desktop. |

Every project copies its output to `artifacts/package/<configuration>`, in the layout of the package. The samples use the package from there.

## Where to start

| To change | Look at |
|---|---|
| What can be between the `<>` | `Patches.Parser.cs` |
| What a constant becomes, and which type it has | `Patches.Arguments.cs` and `Constants.cs` |
| What `int N` becomes, and what `N` means in an expression | `Patches.Parameters.cs` |
| Calculations such as `Rows + 1` | `Calculations.cs`, and `Calculation.cs` in `src/Shared` |
| `case N:`, patterns and `const int Next = N + 1;` | `Patches.Patterns.cs` and `Patches.Constants.cs` |
| Where a calculation can't be used (CG0006) | `Patches.Checks.cs` |
| When a recursion counts as endless (CG0007) | `Recursion.cs` |
| Calculations in base classes, interfaces, constraints and structs | `ExtraParameters.cs`, `Emission.ExtraParameters.cs` and `Patches.ExtraParameters.cs` |
| How types are shown in errors and tooltips | `Patches.Display.cs` |
| What the compiler's messages say | `Patches.Messages.cs` |
| What Go to Definition, Rename and Find References see | `Patches.SemanticModel.cs` |
| Colours, and what editors find for a word in a declaration | `Patches.Editor.cs` |
| The completion list | `ConstantCompletion.cs` |
| What Visual Studio does when the package is installed | `CompilerExtension.cs`, then `EditorSupportImplementation.cs` |
| What Rider accepts and shows | `EnginePatches.cs` in `src/ConstGenerics.Rider` has the list of all patches |
| How the package gets into a build | `ConstGenerics.targets` in `src/ConstGenerics.Package/build` |

## Try the package in another solution

```
dotnet pack src/ConstGenerics.Package -c Release -o artifacts/feed -p:Version=1.0.0-local.1
```

Add `artifacts/feed` as a package source of the other solution, and reference that version. Use a new version each time, because NuGet doesn't look at a package again that it has unpacked before.

## Find out what the extension does

Make the folder `%TEMP%\ConstGenerics\logs`. While it exists, each process that has the extension writes a log there: the compiler, its server, Visual Studio (`devenv`), its service (`DevHub`), VS Code's language server and builds (`dotnet`, `MSBuild`). Delete the folder when you're done.

## Releases

Push a tag such as `v1.0.0-beta.1`. The tag is the version. [release.yml](.github/workflows/release.yml) builds, tests and packs, with the Rider plugin, then waits for approval before it publishes to NuGet. Its first lines explain the one-time setup.

Before a release, run the tests in Visual Studio, VS Code and Rider.

## Implementation notes

### The syntax tree

An editor, a formatter or another analyzer can meet any syntax tree, so there are no new kinds of nodes:

- In `class A<T, int N>`, `N` is an ordinary type parameter, with `int` in the place of the `in` or `out` of a variant one (`VarianceKeyword`).
- A literal as an argument is an `IdentifierNameSyntax` whose token is the literal.
- An expression as an argument is an `ArrayTypeSyntax` without an element type, with the expression as its size.

The parser first tries to read type arguments as C# does. Only if that fails, and only in a file with the symbol `CONST_GENERICS`, it looks for constants. So ordinary code is never read in another way.

### The patches

- They're applied all together or not at all. Before the first, `Patches.CheckMembers` looks up everything in the compiler that they use. If anything is missing, CG0001 says what.
- The patches use internal parts of Roslyn directly. `Krafs.Publicizer` makes that possible: only for the build, it isn't in the package.
- The compiler in VS Code is newer than the one in the SDK, and some of its members have changed. `Completed` and `BoundNodes` make up for the differences. To test with it, copy the output of the unit tests, delete `ConstGenerics.Tests.deps.json` in the copy, and replace the `Microsoft.CodeAnalysis` files with those from the folder `.roslyn` of the C# extension. It also needs `System.IO.Hashing`, `System.Composition*` and `Microsoft.DiaSymReader` from there. Leave out `PackageTests`, which build this repository.
- Rider has its own build of Roslyn too, in `lib/ReSharperHost/NetCore`. Some helpers are missing there, such as Roslyn's own `SequenceEqual`, which the compiler prefers to that of LINQ in some places. If one is used, CG0005 no longer appears in Rider, and `InstallationTests` fails. The unit tests run with it in the same way.
- .NET inlines small methods, and a patch has no effect on a copy. `InlinedCopies` has the methods compiled again that could have one. It can't find the callers of virtual methods, so don't patch small ones: `LoadTypeParameters` had no effect in Visual Studio when it was a patch of the property `TypeParameters`. If `CONST_GENERICS_WARM_UP` is set, to 25 for example, the unit tests use the compiler for that many seconds before it's extended, like an editor.

### Calculations

`Matrix<Rows + 1, Columns>` becomes `Matrix<Binary<int, int, Add, Rows, …1>, Columns>`: a type that stands for the calculation. The compiler simplifies it, so equal calculations are the same type, and as soon as all parameters are known it's the ordinary type of a constant.

.NET doesn't know that. For it, `Binary<int, int, Add, …2, …1>` and the type for 3 are different. So no calculation may be left when the program runs:

- A method that uses a calculated type is split (`BodyMover`). Its body moves to a hidden generic method, with a type parameter for each calculation. The original calculates the constants when it's called for the first time, and makes a delegate for the hidden method with them (`Method.cs` in the runtime library).
- In a signature or a field, the calculated type is `object`, and a custom modifier has the real one (`Signatures.cs`). The compiler reads it from there when another project uses the library. Rider does too (`CompiledTypePrefix`), but it reads modifiers without the type parameters around them, so `CompiledParameterPostfix` finds them. The project `Compiled` in the test solution uses such a library.
- A base class can't be `object`, and the size of a struct must be known. So a type with a calculation there has an extra type parameter for it, which only exists in the compiled code: `class Longer<int N> : Row<N + 1>` is written as `class Longer<N, X> : Row<X>`, and `Longer<5>` as `Longer<5, 6>`.

### Extra type parameters

- `ExtraParameters.cs` finds the calculations: those in base classes, interfaces, constraints and the fields of structs, and those that the types there need themselves. Each belongs to the innermost type or method whose parameters it uses. Their order is alphabetical, or that of the method that's overridden or implemented, because .NET compares them by position.
- `Emission.ExtraParameters.cs` writes them. The name of the type stays `` Longer`1 ``, and that of the parameter is `<N + 1>`, which C# can't have. Its constraint `IConst<int>` has the calculation in a modifier.
- `Patches.ExtraParameters.cs` hides them again when the compiler reads a library. The plugin does the same in `CompiledTypes.cs`.
- In a hidden method, `Longer<N + 1>` needs type parameters of that method for its extra arguments too. Until the code is written, they're in the modifiers of the last type argument (`ExtraParameters.Mark`).
- A calculation that has an extra parameter is an ordinary type for .NET. So it needs neither a hidden method nor an `object`.

### Endless recursion

`Recursion.cs` follows the calls and the types that a program surely uses, with their constants, through conditions that it can calculate. An error comes after 10,000 steps. It gives up without one if a condition depends on something else, or if the constants get too large to go on.

### Builds

The compiler must be extended before it reads the first file, and analyzers are loaded too late for that. So on Windows, the package replaces the compiler with `ConstGenerics.Compiler` (`CscToolExe`), which runs the real one with a startup hook. It has an `.exe` for each kind of processor (`win-x64`, `win-arm64`, `win-x86`), and the build takes the one that the SDK is for, with the SDK's own .NET runtime. The hook also needs its own compiler server, because the usual one is shared with projects that don't have the package. The server's name depends on the package's path and version, so an update gets a new one.

`csc` mostly just sends its work to that server. Extending the compiler takes about half a second, so the hook only does it in the process that compiles. For that, it puts its own method in the field where `csc` keeps the one that compiles without a server. If a new SDK doesn't have that field, `csc` is extended right away: that works too, but each project takes longer.

### Visual Studio

Visual Studio checks code in a service, `DevHub.exe`, and types and completes in its own process, `devenv.exe`. Both have a compiler. Hovering and Go to Definition also use the one in `devenv.exe`, so they can fail while the Error List is right.

1. When Visual Studio loads a project, it runs a design-time build. The task `ExtendEditor` asks the .NET runtime of the service to run the startup hook. It uses the same channel as diagnostic tools do ([ApplyStartupHook](https://github.com/dotnet/diagnostics/blob/main/documentation/design-docs/ipc-protocol.md)).
2. `RequestGate` lets the service's requests wait while the patches are applied. Files that were already parsed are parsed again (`ServiceWorkspace`, `Reparsing`), and requests that were running start again (`RunningRequests`). So no results of the unpatched compiler reach the Error List.
3. In `devenv.exe`, the package's completion provider and refactoring extend the compiler, because Visual Studio loads those there.
4. If the task fails, the analyzer extends the service later. Then errors can show for a few seconds.

Visual Studio skips the design-time build when nothing has changed since the last session. So the service changes the file `ConstGenerics.session.txt` in the `obj` folder when it closes, which is an input of that build.

The service keeps the first version of the extension that works, until Visual Studio closes. If a version doesn't fit the compiler, it leaves the reason behind (`Attempts`), and another version tries again, for example after an update of the package. `ExtendEditor` asks the service again for each version. .NET can't load a second hook with the same name, so the first hook runs again and loads the newer extension.

While Visual Studio loads a project, its files are there before its symbols are. `LoadingProjects` recognizes such a project by its options, and reports nothing for it.

In a solution with many projects, Visual Studio can check the open file before the design-time build of its project starts. The package can't do anything before that build, so then errors show for about a second. Only an extension of Visual Studio itself could: when the service is extended before the solution opens, there are no such errors.

### Removing the package

A patched service stays patched until Visual Studio closes, so a project without the package has to be ordinary C# in a patched compiler as well. That's what the symbol `CONST_GENERICS` is for. The package also sets a compiler feature, `const-generics`: Visual Studio doesn't parse a file again when only a symbol changes and the file has no `#if`, but it does when a feature changes.

### Harmony in an `AssemblyResolve` handler

Harmony is loaded from a resource when .NET asks for it. A method that uses Harmony needs it as soon as the method is compiled, and loading an assembly runs our own `AssemblyLoad` handlers. So a handler must not use Harmony itself, but call another method that does. Otherwise it calls itself without end, and takes Visual Studio's service down.

### Messages that aren't ready

The compiler postpones what some messages say (`HasLazyInfo`), because finding out needs attributes that it may just be reading. A patch must not ask such a message for its code or its text. Otherwise the compiler calls itself without end, which takes Visual Studio's service down: an assembly attribute that is declared in the project itself is enough.

### Files that are in use

The compiler server, Visual Studio and its build processes keep the files of the package open while they run. Users don't notice, because each version has a folder of its own. But the sample uses `artifacts/package`, which each build replaces. So `src/Directory.Build.targets` renames an old file before it copies the new one, which Windows allows for files in use.

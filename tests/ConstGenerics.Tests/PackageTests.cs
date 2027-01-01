using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using ConstGenerics.Tests.Shared;
using Xunit;

namespace ConstGenerics.Tests;

/// <summary>Real projects, built with <c>dotnet build</c>: what happens with the package, without it, and when it's removed.</summary>
public abstract partial class PackageTests
{
    [StringSyntax(Language.CSharp)]
    private const string Program = """
        System.Console.WriteLine(new Buffer<byte, 256>().Length);
        class Buffer<T, int Size> { public int Length => Size; }
        """;

    private static string Reference => $"<PackageReference Include=\"ConstGenerics\" Version=\"{Package.Version}\" />";

    // xunit runs the classes at the same time, and the tests in a class one after the other.

    public sealed class Removing : PackageTests
    {
        /// <summary>With an incremental build each time, as a user does it.</summary>
        [Fact]
        public void TheErrorsGoAwayWithThePackageAndComeBackWithoutIt()
        {
            string folder = Create("Toggled", Program);
            string[] before = Errors(Build(folder));
            Assert.NotEmpty(before);
            Assert.All(before, error => Assert.StartsWith("CS", error));

            Write(folder, Reference);
            AssertRuns("256", folder);

            Write(folder, $"<!-- {Reference} -->");
            Assert.Equal(before, Errors(Build(folder)));

            Write(folder, Reference);
            AssertRuns("256", folder);

            Write(folder, "");
            Assert.Equal(before, Errors(Build(folder)));
        }

        /// <summary>A project without const generics builds with and without the package, and has nothing of it afterwards.</summary>
        [Fact]
        public void NothingIsLeftInAnOrdinaryProject()
        {
            string folder = Create("Ordinary", "System.Console.WriteLine(\"ordinary\" + (1 < 2));", Reference);
            string assets = Path.Combine(folder, "obj", "project.assets.json"), package = $"\"ConstGenerics/{Package.Version}\"";
            AssertRuns("ordinaryTrue", folder);
            Assert.Contains(package, File.ReadAllText(assets));
            Assert.True(File.Exists(Path.Combine(folder, "bin", "Debug", "net11.0", "ConstGenerics.dll")));

            Write(folder, "");
            AssertRuns("ordinaryTrue", folder);
            Assert.False(File.Exists(Path.Combine(folder, "bin", "Debug", "net11.0", "ConstGenerics.dll")));
            Assert.DoesNotContain(package, File.ReadAllText(assets));
        }
    }

    public sealed class Installing : PackageTests
    {
        /// <summary>With the version of C# that the framework has by default: 12 for .NET 8.</summary>
        [Theory]
        [InlineData("net8.0")]
        [InlineData("net11.0")]
        public void WorksWithEachTargetFramework(string framework)
        {
            string folder = Create("For-" + framework, Program, Reference, framework);
            Assert.Empty(Errors(Build(folder)));
            string output = Path.Combine(folder, "bin", "Debug", framework), library = Path.Combine(Package.Folder, "unpacked", "constgenerics", Package.Version, "lib", framework, "ConstGenerics.dll");
            Assert.Equal(File.ReadAllBytes(library), File.ReadAllBytes(Path.Combine(output, "ConstGenerics.dll")));

            // The computer may only have a newer .NET.
            var variables = new Dictionary<string, string> { ["DOTNET_ROLL_FORWARD"] = "Major" };
            Assert.Equal("256", Package.Run($"\"{Path.Combine(output, "App.dll")}\"", folder, variables).Output.Trim());
        }

        [Fact]
        public void AnOlderTargetFrameworkIsReported() =>
            Assert.Contains(Errors(Build(Create("Old", "class A;", Reference, "netstandard2.0"))), error => error.StartsWith("CG0003 ConstGenerics requires .NET 8 or later", StringComparison.Ordinal));

        [Fact]
        public void MistakesAreReportedInTheBuild() => Assert.Equal(
            ["CG0002 'Size' is a constant of type 'int', so it can't be \"text\""],
            Errors(Build(Create("Wrong", Program.Replace("256", "\"text\""), Reference))));

        [Fact]
        public void ASecondBuildDoesNotCompileAgain()
        {
            string folder = Create("Twice", Program, Reference), assembly = Path.Combine(folder, "obj", "Debug", "net11.0", "App.dll");
            Assert.Empty(Errors(Build(folder)));
            DateTime built = File.GetLastWriteTimeUtc(assembly);
            Assert.Empty(Errors(Build(folder)));
            Assert.Equal(built, File.GetLastWriteTimeUtc(assembly));
        }
    }

    public sealed class Compilers : PackageTests
    {
        [Theory]
        [InlineData("-p:ConstGenericsCompilerServer=false")]
        [InlineData("-p:UseSharedCompilation=false")]
        [InlineData("-p:_ConstGenericsUseLauncher=false")] // as on Linux and macOS
        [InlineData("-c Release")]
        public void BuildsWith(string option)
        {
            string folder = Create("With" + Regex.Replace(option, @"\W", ""), Program, Reference);
            Assert.Empty(Errors(Build(folder, option)));
        }

        /// <summary>Extending the compiler takes longer than most compilations, so a program that only asks the server doesn't do it.</summary>
        [Theory]
        [InlineData("", false)]
        [InlineData("-p:UseSharedCompilation=false", true)]
        [InlineData("-p:_ConstGenericsUseLauncher=false", true)] // as on Linux and macOS
        public void OnlyTheProcessThatCompilesIsExtended(string option, bool withoutServer)
        {
            Assert.SkipUnless(withoutServer || OperatingSystem.IsWindows(), "The package only uses a compiler server on Windows.");
            string folder = Create("Extended" + Regex.Replace(option, @"\W", ""), Program, Reference);
            string temporary = Path.Combine(folder, "temporary"), logs = Path.Combine(temporary, "ConstGenerics", "logs");
            Directory.CreateDirectory(logs);

            var variables = new Dictionary<string, string> { ["TMP"] = temporary, ["TEMP"] = temporary, ["TMPDIR"] = temporary };
            Assert.Empty(Errors(Package.Run($"build -nologo -v q {option}", folder, variables).Output));

            // The SDK runs csc.dll, csc.exe, or csc on Linux and macOS.
            string csc = Assert.Single(Directory.GetFiles(logs).Select(ReadLog), log => Regex.IsMatch(log, @"startup hook .* in .*[\\/]csc(\.dll|\.exe)?\r?\n"));
            Assert.Equal(withoutServer, csc.Contains("compiler extended"));
            Assert.Matches(@"startup hook .*[\\/]tools[\\/]net11\.0[\\/]ConstGenerics\.StartupHook\.dll in ", csc); // the other one is for editors
        }

        /// <summary>Another package can have a program that reads the project's code with a C# compiler of its own, as MultipleInheritance does.</summary>
        [Theory]
        [InlineData("")]
        [InlineData("-p:_ConstGenericsUseLauncher=false")] // as on Linux and macOS
        public void AnotherProgramInTheBuildCanReadTheCode(string option)
        {
            string root = Package.CreateFolder("Reader" + Regex.Replace(option, @"\W", ""));
            string tool = Path.Combine(root, "Tool"), app = Path.Combine(root, "App"), libraries = AppContext.BaseDirectory;
            WriteProject(tool, "Tool", """
                using System;
                using System.IO;
                using System.Linq;
                using Microsoft.CodeAnalysis.CSharp;

                var options = new CSharpParseOptions(LanguageVersion.Latest, preprocessorSymbols: ["CONST_GENERICS"]);
                int errors = CSharpSyntaxTree.ParseText(File.ReadAllText(args[0]), options).GetDiagnostics().Count();
                Console.WriteLine($"The tool found {errors} errors");
                """, $"<Reference Include=\"{libraries}Microsoft.CodeAnalysis.dll;{libraries}Microsoft.CodeAnalysis.CSharp.dll\" />", "net11.0", "Exe");
            Assert.Empty(Errors(Build(tool)));
            WriteProject(app, "App", Program, Reference, "net11.0", "Exe");
            File.WriteAllText(Path.Combine(app, "Directory.Build.targets"), $"""
                <Project>
                  <Target Name="ReadCode" AfterTargets="Build">
                    <Exec Command="dotnet exec &quot;{Path.Combine(tool, "bin", "Debug", "net11.0", "Tool.dll")}&quot; App.cs" EnvironmentVariables="$(CscEnvironment)" StandardOutputImportance="high" />
                  </Target>
                </Project>
                """);
            Assert.Contains("The tool found 0 errors", Package.Run($"build -nologo -v m {option}", app).Output);
        }

        /// <summary>The program that starts the compiler uses the .NET runtime of the SDK, wherever that is.</summary>
        [Fact]
        public void BuildsWhenAnotherDotnetIsTheUsualOne()
        {
            string folder = Create("Root", Program, Reference);
            string empty = Directory.CreateDirectory(Path.Combine(folder, "empty")).FullName;
            var variables = new Dictionary<string, string> { ["DOTNET_ROOT"] = empty, ["DOTNET_ROOT_X64"] = empty, ["DOTNET_ROOT_ARM64"] = empty };
            Assert.Empty(Errors(Package.Run("build -nologo -v q", folder, variables).Output));
        }

        /// <summary>Spaces and other characters in paths are passed on correctly.</summary>
        [Fact]
        public void BuildsInAFolderWithSpaces() => AssertRuns("256", Create("With spaces & (more)", Program, Reference));
    }

    public sealed class Libraries : PackageTests
    {
        /// <summary>A project that uses a library with const generics can use them without a package reference of its own.</summary>
        [Fact]
        public void AProjectThatReferencesOneCanUseThem()
        {
            string root = Package.CreateFolder("Library");
            string library = Path.Combine(root, "Lib"), app = Path.Combine(root, "App");
            WriteProject(library, "Lib", "public class Buffer<T, int Size> { public int Length => Size; }", Reference, "net8.0", "Library");
            WriteProject(app, "App", "System.Console.WriteLine(new Buffer<byte, 256>().Length);", "<ProjectReference Include=\"../Lib/Lib.csproj\" />", "net11.0", "Exe");
            AssertRuns("256", app);

            // the library keeps it for itself
            WriteProject(library, "Lib", "public class Buffer<T, int Size> { public int Length => Size; }", Reference.Replace("/>", "PrivateAssets=\"all\" />"), "net8.0", "Library");
            Assert.All(Errors(Build(app)), error => Assert.StartsWith("CS", error));
            Assert.NotEmpty(Errors(Build(app)));
        }
    }

    private static string Create(string name, [StringSyntax(Language.CSharp)] string code, string items = "", string framework = "net11.0")
    {
        string folder = Package.CreateFolder(name);
        WriteProject(folder, "App", code, items, framework, framework.StartsWith("net", StringComparison.Ordinal) && !framework.Contains("standard") ? "Exe" : "Library");
        return folder;
    }

    /// <summary>Changes only the project file, as commenting out a line in an editor does.</summary>
    private static void Write(string folder, string items) => WriteProject(folder, "App", null, items, "net11.0", "Exe");

    private static void WriteProject(string folder, string name, [StringSyntax(Language.CSharp)] string? code, string items, string framework, string type)
    {
        Directory.CreateDirectory(folder);
        File.WriteAllText(Path.Combine(folder, name + ".csproj"), $"""
            <Project Sdk="Microsoft.NET.Sdk">
              <PropertyGroup>
                <TargetFramework>{framework}</TargetFramework>
                <OutputType>{type}</OutputType>
                <UseAppHost>false</UseAppHost>
              </PropertyGroup>
              <ItemGroup>
                {items}
              </ItemGroup>
            </Project>
            """);
        if (code is not null)
        {
            File.WriteAllText(Path.Combine(folder, name + ".cs"), code);
        }
    }

    /// <summary>The compiler server may still write to it.</summary>
    private static string ReadLog(string file)
    {
        using var reader = new StreamReader(new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete));
        return reader.ReadToEnd();
    }

    private static string Build(string folder, string options = "") => Package.Run($"build -nologo -v q {options}", folder).Output;

    private static void AssertRuns(string expected, string folder)
    {
        Assert.Empty(Errors(Build(folder)));
        Assert.Equal(expected, Package.Run("run --no-build", folder).Output.Trim());
    }

    /// <summary>The errors and warnings of a build, without places, in a fixed order.</summary>
    private static string[] Errors(string output) =>
        [.. Problem.Matches(output).Select(match => $"{match.Groups[1].Value} {match.Groups[2].Value}").Distinct().Order(StringComparer.Ordinal)];

    [GeneratedRegex(@"(?:error|warning) (\w+): (.*?)(?: \[[^\]]*proj(?:::[^\]]*)?\])?\r?$", RegexOptions.Multiline)]
    private static partial Regex Problem { get; }
}

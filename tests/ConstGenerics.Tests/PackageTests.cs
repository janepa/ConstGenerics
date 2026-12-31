using System;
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
        public void BuildsForEachTargetFramework(string framework)
        {
            string folder = Create("For-" + framework, Program, Reference, framework);
            Assert.Empty(Errors(Build(folder)));
            Assert.True(File.Exists(Path.Combine(folder, "bin", "Debug", framework, "App.dll")));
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

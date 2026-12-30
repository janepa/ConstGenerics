using System.Collections.Generic;
using System.IO;
using System.Linq;
using ConstGenerics.Tests.Shared;
using Xunit;

namespace ConstGenerics.Rider.Tests;

/// <summary>Builds with the variables that Rider sets for them, and a settings folder that belongs to no Rider.</summary>
public sealed class BuildTests
{
    private const string Code = "System.Console.WriteLine(new Buffer<byte, 256>().Length); class Buffer<T, int Size> { public int Length => Size; }";

    private readonly string _folder;
    private readonly Dictionary<string, string> _rider;

    static BuildTests() => Package.HasRiderPlugin = true;

    public BuildTests()
    {
        _folder = Package.CreateFolder("Build");
        string config = Path.Combine(_folder, "settings"), properties = Path.Combine(_folder, "idea.properties");
        Directory.CreateDirectory(config);
        File.WriteAllText(properties, $"idea.config.path={config.Replace('\\', '/')}");
        _rider = new()
        {
            ["JETBRAINS_RESTORE_DESIGN_TIME_BUILD"] = "true",
            ["RIDER_BIN_DIR"] = Path.Combine(Rider.Find(), "lib", "ReSharperHost"),
            ["RIDER_PROPERTIES"] = properties,
        };
        Write("App", Code, $"<PackageReference Include=\"ConstGenerics\" Version=\"{Package.Version}\" />");
    }

    private string[] Added => Directory.Exists(Path.Combine(_folder, "settings", "plugins"))
        ? [.. Directory.GetDirectories(Path.Combine(_folder, "settings", "plugins")).Select(f => Path.GetFileName(f)!)]
        : [];

    [Fact]
    public void InRider_ItAddsThePluginAndSaysWhatToDo()
    {
        (int exitCode, string output) = Build("App", _rider);
        Assert.NotEqual(0, exitCode);
        Assert.Contains("error CG0005: ConstGenerics added its plugin to Rider", output);
        Assert.Equal(["ConstGenerics-" + Package.Version], Added);

        _rider["ConstGenericsRiderPlugin"] = "true";
        _rider["ConstGenericsRiderPluginVersion"] = Package.Version;
        AssertBuilds("App", _rider);
    }

    [Fact]
    public void Elsewhere_NothingHappens()
    {
        _rider.Remove("JETBRAINS_RESTORE_DESIGN_TIME_BUILD");
        AssertBuilds("App", _rider);
        Assert.Empty(Added);
    }

    [Fact]
    public void ItCanBeTurnedOff()
    {
        _rider["ConstGenericsRiderCheck"] = "false";
        AssertBuilds("App", _rider);
        Assert.Empty(Added);
    }

    /// <summary>Whoever only uses a library that is built with the package didn't choose it.</summary>
    [Fact]
    public void AProjectWithoutAReferenceOfItsOwnIsLeftAlone()
    {
        Write("User", "System.Console.WriteLine();", "<ProjectReference Include=\"../App/App.csproj\" />");
        AssertBuilds("App", []);
        AssertBuilds("User", _rider, "--no-dependencies");
        Assert.Empty(Added);
    }

    private static void AssertBuilds((int ExitCode, string Output) build) => Assert.True(build.ExitCode == 0 && !build.Output.Contains("CG0005"), build.Output);

    private void AssertBuilds(string project, Dictionary<string, string> variables, string options = "") => AssertBuilds(Build(project, variables, options));

    private (int ExitCode, string Output) Build(string project, Dictionary<string, string> variables, string options = "") =>
        Package.Run($"build -nologo -v q {options}", Path.Combine(_folder, project), variables);

    private void Write(string project, string code, string items)
    {
        string folder = Path.Combine(_folder, project);
        Directory.CreateDirectory(folder);
        File.WriteAllText(Path.Combine(folder, project + ".cs"), code);
        File.WriteAllText(Path.Combine(folder, project + ".csproj"), $"""
            <Project Sdk="Microsoft.NET.Sdk">
              <PropertyGroup>
                <TargetFramework>net11.0</TargetFramework>
                <OutputType>Exe</OutputType>
                <UseAppHost>false</UseAppHost>
              </PropertyGroup>
              <ItemGroup>
                {items}
              </ItemGroup>
            </Project>
            """);
    }
}

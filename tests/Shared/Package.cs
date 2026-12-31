using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;

namespace ConstGenerics.Tests.Shared;

/// <summary>The NuGet package, packed once for each run of a test project.</summary>
internal static class Package
{
    /// <summary>A folder of its own for each test project, because they may run at the same time.</summary>
    public static readonly string Folder = Path.Combine(Repository.Folder, "artifacts", "tests", typeof(Package).Assembly.GetName().Name!);

    private static readonly Lock PackLock = new();
    private static readonly Lazy<string> Packed = new(() => Pack(""));
    private static readonly Lazy<string> PackedUpdate = new(() => Pack(".1"));
    private static readonly Lazy<string> PackedFailure = new(() => Pack(".0"));

    /// <summary>Also builds the Rider plugin into the package, which only works on a computer with Rider.</summary>
    public static bool HasRiderPlugin { get; set; }

    /// <summary>The plugin that is in the package.</summary>
    public static string RiderPlugin => Path.Combine(Folder, "rider", $"ConstGenerics.Rider.{Version}.zip");

    /// <summary>A new version each time: NuGet doesn't look at a package again that it has unpacked before.</summary>
    public static string Version => Packed.Value;

    /// <summary>A later version, to test an update.</summary>
    public static string UpdatedVersion => PackedUpdate.Value;

    /// <summary>An earlier version than <see cref="UpdatedVersion"/>, for <see cref="MakeFail"/>.</summary>
    public static string FailingVersion => PackedFailure.Value;

    /// <summary>
    /// Replaces the compiler extension in <see cref="FailingVersion"/>, which has to be restored before, with one that doesn't fit
    /// the compiler of the editor, and so leaves only the reason behind.
    /// </summary>
    public static void MakeFail()
    {
        string folder = CreateFolder("failing");
        File.WriteAllText(Path.Combine(folder, "ConstGenerics.CompilerExtension.csproj"), """
            <Project Sdk="Microsoft.NET.Sdk"><PropertyGroup><TargetFramework>netstandard2.0</TargetFramework></PropertyGroup></Project>
            """);
        File.WriteAllText(Path.Combine(folder, "CompilerExtension.cs"), /*lang=c#-test*/ """
            namespace ConstGenerics
            {
                public static class CompilerExtension
                {
                    public static string Apply(bool inEditor)
                    {
                        System.AppDomain.CurrentDomain.SetData("ConstGenerics.CompilerExtension", "a member is missing");
                        return "a member is missing";
                    }
                }
            }
            """);
        string target = Path.Combine(Folder, "unpacked", "constgenerics", FailingVersion, "analyzers", "dotnet", "cs");
        (int exitCode, string output) = Run($"build \"{folder}\" -o \"{target}\" -v q -nologo");
        if (exitCode != 0)
        {
            throw new InvalidOperationException(output);
        }
    }

    /// <summary>Settings for a folder with test projects: this package, and nothing left behind in the user's own folder of packages.</summary>
    public static void WriteNuGetConfig(string folder) => File.WriteAllText(Path.Combine(folder, "nuget.config"), $"""
        <configuration>
          <packageSources><clear /><add key="feed" value="{Path.Combine(Folder, "feed")}" /><add key="nuget.org" value="https://api.nuget.org/v3/index.json" /></packageSources>
          <packageSourceMapping><clear /><packageSource key="feed"><package pattern="ConstGenerics" /></packageSource><packageSource key="nuget.org"><package pattern="*" /></packageSource></packageSourceMapping>
          <config><add key="globalPackagesFolder" value="{Path.Combine(Folder, "unpacked")}" /></config>
        </configuration>
        """);

    /// <summary>A new, empty folder for a test, with nothing of this repository's own settings.</summary>
    public static string CreateFolder(string name)
    {
        string folder = Path.Combine(Folder, "work", $"{DateTime.UtcNow:yyyyMMdd-HHmmss}-{Environment.ProcessId}", name);
        Directory.CreateDirectory(folder);
        foreach (string file in new[] { "Directory.Build.props", "Directory.Build.targets", "Directory.Packages.props" })
        {
            File.WriteAllText(Path.Combine(folder, file), "<Project />");
        }

        WriteNuGetConfig(folder);
        return folder;
    }

    /// <summary>Runs dotnet, and returns its exit code and what it wrote.</summary>
    public static (int ExitCode, string Output) Run(string arguments, string? folder = null, IReadOnlyDictionary<string, string>? variables = null)
    {
        var start = new ProcessStartInfo("dotnet", arguments) { RedirectStandardOutput = true, UseShellExecute = false, WorkingDirectory = folder ?? Repository.Folder };

        // Otherwise a build process that keeps running would also keep this output open.
        start.Environment["MSBUILDDISABLENODEREUSE"] = "1";
        start.Environment["DOTNET_CLI_UI_LANGUAGE"] = "en";
        foreach ((string name, string value) in variables ?? new Dictionary<string, string>())
        {
            start.Environment[name] = value;
        }

        using Process process = Process.Start(start)!;
        string output = process.StandardOutput.ReadToEnd();
        process.WaitForExit();
        return (process.ExitCode, output);
    }

    private static string Pack(string suffix)
    {
        lock (PackLock) // they use the same folder for the build
        {
            return PackNow(suffix);
        }
    }

    private static string PackNow(string suffix)
    {
        DeleteOldFolders();
        string version = $"0.0.0-test.{DateTime.UtcNow:yyyyMMddHHmmss}{suffix}";
        string plugin = "";
        if (HasRiderPlugin)
        {
            string folder = Path.Combine(Folder, "rider");
            (int failed, string errors) = Run($"build src/ConstGenerics.Rider -c Release --artifacts-path \"{Path.Combine(Folder, "build")}\" -t:BuildRiderPlugin -p:Version={version} \"-p:RiderPluginOutput={folder}/\" -v q -nologo");
            plugin = failed == 0 ? $" \"-p:RiderPlugin={Path.Combine(folder, $"ConstGenerics.Rider.{version}.zip")}\"" : throw new InvalidOperationException(errors);
        }

        (int exitCode, string output) = Run($"pack src/ConstGenerics.Package -c Release -o \"{Path.Combine(Folder, "feed")}\" -p:Version={version} -p:PackageLayout=\"{Path.Combine(Folder, "layout")}/\"{plugin} --artifacts-path \"{Path.Combine(Folder, "build")}\" -v q -nologo");
        return exitCode == 0 ? version : throw new InvalidOperationException(output);
    }

    /// <summary>The folders of earlier runs. One that is in use stays.</summary>
    private static void DeleteOldFolders()
    {
        string[] folders = [Path.Combine(Folder, "work"), Path.Combine(Folder, "unpacked", "constgenerics"), Path.Combine(Folder, "feed"), Path.Combine(Folder, "rider")];
        foreach (string folder in folders.Where(Directory.Exists))
        {
            foreach (FileSystemInfo old in new DirectoryInfo(folder).GetFileSystemInfos().Where(f => f.CreationTimeUtc < DateTime.UtcNow.AddHours(-1)))
            {
                try
                {
                    if (old is DirectoryInfo directory)
                    {
                        directory.Delete(recursive: true);
                    }
                    else
                    {
                        old.Delete();
                    }
                }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException)
                {
                    // a compiler server or an editor still has it open
                }
            }
        }
    }
}

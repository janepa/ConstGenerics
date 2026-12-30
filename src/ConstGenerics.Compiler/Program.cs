using System;
using System.Diagnostics;
using System.IO;
using System.Security.Cryptography;
using System.Text;

namespace ConstGenerics;

/// <summary>
/// Runs the C# compiler of the .NET SDK with <c>ConstGenerics.StartupHook</c>, and with a compiler server of its own:
/// the usual server has parsed files before, and also compiles projects without this package.
/// </summary>
internal static class Program
{
    private static int Main()
    {
        if (Environment.GetEnvironmentVariable(Names.CompilerVariable) is not { Length: > 0 } compiler || !File.Exists(compiler))
        {
            Console.Error.WriteLine($"error CG0004: ConstGenerics did not find the C# compiler of the .NET SDK ('{Environment.GetEnvironmentVariable(Names.CompilerVariable)}').");
            return 1;
        }

        // <dotnet>\sdk\<version>\Roslyn\bincore\csc.dll
        string dotnet = Path.GetFullPath(Path.Combine(Path.GetDirectoryName(compiler), "..", "..", "..", ".."));
        string server = Environment.GetEnvironmentVariable(Names.ServerVariable) == "false" ? "" : $" /shared:const-generics-{Id(compiler)}";
        var start = new ProcessStartInfo(Path.Combine(dotnet, "dotnet.exe"), $"exec \"{compiler}\"{server} {Arguments()}") { UseShellExecute = false };
        start.EnvironmentVariables["DOTNET_STARTUP_HOOKS"] = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "ConstGenerics.StartupHook.dll");
        start.EnvironmentVariables["DOTNET_ROOT"] = dotnet;
        using Process process = Process.Start(start);
        process.WaitForExit();
        return process.ExitCode;
    }

    /// <summary>This program's arguments, exactly as they were given.</summary>
    private static string Arguments()
    {
        string line = Environment.CommandLine;
        int end = line.StartsWith("\"", StringComparison.Ordinal) ? line.IndexOf('"', 1) + 1 : line.IndexOf(' ');
        return end <= 0 ? "" : line.Substring(end).TrimStart();
    }

    /// <summary>A server only fits one user, one compiler and one build of the extension.</summary>
    private static string Id(string compiler)
    {
        string tools = AppDomain.CurrentDomain.BaseDirectory;
        string extension = Path.GetFullPath(Path.Combine(tools, "..", "analyzers", "dotnet", "cs", "ConstGenerics.CompilerExtension.dll"));
        long time = Math.Max(File.GetLastWriteTimeUtc(extension).Ticks, File.GetLastWriteTimeUtc(Path.Combine(tools, "ConstGenerics.StartupHook.dll")).Ticks);
        using SHA256 hash = SHA256.Create();
        byte[] bytes = hash.ComputeHash(Encoding.UTF8.GetBytes($"{Environment.UserName}|{compiler}|{extension}|{time}".ToUpperInvariant()));
        return BitConverter.ToString(bytes, 0, 10).Replace("-", "").ToLowerInvariant();
    }
}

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
    private static int Main(string[] arguments)
    {
        string? compiler = Environment.GetEnvironmentVariable(Names.CompilerVariable);
        if (!File.Exists(compiler))
        {
            Console.Error.WriteLine($"error CG0004: ConstGenerics did not find the C# compiler of the .NET SDK ('{compiler}').");
            return 1;
        }

        // <dotnet>\sdk\<version>\Roslyn\bincore\csc.dll
        string dotnet = Path.GetFullPath(Path.Combine(Path.GetDirectoryName(compiler)!, "..", "..", "..", ".."));
        var start = new ProcessStartInfo(Path.Combine(dotnet, "dotnet.exe"), ["exec", compiler]);
        if (Environment.GetEnvironmentVariable(Names.ServerVariable) != "false")
        {
            start.ArgumentList.Add($"/shared:const-generics-{Id(compiler)}");
        }

        foreach (string argument in arguments)
        {
            start.ArgumentList.Add(argument);
        }

        start.Environment["DOTNET_STARTUP_HOOKS"] = Path.Combine(AppContext.BaseDirectory, "ConstGenerics.StartupHook.dll");
        start.Environment["DOTNET_ROOT"] = dotnet;
        using Process process = Process.Start(start)!;
        process.WaitForExit();
        return process.ExitCode;
    }

    /// <summary>A server only fits one user, one compiler and one build of the extension.</summary>
    private static string Id(string compiler)
    {
        string tools = AppContext.BaseDirectory;
        string extension = Path.GetFullPath(Path.Combine(tools, "..", "analyzers", "dotnet", "cs", "ConstGenerics.CompilerExtension.dll"));
        long time = Math.Max(File.GetLastWriteTimeUtc(extension).Ticks, File.GetLastWriteTimeUtc(Path.Combine(tools, "ConstGenerics.StartupHook.dll")).Ticks);
        byte[] hash = SHA256.HashData(Encoding.UTF8.GetBytes($"{Environment.UserName}|{compiler}|{extension}|{time}".ToUpperInvariant()));
        return Convert.ToHexStringLower(hash.AsSpan(0, 10));
    }
}

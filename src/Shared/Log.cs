using System;
using System.Diagnostics;
using System.IO;

namespace ConstGenerics;

/// <summary>A log for each process, in the folder <c>%TEMP%\ConstGenerics\logs</c>. If that folder doesn't exist, nothing is written.</summary>
internal static class Log
{
    private static readonly string? File = FindFile();

    public static void Write(string text)
    {
        if (File is null)
        {
            return;
        }

        try
        {
            System.IO.File.AppendAllText(File, $"{DateTime.Now:HH:mm:ss.fff} {text}\n");
        }
        catch (IOException)
        {
            // another thread is writing: a line of the log is not worth waiting for
        }
        catch (UnauthorizedAccessException)
        {
        }
    }

    private static string? FindFile()
    {
        try
        {
            string folder = Path.Combine(Path.GetTempPath(), Names.TemporaryFolder, Names.LogFolder);
            using Process process = Process.GetCurrentProcess();
            return !Directory.Exists(folder) ? null : Path.Combine(folder, $"{process.ProcessName}-{process.Id}.log");
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException)
        {
            return null;
        }
    }
}

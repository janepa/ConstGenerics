using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;

namespace ConstGenerics;

internal static class Processes
{
    /// <summary>The processes with a name whose .NET runtime can be asked something.</summary>
    public static IEnumerable<Process> WithRuntime(string name)
    {
        // dotnet-diagnostic-<process id>
        HashSet<string> ids = [.. Directory.GetFiles(@"\\.\pipe\").Select(f => Path.GetFileName(f)!).Where(f => f.StartsWith("dotnet-diagnostic-", StringComparison.Ordinal)).Select(f => f.Split('-')[2])];
        return Process.GetProcessesByName(name).Where(p => ids.Contains(p.Id.ToString()));
    }

    /// <summary>The id of the process that started a process, or 0.</summary>
    public static int FindParent(Process process)
    {
        try
        {
            var information = new IntPtr[6]; // PROCESS_BASIC_INFORMATION
            return NtQueryInformationProcess(process.Handle, 0, information, IntPtr.Size * information.Length, out _) == 0 ? (int)information[5] : 0;
        }
        catch (Exception e) when (e is Win32Exception or InvalidOperationException)
        {
            return 0; // of another user, or it has ended
        }
    }

    /// <inheritdoc cref="FindParent(Process)"/>
    public static int FindParent(int process)
    {
        try
        {
            return FindParent(Process.GetProcessById(process));
        }
        catch (ArgumentException)
        {
            return 0; // it has ended
        }
    }

    [DllImport("ntdll.dll")]
    private static extern int NtQueryInformationProcess(IntPtr process, int kind, [Out] IntPtr[] information, int size, out int length);
}

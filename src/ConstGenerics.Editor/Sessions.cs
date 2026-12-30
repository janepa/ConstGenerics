using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;

namespace ConstGenerics;

/// <summary>
/// Visual Studio keeps the results of design-time builds for its next session. But <c>ConstGenerics.BuildTasks</c> has to run
/// in each session. So when the service closes, it changes a file that those builds depend on (<see cref="Names.SessionFile"/>).
/// Nobody watches these files at that moment, so nothing runs twice.
/// </summary>
internal static class Sessions
{
    private static readonly HashSet<string> Files = new(StringComparer.OrdinalIgnoreCase);
    private static int s_isWatching;

    public static void Watch()
    {
        if (Interlocked.Exchange(ref s_isWatching, 1) == 0)
        {
            AppDomain.CurrentDomain.ProcessExit += (_, _) => ChangeFiles();
        }
    }

    /// <summary>Adds the project with this refresh file. If no design-time build ran, <c>ConstGenerics.BuildTasks</c> hasn't listed it.</summary>
    public static void Add(string refreshFile)
    {
        for (string? folder = Path.GetDirectoryName(refreshFile); folder is not null; folder = Path.GetDirectoryName(folder))
        {
            string file = Path.Combine(folder, Names.SessionFile);
            if (File.Exists(file))
            {
                lock (Files)
                {
                    Files.Add(file);
                }

                return;
            }

            if (Path.GetFileName(folder) == "obj")
            {
                return;
            }
        }
    }

    private static void ChangeFiles()
    {
        try
        {
            using Process process = Process.GetCurrentProcess();
            string list = Path.Combine(Path.GetTempPath(), Names.TemporaryFolder, $"{process.Id}-{process.StartTime.ToFileTimeUtc()}.txt");
            lock (Files)
            {
                Files.UnionWith(File.Exists(list) ? File.ReadAllLines(list) : []);
                foreach (string file in Files.Where(File.Exists))
                {
                    try
                    {
                        File.WriteAllText(file, DateTime.UtcNow.Ticks + "\n");
                    }
                    catch (Exception e) when (e is IOException or UnauthorizedAccessException)
                    {
                        Log.Write($"can't change '{file}': {e.Message}");
                    }
                }

                Log.Write($"closing, {Files.Count} projects");
            }

            File.Delete(list);
            File.Delete(Path.ChangeExtension(list, ".asked"));
        }
        catch (Exception e)
        {
            Log.Write("closing FAILED: " + e.Message);
        }
    }
}

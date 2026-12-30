using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using Microsoft.Build.Framework;

namespace ConstGenerics;

/// <summary>
/// Runs in the design-time build of an editor, which is how the editor finds out what is in a project. It asks the .NET
/// runtime of the editor's compiler service to run <c>ConstGenerics.StartupHook</c>, so that the service has const generics
/// before it sees the code. If that fails, the service gets them later, when it loads the package's analyzers.
/// </summary>
/// <remarks>So nothing here may stop the build, or delay it for long.</remarks>
public sealed class ExtendEditor : ITask
{
    private const string SessionKey = "ServiceHubLogSessionKey";

    private static readonly string Folder = Path.Combine(Path.GetTempPath(), Names.TemporaryFolder);
    private static readonly HashSet<string> Asked = [];

    public IBuildEngine? BuildEngine { get; set; }

    public ITaskHost? HostObject { get; set; }

    /// <summary>The path of <c>ConstGenerics.StartupHook.dll</c>.</summary>
    [Required]
    public string Hook { get; set; } = "";

    /// <summary>The path of the project's <see cref="Names.SessionFile"/>.</summary>
    public string SessionFile { get; set; } = "";

    public bool Execute()
    {
        if (!RuntimeInformation.IsOSPlatform(OSPlatform.Windows))
        {
            return true;
        }

        var clock = Stopwatch.StartNew();
        try
        {
            Directory.CreateDirectory(Folder);
            string? key = Environment.GetEnvironmentVariable(SessionKey);
            int parent = Processes.FindParent(Process.GetCurrentProcess());

            // Several processes build the projects of a solution at the same time. One of them asks, the others wait for it.
            using var mutex = new Mutex(false, $@"Local\{Names.Namespace}-{key ?? parent.ToString()}");
            bool isOwner = false;
            try
            {
                isOwner = mutex.WaitOne(4000);
            }
            catch (AbandonedMutexException)
            {
                isOwner = true;
            }

            try
            {
                foreach (Process service in FindServices(key, parent))
                {
                    string name = $"{service.Id}-{service.StartTime.ToFileTimeUtc()}";
                    RememberProject(name);
                    string file = Path.Combine(Folder, name + ".asked");
                    if (Asked.Add(name) && isOwner && !File.Exists(file))
                    {
                        File.WriteAllText(file, "");
                        RuntimeConnection.RunStartupHook(service.Id, Hook);
                        Log.Write($"asked {service.ProcessName} {service.Id}, {clock.ElapsedMilliseconds} ms");
                        DeleteOldFiles();
                    }
                }
            }
            finally
            {
                if (isOwner)
                {
                    mutex.ReleaseMutex();
                }
            }
        }
        catch (Exception e)
        {
            Log.Write($"FAILED after {clock.ElapsedMilliseconds} ms: {e}");
        }

        return true;
    }

    /// <summary>The compiler services of the editor that builds.</summary>
    /// <remarks>
    /// Visual Studio starts its services and its build processes itself. But a build process can be left over from another
    /// Visual Studio. It has the environment of the one that builds, so then the services are asked for theirs. The answer is
    /// kept in a file, because it never changes.
    /// </remarks>
    private static IEnumerable<Process> FindServices(string? key, int parent)
    {
        if (key is null)
        {
            return Processes.WithRuntime("Microsoft.CodeAnalysis.LanguageServer").Where(p => p.Id == parent); // VS Code
        }

        List<IGrouping<int, Process>> services = [.. Processes.WithRuntime("DevHub").GroupBy(Processes.FindParent)];
        string file = Path.Combine(Folder, string.Concat(key.Where(char.IsLetterOrDigit)) + ".vs");
        if (File.Exists(file))
        {
            int known = int.Parse(File.ReadAllText(file));
            return services.Where(group => group.Key == known).SelectMany(group => group);
        }

        var clock = Stopwatch.StartNew();
        foreach (IGrouping<int, Process> group in services.OrderByDescending(group => group.Key == parent))
        {
            foreach (Process service in group)
            {
                if (clock.ElapsedMilliseconds < 2000 && RuntimeConnection.ReadVariable(service.Id, SessionKey) is { } value)
                {
                    if (value == key)
                    {
                        File.WriteAllText(file, group.Key.ToString());
                        return group;
                    }

                    break;
                }
            }
        }

        return [];
    }

    /// <summary>When the service closes, it changes the session files of these projects, so that this also runs in the next session.</summary>
    private void RememberProject(string service)
    {
        for (int i = 0; SessionFile.Length > 0; i++)
        {
            try
            {
                File.AppendAllText(Path.Combine(Folder, service + ".txt"), SessionFile + "\n");
                return;
            }
            catch (IOException) when (i < 20)
            {
                Thread.Sleep(5); // another process is writing
            }
        }
    }

    /// <summary>Services that were stopped, instead of closing, leave their files.</summary>
    private static void DeleteOldFiles()
    {
        foreach (FileInfo file in new DirectoryInfo(Folder).GetFiles().Where(f => f.LastWriteTimeUtc < DateTime.UtcNow.AddDays(-7)))
        {
            file.Delete();
        }
    }
}

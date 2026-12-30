using System;
using System.IO;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.CodeAnalysis;

namespace ConstGenerics;

/// <summary>
/// Visual Studio's compiler service, a process of its own, which finds the errors. It keeps the solutions that it was asked
/// about, with the files that it has parsed.
/// </summary>
internal static class ServiceWorkspace
{
    private const BindingFlags Any = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

    /// <summary>If repairs don't help, endless ones would only keep the computer busy.</summary>
    private const int MaxRepairs = 25;

    private static int s_repairs, s_wanted;

    /// <summary>
    /// Makes the next request parse the files again. Requests that are running can bring files back that were parsed before.
    /// Those are found again, and this runs again (<see cref="StaleFiles"/>).
    /// </summary>
    public static void Repair(string reason)
    {
        if (LoadedTypes.Find("Microsoft.CodeAnalysis.Remote.RemoteWorkspaceManager") is not { } manager)
        {
            RequestGate.Open("no service");
        }
        else if (Interlocked.Increment(ref s_wanted) == 1)
        {
            Task.Run(() => RepairAsync(manager, reason));
        }
    }

    private static async Task RepairAsync(Type managerType, string reason)
    {
        try
        {
            int seen;
            do
            {
                seen = Volatile.Read(ref s_wanted);
                if (++s_repairs > MaxRepairs)
                {
                    return;
                }

                if (FindManager(managerType) is not { } manager)
                {
                    RequestGate.Open("nothing to repair");
                    Volatile.Write(ref s_wanted, 0);
                    return;
                }

                var workspace = (Workspace)managerType.GetMethod("GetWorkspace", Any).Invoke(manager, null);
                var gate = (SemaphoreSlim)Field(workspace.GetType(), "_gate").GetValue(workspace);
                await gate.WaitAsync().ConfigureAwait(false);
                try
                {
                    Reparsing.Change(workspace, withPlaceholders: true, reason);
                    ForgetRequests(workspace);
                }
                finally
                {
                    gate.Release();
                }

                RequestGate.Open("repaired");
                AskAgain(workspace);
                await Task.Delay(100).ConfigureAwait(false);
            }
            while (Interlocked.CompareExchange(ref s_wanted, 0, seen) != seen);
        }
        catch (Exception e)
        {
            Log.Write("can't repair the service: " + e);
            RequestGate.Open("repair failed");
            Volatile.Write(ref s_wanted, 0);
        }
    }

    /// <summary>Roslyn 5.13 has a Lazy here, and 5.15 the manager itself. Null if no service runs in this process, as in VS Code.</summary>
    private static object? FindManager(Type type)
    {
        object? value = Field(type, "s_default").GetValue(null);
        return value is null || type.IsInstanceOfType(value) ? value : value.GetType().GetProperty("Value").GetValue(value);
    }

    /// <summary>Empties the caches of solutions that were asked about.</summary>
    private static void ForgetRequests(Workspace workspace)
    {
        FieldInfo last = Field(workspace.GetType(), "_lastRequestedPrimaryBranchSolution");
        last.SetValue(workspace, Activator.CreateInstance(last.FieldType));
        object cache = Field(workspace.GetType(), "_lastRequestedAnyBranchSolutions").GetValue(workspace);
        object nodes = Field(cache.GetType(), "_cacheNodes").GetValue(cache);
        nodes.GetType().GetMethod("Clear").Invoke(nodes, null);
    }

    /// <summary>
    /// Answers that were given before stay on the screen until Visual Studio asks again, and it only does that when a project
    /// changes. So this changes a file of each project (<see cref="Names.RefreshFile"/>).
    /// </summary>
    private static void AskAgain(Workspace workspace)
    {
        Sessions.Watch();
        foreach (Project project in workspace.CurrentSolution.Projects)
        {
            foreach (TextDocument document in project.AdditionalDocuments)
            {
                if (document.FilePath is { } file && Path.GetFileName(file) == Names.RefreshFile)
                {
                    Sessions.Add(file);
                    try
                    {
                        File.WriteAllText(file, Guid.NewGuid() + "\n");
                    }
                    catch (Exception e) when (e is IOException or UnauthorizedAccessException)
                    {
                        Log.Write("can't ask Visual Studio to ask again: " + e.Message);
                    }
                }
            }
        }
    }

    private static FieldInfo Field(Type type, string name) => type.GetField(name, Any) ?? throw new MissingFieldException(type.Name, name);
}

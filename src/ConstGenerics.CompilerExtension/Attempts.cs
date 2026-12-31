using System;

namespace ConstGenerics;

/// <summary>
/// Whether the compiler of this process is extended. A process can have several copies of this assembly: the startup hook
/// loads one, and an editor another one for each version of the package that it meets. They find out from each other here.
/// </summary>
/// <param name="name">Where the process keeps it.</param>
internal sealed class Attempts(string name)
{
    private readonly string _failedBuilds = name + ".FailedBuilds";

    // It's the same object for all copies, unlike anything in this assembly.
    private static object Lock => AppDomain.CurrentDomain;

    /// <summary>Why the compiler isn't extended, or null.</summary>
    public string? Failure => AppDomain.CurrentDomain.GetData(name) switch
    {
        null => "its startup hook did not run",
        "" => null,
        var reason => (string)reason,
    };

    /// <summary>
    /// Whether this build should extend the compiler. The first one does. If it fails, another build gets a chance: a newer
    /// version of the package may fit the compiler, and the editor shouldn't have to restart for it.
    /// </summary>
    public bool Start(Guid build)
    {
        lock (Lock)
        {
            if (AppDomain.CurrentDomain.GetData(name) is string reason && (reason.Length == 0 || FailedBuilds.Contains(build.ToString())))
            {
                return false;
            }

            AppDomain.CurrentDomain.SetData(name, "");
            return true;
        }
    }

    public void Fail(Guid build, string reason)
    {
        lock (Lock)
        {
            AppDomain.CurrentDomain.SetData(_failedBuilds, $"{FailedBuilds} {build}");
            AppDomain.CurrentDomain.SetData(name, reason);
        }
    }

    private string FailedBuilds => AppDomain.CurrentDomain.GetData(_failedBuilds) as string ?? "";
}

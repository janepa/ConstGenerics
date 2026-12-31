using System;
using System.IO;
using System.Threading;

namespace ConstGenerics.Tests.Shared;

/// <summary>
/// Only one instance of an IDE runs at a time, because each takes a few gigabytes of memory. The classes of tests still
/// run at the same time, so the next one packs, restores and builds what it needs while it waits.
/// </summary>
internal static class IdeTurn
{
    /// <summary>Waits until the IDE of this test project may start. Its turn ends when the result is disposed.</summary>
    /// <remarks>A file, because Windows closes it when a test run is stopped, so that its turn ends too.</remarks>
    public static IDisposable Wait()
    {
        string folder = Path.Combine(Path.GetTempPath(), "ConstGenerics.Tests"); // the same for all copies of this repository
        Directory.CreateDirectory(folder);
        while (true)
        {
            try
            {
                return new FileStream(Path.Combine(folder, typeof(IdeTurn).Assembly.GetName().Name + ".lock"), FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
            }
            catch (IOException)
            {
                Thread.Sleep(100);
            }
        }
    }
}

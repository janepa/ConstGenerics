using System;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.ExceptionServices;
using System.Threading.Tasks;
using HarmonyLib;

namespace ConstGenerics;

/// <summary>
/// Extending the compiler takes about half a second. Requests for errors that Visual Studio's service gets meanwhile wait
/// here, because their answers would be wrong.
/// </summary>
internal static class RequestGate
{
    private const string ServiceAssembly = "Microsoft.CodeAnalysis.Remote.ServiceHub";
    private const string Service = "Microsoft.CodeAnalysis.Remote.RemoteDiagnosticAnalyzerService";

    /// <summary>If something goes wrong, wrong errors are better than none at all.</summary>
    private static readonly TimeSpan Limit = TimeSpan.FromSeconds(10);

    private static readonly TaskCompletionSource<bool> Opened = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private static bool s_isInstalled;

    public static bool IsOpen => Opened.Task.IsCompleted;

    public static void Close()
    {
        // The service may not have loaded this assembly yet.
        AppDomain.CurrentDomain.AssemblyLoad += (_, e) => Install(e.LoadedAssembly);
        foreach (Assembly assembly in AppDomain.CurrentDomain.GetAssemblies())
        {
            Install(assembly);
        }
    }

    public static void Open(string reason)
    {
        if (Opened.TrySetResult(true) && s_isInstalled)
        {
            Log.Write("requests go on: " + reason);
        }
    }

    public static void Wait() => Opened.Task.Wait(Limit);

    private static void Install(Assembly assembly)
    {
        if (s_isInstalled || IsOpen || assembly.IsDynamic || assembly.GetName().Name != ServiceAssembly)
        {
            return;
        }

        s_isInstalled = true;
        InstallPatches(assembly);
    }

    /// <remarks>
    /// A method of its own, because this one needs Harmony, and loading that raises the event which calls the other one: with
    /// one method, that would never end.
    /// </remarks>
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void InstallPatches(Assembly assembly)
    {
        try
        {
            var harmony = new Harmony("ConstGenerics.Editor");
            Type service = assembly.GetType(Service, throwOnError: true);
            MethodInfo wait = typeof(RequestGate).GetMethod(nameof(WaitFirst), BindingFlags.Static | BindingFlags.NonPublic);
            foreach (MethodInfo method in service.GetMethods(BindingFlags.Instance | BindingFlags.Public | BindingFlags.DeclaredOnly))
            {
                // ValueTask<...> Get...Diagnostics...Async(...)
                if (method.Name.StartsWith("Get", StringComparison.Ordinal) && method.Name.Contains("Diagnostics") && method.ReturnType.IsGenericType)
                {
                    harmony.Patch(method, new HarmonyMethod(wait.MakeGenericMethod(method.ReturnType.GetGenericArguments()[0])));
                }
            }

            RunningRequests.Install(harmony, service);
            Log.Write("requests wait");
        }
        catch (Exception e)
        {
            Log.Write("requests can't wait: " + e);
        }
    }

    private static bool WaitFirst<T>(object __instance, object[] __args, MethodBase __originalMethod, ref ValueTask<T> __result)
    {
        if (IsOpen)
        {
            return true;
        }

        __result = CallLater<T>(__instance, __args, __originalMethod);
        return false;
    }

    private static async ValueTask<T> CallLater<T>(object service, object[] arguments, MethodBase method)
    {
        await Task.WhenAny(Opened.Task, Task.Delay(Limit)).ConfigureAwait(false);
        Open("time limit");
        try
        {
            return await ((ValueTask<T>)method.Invoke(service, arguments)).ConfigureAwait(false);
        }
        catch (TargetInvocationException e) when (e.InnerException is not null)
        {
            ExceptionDispatchInfo.Capture(e.InnerException).Throw();
            throw;
        }
    }
}

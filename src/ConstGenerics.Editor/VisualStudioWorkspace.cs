using System;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using Microsoft.CodeAnalysis;

namespace ConstGenerics;

/// <summary>Finds the open solution in Visual Studio's own process, also while nobody uses it.</summary>
/// <remarks>With reflection, because this assembly is also loaded in processes that don't have Visual Studio's assemblies.</remarks>
internal static class VisualStudioWorkspace
{
    public static void Find(Action<Workspace> found)
    {
        if (LoadedTypes.Find("Microsoft.VisualStudio.LanguageServices.VisualStudioWorkspace") is not { } type)
        {
            return;
        }

        Task.Run(async () =>
        {
            const int Attempts = 60;
            for (int i = 1; i <= Attempts; i++)
            {
                try
                {
                    if (RunOnMainThread(() => FindService(type)) is Workspace workspace)
                    {
                        found(workspace);
                        return;
                    }
                }
                catch (Exception e) when (i < Attempts)
                {
                    _ = e; // Visual Studio is still starting
                }
                catch (Exception e)
                {
                    Log.Write("can't find Visual Studio's workspace: " + e);
                }

                await Task.Delay(500).ConfigureAwait(false);
            }
        });
    }

    /// <summary>Package.GetGlobalService(typeof(SComponentModel)).GetService&lt;VisualStudioWorkspace&gt;()</summary>
    private static object? FindService(Type type)
    {
        object? components = LoadedTypes.Get("Microsoft.VisualStudio.Shell.Package").GetMethod("GetGlobalService", [typeof(Type)])
            .Invoke(null, [LoadedTypes.Get("Microsoft.VisualStudio.ComponentModelHost.SComponentModel")]);
        return components is null
            ? null
            : LoadedTypes.Get("Microsoft.VisualStudio.ComponentModelHost.IComponentModel").GetMethod("GetService").MakeGenericMethod(type).Invoke(components, null);
    }

    /// <summary>Application.Current.Dispatcher.Invoke(...)</summary>
    private static object? RunOnMainThread(Func<object?> function)
    {
        object application = LoadedTypes.Get("System.Windows.Application").GetProperty("Current").GetValue(null);
        object dispatcher = application.GetType().GetProperty("Dispatcher").GetValue(application);
        return dispatcher.GetType().GetMethod("Invoke", [typeof(Delegate), typeof(object[])]).Invoke(dispatcher, [function, Array.Empty<object>()]);
    }
}

/// <summary>Types of the editor, which this assembly can't reference.</summary>
internal static class LoadedTypes
{
    public static Type? Find(string name) =>
        AppDomain.CurrentDomain.GetAssemblies().Where(a => !a.IsDynamic).Select(a => a.GetType(name, throwOnError: false)).FirstOrDefault(t => t is not null);

    public static Type Get(string name) => Find(name) ?? throw new TypeLoadException($"There is no type '{name}'.");
}

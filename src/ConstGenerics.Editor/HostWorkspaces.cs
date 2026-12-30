using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Threading.Tasks;
using HarmonyLib;
using Microsoft.CodeAnalysis;

namespace ConstGenerics;

/// <summary>The solutions that are open in this process: Visual Studio's own process, or the language server of VS Code.</summary>
internal static class HostWorkspaces
{
    // Other copies of this assembly in the process find out from it that this one watches, and can ask it.
    private const string Marker = "ConstGenerics.HostWorkspaces";

    private static readonly HashSet<Workspace> Workspaces = [];
    private static bool s_isWatching;

    /// <summary>Extends the compiler in this process, and parses each solution again that was there before.</summary>
    public static void Watch()
    {
        lock (Workspaces)
        {
            if (s_isWatching)
            {
                return;
            }

            s_isWatching = true;
        }

        if (CompilerExtension.Apply(inEditor: true) is not null || AppDomain.CurrentDomain.GetData(Marker) is not null)
        {
            return;
        }

        AppDomain.CurrentDomain.SetData(Marker, (Action<string>)ParseAgain);
        try
        {
            FindInUse();
        }
        catch (Exception e)
        {
            Log.Write("can't watch workspaces: " + e);
        }

        VisualStudioWorkspace.Find(Add);
    }

    public static void Add(Workspace workspace)
    {
        if (workspace.Kind != WorkspaceKind.Host)
        {
            return;
        }

        lock (Workspaces)
        {
            if (!Workspaces.Add(workspace))
            {
                return;
            }
        }

        Task.Run(() => ParseAgain(workspace, "first use"));
    }

    /// <summary>Has the copy of this assembly that watches parse its solutions again.</summary>
    public static void ParseAgainEverywhere(string reason) => (AppDomain.CurrentDomain.GetData(Marker) as Action<string>)?.Invoke(reason);

    private static void ParseAgain(string reason)
    {
        Workspace[] all;
        lock (Workspaces)
        {
            all = Workspaces.ToArray();
        }

        foreach (Workspace workspace in all)
        {
            ParseAgain(workspace, reason);
        }
    }

    private static void ParseAgain(Workspace workspace, string reason)
    {
        try
        {
            Reparsing.Change(workspace, withPlaceholders: false, reason);
        }
        catch (Exception e)
        {
            Log.Write("can't parse again: " + e);
        }
    }

    /// <summary>Finds a workspace as soon as something uses it.</summary>
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void FindInUse() => new Harmony("ConstGenerics.Editor").Patch(
        typeof(Workspace).GetProperty(nameof(Workspace.CurrentSolution)).GetMethod,
        postfix: new HarmonyMethod(typeof(HostWorkspaces).GetMethod(nameof(OnUse), BindingFlags.NonPublic | BindingFlags.Static)));

    private static void OnUse(Workspace __instance) => Add(__instance);
}

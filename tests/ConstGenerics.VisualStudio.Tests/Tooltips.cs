using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Runtime.InteropServices;
using ConstGenerics.Tests.Shared;

namespace ConstGenerics.VisualStudio.Tests;

/// <summary>Reads the small windows that a program shows, such as tooltips, in the way that a screen reader does.</summary>
internal static class Tooltips
{
    private const int Client = -4; // OBJID_CLIENT
    private static readonly Guid Dispatch = new("00020400-0000-0000-C000-000000000046");

    /// <summary>The texts in all visible windows of a program except its main window.</summary>
    /// <remarks>Call it on the desktop of the program: see <see cref="HiddenDesktop.Run"/>.</remarks>
    public static List<string> Read(Process process, nint mainWindow)
    {
        var windows = new List<nint>();
        EnumWindows(
            (window, parameter) =>
            {
                _ = GetWindowThreadProcessId(window, out int owner);
                if (owner == process.Id && window != mainWindow && IsWindowVisible(window))
                {
                    windows.Add(window);
                }

                return true;
            },
            0);

        var texts = new List<string>();
        foreach (nint window in windows)
        {
            Guid id = Dispatch;
            if (AccessibleObjectFromWindow(window, Client, ref id, out object? item) == 0 && item is not null)
            {
                Collect(item, texts, depth: 0);
            }
        }

        return texts;
    }

    private static void Collect(object item, List<string> texts, int depth)
    {
        try
        {
            dynamic accessible = item; // IAccessible
            if ((string?)accessible.accName[0] is { Length: > 0 } name)
            {
                texts.Add(string.Join(' ', name.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)));
            }

            int count = accessible.accChildCount;
            var children = new object[count];
            if (count > 0 && depth < 30 && AccessibleChildren(item, 0, count, children, out int found) >= 0)
            {
                foreach (object child in children.Take(found).Where(child => child is not int))
                {
                    Collect(child, texts, depth + 1);
                }
            }
        }
        catch (COMException)
        {
            // it closed meanwhile
        }
    }

    private delegate bool WindowAction(nint window, nint parameter);

    [DllImport("user32.dll")]
    private static extern bool EnumWindows(WindowAction action, nint parameter);

    [DllImport("user32.dll")]
    private static extern bool IsWindowVisible(nint window);

    [DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(nint window, out int process);

    [DllImport("oleacc.dll")]
    private static extern int AccessibleObjectFromWindow(nint window, int part, ref Guid type, [MarshalAs(UnmanagedType.IDispatch)] out object? item);

    [DllImport("oleacc.dll")]
    private static extern int AccessibleChildren([MarshalAs(UnmanagedType.IDispatch)] object item, int start, int count, [Out] object[] children, out int found);
}

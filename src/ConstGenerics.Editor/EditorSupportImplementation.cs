using System;
using System.IO;

namespace ConstGenerics;

/// <summary><c>ConstGenerics.CompilerExtension</c> finds this class by its name.</summary>
internal sealed class EditorSupportImplementation : IEditorSupport
{
    /// <summary>
    /// In Visual Studio Code, one process has the open solution and finds the errors. In Visual Studio, each does one of the
    /// two, and <see cref="RefactoringActivator"/> tells which has the solution.
    /// </summary>
    private static bool IsLanguageServer => Path.GetFileNameWithoutExtension(Environment.GetCommandLineArgs()[0]) == "Microsoft.CodeAnalysis.LanguageServer";

    public void BeforePatching() => RequestGate.Close();

    public void AfterPatching(bool succeeded)
    {
        if (!succeeded)
        {
            RequestGate.Open("failed");
            return;
        }

        Repair("just extended");
        if (IsLanguageServer)
        {
            HostWorkspaces.Watch();
        }
    }

    public void Repair(string reason)
    {
        ServiceWorkspace.Repair(reason);
        HostWorkspaces.ParseAgainEverywhere(reason);
    }

    public void TryAgainNextTime(string refreshFile)
    {
        Sessions.Watch();
        Sessions.Add(refreshFile);
    }
}

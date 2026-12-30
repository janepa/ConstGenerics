namespace ConstGenerics;

/// <summary><c>ConstGenerics.CompilerExtension</c> finds this class by its name.</summary>
internal sealed class EditorSupportImplementation : IEditorSupport
{
    public void BeforePatching() => RequestGate.Close();

    public void AfterPatching(bool succeeded)
    {
        if (succeeded)
        {
            Repair("just extended");
        }
        else
        {
            RequestGate.Open("failed");
        }
    }

    public void Repair(string reason)
    {
        ServiceWorkspace.Repair(reason);
        HostWorkspaces.ParseAgainEverywhere(reason);
    }
}

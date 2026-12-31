using System;

namespace ConstGenerics;

/// <summary>What <c>ConstGenerics.Editor</c> does in an editor, whose compiler was at work before it was patched.</summary>
internal interface IEditorSupport
{
    /// <summary>Makes requests wait: until the patches are complete, their answers would be wrong.</summary>
    void BeforePatching();

    /// <summary>Lets the requests go on. If the compiler is patched now, files that were parsed before are parsed again.</summary>
    void AfterPatching(bool succeeded);

    /// <summary>Has all files parsed again that were parsed before the compiler was patched.</summary>
    void Repair(string reason);

    /// <summary>The compiler couldn't be extended. Has the project with this refresh file try again in the next session.</summary>
    void TryAgainNextTime(string refreshFile);
}

/// <summary>Finds <c>ConstGenerics.Editor</c>, which is a separate assembly because it needs parts of Roslyn that only editors have.</summary>
internal static class EditorSupport
{
    public static IEditorSupport? Find()
    {
        try
        {
            Type? type = Type.GetType("ConstGenerics.EditorSupportImplementation, ConstGenerics.Editor");
            return type is null ? null : (IEditorSupport)Activator.CreateInstance(type);
        }
        catch (Exception e)
        {
            Log.Write("no editor support: " + e);
            return null;
        }
    }
}

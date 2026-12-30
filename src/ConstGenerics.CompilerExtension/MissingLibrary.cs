using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

namespace ConstGenerics;

/// <summary>What happens to constants in a project that doesn't reference the runtime library.</summary>
internal static class MissingLibrary
{
    /// <summary>
    /// Whether the library is missing. An editor adds the references of a project step by step, so there that says nothing
    /// about the code, and isn't reported. In a build it's an error.
    /// </summary>
    public static bool Check(CSharpCompilation compilation, BindingDiagnosticBag diagnostics, Location location)
    {
        if (Constants.FindLibrary(compilation) is not null)
        {
            return false;
        }

        if (!CompilerExtension.InEditor)
        {
            diagnostics.Add(ErrorCode.ERR_PredefinedTypeNotFound, location, Names.Namespace + ".End");
        }

        return true;
    }
}

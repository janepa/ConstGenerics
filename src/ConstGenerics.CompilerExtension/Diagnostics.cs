using Microsoft.CodeAnalysis;

namespace ConstGenerics;

internal static class Diagnostics
{
    private const string Category = "ConstGenerics";

    public static readonly DiagnosticDescriptor NotExtended = new(
        "CG0001",
        "The compiler could not be extended",
        "ConstGenerics could not extend this version of the C# compiler ({0}). A newer version of the package may support it.",
        Category,
        DiagnosticSeverity.Error,
        isEnabledByDefault: true,
        customTags: WellKnownDiagnosticTags.CompilationEnd);

    public static readonly DiagnosticDescriptor WrongConstant = new(
        "CG0002",
        "The constant does not fit the parameter",
        "{0}",
        Category,
        DiagnosticSeverity.Error,
        isEnabledByDefault: true);

    public static readonly DiagnosticDescriptor RiderPluginMissing = new(
        "CG0005",
        "Rider needs the ConstGenerics plugin",
        "Rider doesn't know const generics yet, so it shows errors here. ConstGenerics has added its plugin: restart Rider, and choose 'Accept' when it asks about it. Build the project to see more.",
        Category,
        DiagnosticSeverity.Error,
        isEnabledByDefault: true);
}

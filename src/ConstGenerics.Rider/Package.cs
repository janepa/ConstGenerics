using System.Collections.Generic;
using System.Linq;
using JetBrains.ReSharper.Psi;
using JetBrains.ReSharper.Psi.Modules;

namespace ConstGenerics.Rider;

/// <summary>Whether a project uses the ConstGenerics package. The plugin changes nothing in projects that don't.</summary>
internal static class Package
{
    /// <summary>The compiler extension's own test: the package's targets define a symbol.</summary>
    public static bool IsUsedBy(IPsiModule? module) => module is not null && IsUsedBy(module.GetAllDefines());

    public static bool IsUsedBy(IEnumerable<PreProcessingDirective> defines) => defines.Any(d => d.Name == Names.Symbol);
}

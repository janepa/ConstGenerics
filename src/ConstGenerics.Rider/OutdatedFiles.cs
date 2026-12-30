using System;
using System.Collections.Generic;
using System.Linq;
using JetBrains.Application.PersistentMap;
using JetBrains.ProjectModel;
using JetBrains.ProjectModel.Caches;
using JetBrains.ReSharper.Psi;
using JetBrains.ReSharper.Psi.Impl.Caches2;
using JetBrains.ReSharper.Psi.Modules;
using JetBrains.Util;
using JetBrains.Util.PersistentMap;

namespace ConstGenerics.Rider;

internal static partial class EnginePatches
{
    /// <summary>
    /// When Rider has loaded what it kept from the last time, it only looks at the symbols of projects that have changed since.
    /// This has it look at all projects with the package, so that <see cref="DefinesPostfix"/> can find the outdated ones.
    /// </summary>
    private static void LoadedPrefix(ConditionalNamesCache __instance)
    {
        try
        {
            if (__instance.myModifiedModulesBeforeLoad is { } modules)
            {
                modules.UnionWith(__instance.myModuleDefines.Where(m => Package.IsUsedBy(m.Value)).Select(m => m.Key).ToList());
            }
        }
        catch (Exception e) when (IsSwallowed(e))
        {
        }
    }

    /// <summary>Whether the project had the package when Rider last looked at its symbols. Null if Rider hasn't seen it before.</summary>
    private static void DefinesPrefix(ConditionalNamesCache __instance, IPsiModule psiModule, ref bool? __state)
    {
        try
        {
            __state = __instance.myModuleDefines.TryGetValue(psiModule, out HashSet<PreProcessingDirective>? defines) ? Package.IsUsedBy(defines) : null;
        }
        catch (Exception e) when (IsSwallowed(e))
        {
        }
    }

    /// <summary>
    /// When the symbols of a project change, Rider only reads the files again that have an <c>#if</c> with one of them. All files
    /// have to be read again after the package was added or removed, and those with the package also after the plugin was added or
    /// updated, since Rider keeps what it has read when it closes.
    /// </summary>
    private static void DefinesPostfix(ConditionalNamesCache __instance, IPsiModule psiModule, ref bool? __state, ref IReadOnlyList<IPsiSourceFile> __result)
    {
        try
        {
            if (!psiModule.IsValid())
            {
                return;
            }

            bool isUsed = Package.IsUsedBy(psiModule);
            bool isOutdated = __state is { } before && before != isUsed;
            if (isUsed)
            {
                IPersistentSortedMap<string, string> versions = __instance.mySolution.GetComponent<ISolutionCaches>().Db.GetMap(
                    "ConstGenerics.Modules", UnsafeMarshallers.UnicodeStringMarshaller, UnsafeMarshallers.UnicodeStringMarshaller);
                string id = psiModule.GetPersistentID();
                if (!versions.TryGetValue(id, out string? version) || version != Plugin.Version)
                {
                    versions[id] = Plugin.Version;
                    isOutdated |= __state is not null;
                }
            }

            if (isOutdated)
            {
                __result = psiModule.SourceFiles.ToList();
            }
        }
        catch (Exception e) when (IsSwallowed(e))
        {
        }
    }
}

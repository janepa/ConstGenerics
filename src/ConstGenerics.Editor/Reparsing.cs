using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Threading;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

namespace ConstGenerics;

/// <summary>Has Roslyn parse files again that it parsed before it was extended. Roslyn does that when the parse options change.</summary>
internal static class Reparsing
{
    private static int s_version;

    /// <summary>The solution with all of these files parsed again when they are needed.</summary>
    /// <param name="withPlaceholders">Also projects that Visual Studio is still loading: see <see cref="LoadingProjects"/>.</param>
    public static Solution Change(Solution solution, bool withPlaceholders)
    {
        string version = Interlocked.Increment(ref s_version).ToString();
        foreach (ProjectId id in solution.ProjectIds)
        {
            if (solution.GetProject(id)?.ParseOptions is CSharpParseOptions options
                && (options.PreprocessorSymbolNames.Contains(Names.Symbol) || (withPlaceholders && LoadingProjects.IsPlaceholder(options))))
            {
                IEnumerable<KeyValuePair<string, string>> features = options.Features.Where(feature => feature.Key != LoadingProjects.VersionFeature);
                solution = solution.WithProjectParseOptions(id, options.WithFeatures(features.Append(new(LoadingProjects.VersionFeature, version))));
            }
        }

        return solution;
    }

    /// <summary>The same for a workspace. It has no public method for that.</summary>
    public static void Change(Workspace workspace, bool withPlaceholders, string reason)
    {
        MethodInfo set = typeof(Workspace).GetMethods(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)
            .Single(m => m.Name == "SetCurrentSolution" && m.GetParameters() is { Length: 6 } parameters && parameters[1].ParameterType == typeof(WorkspaceChangeKind));
        Func<Solution, Solution> change = solution => Change(solution, withPlaceholders);
        set.Invoke(workspace, [change, WorkspaceChangeKind.SolutionChanged, null, null, null, null]);
        Log.Write($"parsing again: {workspace.GetType().Name}, {workspace.CurrentSolution.ProjectIds.Count} projects, {reason}");
    }
}

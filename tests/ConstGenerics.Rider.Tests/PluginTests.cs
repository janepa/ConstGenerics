using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;
using System.Threading.Tasks;
using ConstGenerics.Tests.Shared;
using Xunit;

namespace ConstGenerics.Rider.Tests;

/// <summary>How the plugin gets along with the rest of Rider.</summary>
[Collection(nameof(Rider))]
public sealed class PluginTests(Rider rider)
{
    /// <summary>Rider only logs an exception in one of its inspections or in the plugin, so nobody would notice it.</summary>
    [Fact]
    public async Task RiderLogsNoErrors() => Assert.Empty(await rider.ReadErrors());

    /// <summary>
    /// <c>BackendEnvironment.java</c> explains why the plugin needs this list. If this fails for a new version of Rider, the
    /// file has to have the names that are expected here.
    /// </summary>
    [Fact]
    public void KnowsAllAssembliesThatBuildOnThePatchedOnes()
    {
        var references = new Dictionary<string, HashSet<string>>();
        string engine = Path.Combine(Rider.Find(), "lib", "ReSharperHost");
        foreach (string file in Directory.GetFiles(engine).Where(f => Path.GetExtension(f) is ".dll" or ".exe"))
        {
            using var image = new PEReader(File.OpenRead(file));
            if (HasMetadata(image) && image.GetMetadataReader() is { IsAssembly: true } metadata)
            {
                references[metadata.GetString(metadata.GetAssemblyDefinition().Name)] =
                    [.. metadata.AssemblyReferences.Select(r => metadata.GetString(metadata.GetAssemblyReference(r).Name))];
            }
        }

        HashSet<string> expected = ["JetBrains.ReSharper.Psi"];
        while (references.Where(r => !expected.Contains(r.Key) && r.Value.Overlaps(expected)).Select(r => r.Key).ToList() is { Count: > 0 } more)
        {
            expected.UnionWith(more);
        }

        string list = Path.Combine(
            Repository.Folder, "src", "ConstGenerics.Rider", "Rider", "org", "janepa", "constgenerics", "AssembliesToCompile.txt");
        Assert.Equal(expected.Order(StringComparer.Ordinal), File.ReadAllLines(list));
    }

    private static bool HasMetadata(PEReader image)
    {
        try
        {
            return image.HasMetadata;
        }
        catch (BadImageFormatException)
        {
            return false; // not a .NET assembly
        }
    }
}

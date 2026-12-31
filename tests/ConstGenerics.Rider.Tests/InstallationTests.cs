using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using ConstGenerics.Tests.Shared;
using Xunit;

namespace ConstGenerics.Rider.Tests;

/// <summary>
/// A Rider without the plugin, which opens a solution that uses the package. The package adds the plugin, and after the restart
/// that it asks for, Rider types what <see cref="CompletionTests"/> check.
/// </summary>
public sealed class RiderWithoutPlugin : Rider
{
    protected override bool HasPlugin => false;

    /// <summary>The one with the message about the restart is enough.</summary>
    protected override IEnumerable<string> FirstFiles => [Solution.PathOf(SampleSolution.Edited, "Edited.cs")];

    /// <summary>The plugins that Rider had when the message about the restart appeared.</summary>
    internal string[] Added { get; private set; } = [];

    /// <summary>The plugins that Rider asked the user about.</summary>
    internal string[] WithoutConsent { get; private set; } = [];

    /// <summary>The names in each completion list, in the order of <see cref="CompletionCase.All"/>. One that is missing makes its test fail, not all.</summary>
    internal List<string[]> CompletionLists { get; private set; } = [];

    public override async ValueTask InitializeAsync()
    {
        await base.InitializeAsync();
        await WaitForText(SampleSolution.Edited, "restart Rider, and choose 'Accept'");
        Added = [.. Directory.GetDirectories(PluginsFolder).Select(folder => Path.GetFileName(folder)!)];

        // Rider asks the user about the plugins in this file when it starts, and empties it when they choose 'Accept'.
        string withoutConsent = Path.Combine(ConfigFolder, "alien_plugins.txt");
        WithoutConsent = File.ReadAllLines(withoutConsent);
        File.Delete(withoutConsent);
        await Restart(CompletionCase.Script);
        for (var total = Stopwatch.StartNew(); total.Elapsed < TimeSpan.FromMinutes(4) && !CompletionCase.IsDone(Solution); await Task.Delay(200))
        {
        }

        CompletionLists = await ReadCompletionLists();
        await OpenAll(); // not before: the script types in the file that Rider shows
    }

    private protected override SampleSolution CreateSolution()
    {
        var solution = new SampleSolution("solution-without-plugin");
        CompletionCase.WriteFiles(solution);
        return solution;
    }
}

[CollectionDefinition(nameof(RiderWithoutPlugin))]
public sealed class RiderWithoutPluginCollection : ICollectionFixture<RiderWithoutPlugin>;

/// <summary>The package brings its plugin to Rider by itself.</summary>
[Collection(nameof(RiderWithoutPlugin))]
public sealed class InstallationTests(RiderWithoutPlugin rider)
{
    [Fact]
    public void ThePackageAddsThePlugin()
    {
        Assert.Equal(["ConstGenerics-" + Package.Version], rider.Added);
        Assert.Equal(["org.janepa.constgenerics"], rider.WithoutConsent);
    }

    /// <summary>Also where Rider has kept what it read from the files without the plugin.</summary>
    [Fact]
    public async Task RiderUsesItAfterARestart() => await rider.AssertProblems([]);

    /// <inheritdoc cref="PluginTests.RiderLogsNoErrors"/>
    [Fact]
    public async Task RiderLogsNoErrors() => Assert.Empty(await rider.ReadErrors());
}

using System.IO;
using System.Linq;
using System.Threading.Tasks;
using ConstGenerics.Tests.Shared;
using Xunit;

namespace ConstGenerics.Rider.Tests;

/// <summary>A Rider without the plugin, which opens a solution that uses the package.</summary>
public sealed class RiderWithoutPlugin : Rider
{
    protected override bool HasPlugin => false;
}

/// <summary>The package brings its plugin to Rider by itself.</summary>
public sealed class InstallationTests(RiderWithoutPlugin rider) : IClassFixture<RiderWithoutPlugin>
{
    [Fact]
    public async Task ThePackageAddsThePlugin_AndRiderUsesItAfterARestart()
    {
        await rider.WaitForText(SampleSolution.Edited, "restart Rider, and choose 'Accept'");
        Assert.Equal(["ConstGenerics-" + Package.Version], Directory.GetDirectories(rider.PluginsFolder).Select(Path.GetFileName));

        // Rider asks the user about the plugins in this file when it starts, and empties it when they choose 'Accept'.
        string withoutConsent = Path.Combine(rider.ConfigFolder, "alien_plugins.txt");
        Assert.Equal(["org.janepa.constgenerics"], File.ReadAllLines(withoutConsent));
        File.Delete(withoutConsent);
        await rider.Restart();

        // Also where Rider has kept what it read from the files without the plugin.
        await rider.AssertProblems([]);
    }
}

using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using ConstGenerics.Tests.Shared;
using Xunit;

namespace ConstGenerics.Rider.Tests;

/// <summary>All tests use the same Rider, one after the other.</summary>
[CollectionDefinition(nameof(Rider))]
public sealed class RiderCollection : ICollectionFixture<Rider>;

/// <summary>What a user sees in Rider with the package and the plugin installed, without building.</summary>
[Collection(nameof(Rider))]
public sealed class ProblemTests(Rider rider)
{
    /// <summary>
    /// Every marked line is reported, and nothing else. The marked lines show that Rider has looked at the code, so that no
    /// other errors means something.
    /// </summary>
    [Fact]
    public async Task OnlyMistakesAreReported() => await rider.AssertProblems([]);

    /// <summary>Other projects still have the package then, but these have to be ordinary C# again.</summary>
    [Fact]
    public async Task TheErrorsComeAndGoWithThePackageReference()
    {
        await rider.WaitUntilLoaded();
        rider.Solution.ReferencePackage(PackageReference.CommentedOut, SampleSolution.Toggled);
        rider.Solution.ReferencePackage(PackageReference.Removed, SampleSolution.AlsoToggled);
        await rider.AssertProblems(SampleSolution.WithoutPackage(SampleSolution.Toggled, SampleSolution.AlsoToggled));

        rider.Solution.ReferencePackage(PackageReference.Installed, SampleSolution.Toggled);
        rider.Solution.ReferencePackage(PackageReference.Installed, SampleSolution.AlsoToggled);
        await rider.AssertProblems([]);
    }
}

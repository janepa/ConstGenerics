using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using ConstGenerics.Tests.Shared;
using Xunit;
using Xunit.Sdk;
using Xunit.v3;

// One Rider at a time: each gets its settings folder in a variable of this process.
[assembly: Parallelization(Mode = ParallelMode.None)]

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

    /// <summary>Other projects still have the package then, but this one has to be ordinary C# again.</summary>
    [Fact]
    public async Task TheErrorsComeAndGoWithThePackageReference()
    {
        await rider.AssertProblems([]);
        foreach (PackageReference how in new[] { PackageReference.CommentedOut, PackageReference.Removed })
        {
            rider.Solution.ReferencePackage(how);
            await rider.AssertProblems(rider.Solution.InToggledWithoutPackage);

            rider.Solution.ReferencePackage(PackageReference.Installed);
            await rider.AssertProblems([]);
        }
    }
}

using System.Linq;
using ConstGenerics.Tests.Shared;
using Xunit;

namespace ConstGenerics.VisualStudio.Tests;

/// <summary>The tests that share a Visual Studio, one after the other. Each leaves the solution as it was.</summary>
[CollectionDefinition(nameof(VisualStudio))]
public sealed class VisualStudioCollection : ICollectionFixture<VisualStudio>;

/// <summary>What a user sees in Visual Studio after opening a solution, without doing anything.</summary>
[Collection(nameof(VisualStudio))]
public sealed class ErrorListTests(VisualStudio visualStudio)
{
    /// <summary>
    /// Every marked line is reported, and nothing else, also not for a moment while Visual Studio is loading. The marked lines
    /// show that it has looked at the code, so that no other errors means something.
    /// </summary>
    [Fact]
    public void ShowsTheMarkedLinesOnly()
    {
        Assert.NotEmpty(visualStudio.Solution.Expected);
        Assert.Equal(visualStudio.Solution.Expected.ToHashSet(), visualStudio.ShownAfterLoading.ToHashSet());
        Assert.Empty(visualStudio.SeenWhileLoading.Except(visualStudio.Solution.Expected));
    }

    [Fact]
    public void BuildsValidCode() => Assert.Equal(0, visualStudio.Build(SampleSolution.Started));
}

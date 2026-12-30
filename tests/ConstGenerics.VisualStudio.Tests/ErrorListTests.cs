using System.Linq;
using ConstGenerics.Tests.Shared;
using Xunit;

namespace ConstGenerics.VisualStudio.Tests;

/// <summary>What a user sees in Visual Studio after opening a solution, without doing anything.</summary>
public sealed class ErrorListTests(VisualStudio visualStudio) : IClassFixture<VisualStudio>
{
    /// <summary>
    /// Every marked line is reported, and nothing else, also not for a moment while Visual Studio is loading. The marked lines
    /// show that it has looked at the code, so that no other errors means something.
    /// </summary>
    [Fact]
    public void ShowsTheMarkedLinesOnly()
    {
        Assert.NotEmpty(visualStudio.Solution.Expected);
        visualStudio.AssertErrors([]);
        Assert.Empty(visualStudio.Seen.Except(visualStudio.Solution.Expected));
    }

    [Fact]
    public void BuildsValidCode() => Assert.Equal(0, visualStudio.Build(SampleSolution.Started));
}

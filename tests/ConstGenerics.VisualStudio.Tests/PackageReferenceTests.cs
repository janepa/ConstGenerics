using ConstGenerics.Tests.Shared;
using Xunit;

namespace ConstGenerics.VisualStudio.Tests;

/// <summary>
/// Removing the package from projects while they're open. Visual Studio's compiler is still extended then, because other
/// projects have the package, but these have to be ordinary C# again.
/// </summary>
[Collection(nameof(VisualStudio))]
public sealed class PackageReferenceTests(VisualStudio visualStudio)
{
    [Fact]
    public void TheErrorsComeAndGoWithThePackageReference()
    {
        visualStudio.Solution.ReferencePackage(PackageReference.CommentedOut, SampleSolution.Toggled);
        visualStudio.Solution.ReferencePackage(PackageReference.Removed, SampleSolution.AlsoToggled);
        visualStudio.AssertErrors(SampleSolution.WithoutPackage(SampleSolution.Toggled, SampleSolution.AlsoToggled));
        Assert.Equal(1, visualStudio.Build(SampleSolution.Toggled));
        Assert.Equal(1, visualStudio.Build(SampleSolution.AlsoToggled));

        visualStudio.Solution.ReferencePackage(PackageReference.Installed, SampleSolution.Toggled);
        visualStudio.Solution.ReferencePackage(PackageReference.Installed, SampleSolution.AlsoToggled);
        visualStudio.AssertErrors([]);
        Assert.Equal(0, visualStudio.Build(SampleSolution.Toggled));
        Assert.Equal(0, visualStudio.Build(SampleSolution.AlsoToggled));
    }
}

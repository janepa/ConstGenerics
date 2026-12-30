using ConstGenerics.Tests.Shared;
using Xunit;

namespace ConstGenerics.VisualStudio.Tests;

/// <summary>
/// Removing the package from a project while it's open. Visual Studio's compiler is still extended then, because other
/// projects have the package, but this project has to be ordinary C# again.
/// </summary>
public sealed class PackageReferenceTests(VisualStudio visualStudio) : IClassFixture<VisualStudio>
{
    [Fact]
    public void TheErrorsComeAndGoWithThePackageReference()
    {
        visualStudio.AssertErrors([]);
        foreach (PackageReference how in new[] { PackageReference.CommentedOut, PackageReference.Removed })
        {
            visualStudio.Solution.ReferencePackage(how);
            visualStudio.AssertErrors(visualStudio.Solution.InToggledWithoutPackage);
            Assert.Equal(1, visualStudio.Build(SampleSolution.Toggled));

            visualStudio.Solution.ReferencePackage(PackageReference.Installed);
            visualStudio.AssertErrors([]);
            Assert.Equal(0, visualStudio.Build(SampleSolution.Toggled));
        }
    }
}

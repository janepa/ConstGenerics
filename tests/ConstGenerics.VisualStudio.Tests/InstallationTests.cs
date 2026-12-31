using System.Collections.Generic;
using System.Linq;
using ConstGenerics.Tests.Shared;
using Xunit;

namespace ConstGenerics.VisualStudio.Tests;

/// <summary>
/// Installing and updating the package while the solution is open, in a solution where no other project has it. Then opening
/// the solution again, with the package and after it was removed.
/// </summary>
public sealed class InstallationTests
{
    [Fact]
    public void InstallUpdateReopenAndRemove()
    {
        var solution = new SampleSolution("installation", SampleSolution.Toggled, SampleSolution.NoPackage);
        List<Problem> others = solution.Expected.ToList();
        solution.ReferencePackage(PackageReference.Removed);
        _ = Package.UpdatedVersion; // before Visual Studio's turn
        using (var visualStudio = new VisualStudio(solution))
        {
            InstallAndUpdate(solution, visualStudio);
        }

        using (var visualStudio = new VisualStudio(solution))
        {
            visualStudio.AssertErrors([]);
            Assert.Empty(visualStudio.Seen.Except(others)); // not for a moment
        }

        solution.ReferencePackage(PackageReference.CommentedOut);
        using var last = new VisualStudio(solution);
        last.AssertErrors(SampleSolution.WithoutPackage(SampleSolution.Toggled));
    }

    private static void InstallAndUpdate(SampleSolution solution, VisualStudio visualStudio)
    {
        visualStudio.AssertErrors(SampleSolution.WithoutPackage(SampleSolution.Toggled));

        solution.ReferencePackage(PackageReference.Installed); // its compiler has never seen the package before
        visualStudio.AssertErrors([]);

        // The compiler keeps the first version until Visual Studio closes. That must not matter.
        solution.ReferencePackage(PackageReference.Updated);
        visualStudio.AssertErrors([]);
        string file = solution.PathOf(SampleSolution.Toggled, "Toggled.cs");
        int line = visualStudio.Replace(file, "new Buffer<byte, 256>().Length;", "new Buffer<byte, 512>().Length + new Buffer<int, true>().Length;");
        visualStudio.AssertErrors([new Problem(SampleSolution.Toggled, "Toggled.cs", line)]);
        visualStudio.Undo(file);
        visualStudio.AssertErrors([]);
        Assert.Equal(0, visualStudio.Build(SampleSolution.Toggled));
    }
}

/// <summary>A version of the package that doesn't fit Visual Studio's compiler, and an update that does.</summary>
public sealed class FailureTests
{
    [Fact]
    public void UpdateAfterAFailure()
    {
        var solution = new SampleSolution("failure", SampleSolution.Toggled, SampleSolution.NoPackage);
        solution.ReferencePackage(PackageReference.Failing);
        Assert.Equal(0, Package.Run($"restore \"{solution.FullName}\"").ExitCode);
        Package.MakeFail();
        _ = Package.UpdatedVersion;
        using var visualStudio = new VisualStudio(solution);
        visualStudio.AssertErrors(SampleSolution.WithoutPackage(SampleSolution.Toggled));

        solution.ReferencePackage(PackageReference.Updated); // without a restart
        visualStudio.AssertErrors([]);
    }
}

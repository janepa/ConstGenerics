using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using ConstGenerics.Tests.Shared;
using Xunit;

namespace ConstGenerics.VSCode.Tests;

/// <summary>What a user sees in Visual Studio Code with the package installed, without building.</summary>
public abstract class ProblemTests(VSCode code)
{
    /// <summary>
    /// Every marked line is reported, and nothing else. The marked lines show that Visual Studio Code has looked at the code,
    /// so that no other errors means something.
    /// </summary>
    [Fact]
    public async Task OnlyMistakesAreReported() => await code.AssertProblems([]);

    /// <summary>Other projects still have the package then, but these have to be ordinary C# again.</summary>
    [Fact]
    public async Task TheErrorsComeAndGoWithThePackageReference()
    {
        await code.WaitUntilLoaded();
        code.Solution.ReferencePackage(PackageReference.CommentedOut, SampleSolution.Toggled);
        code.Solution.ReferencePackage(PackageReference.Removed, SampleSolution.AlsoToggled);
        await code.AssertProblems(SampleSolution.WithoutPackage(SampleSolution.Toggled, SampleSolution.AlsoToggled));

        code.Solution.ReferencePackage(PackageReference.Installed, SampleSolution.Toggled);
        code.Solution.ReferencePackage(PackageReference.Installed, SampleSolution.AlsoToggled);
        await code.AssertProblems([]);
    }
}

[Collection(nameof(VSCode))]
public sealed class ProblemsWithCSharpExtension(VSCode code) : ProblemTests(code);

[Collection(nameof(VSCodeWithDevKit))]
public sealed class ProblemsWithDevKit(VSCodeWithDevKit code) : ProblemTests(code);

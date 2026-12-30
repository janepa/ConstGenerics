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

    /// <summary>Other projects still have the package then, but this one has to be ordinary C# again.</summary>
    [Fact]
    public async Task TheErrorsComeAndGoWithThePackageReference()
    {
        await code.AssertProblems([]);
        foreach (PackageReference how in new[] { PackageReference.CommentedOut, PackageReference.Removed })
        {
            code.Solution.ReferencePackage(how);
            await code.AssertProblems(code.Solution.InToggledWithoutPackage);

            code.Solution.ReferencePackage(PackageReference.Installed);
            await code.AssertProblems([]);
        }
    }
}

public sealed class ProblemsWithCSharpExtension(VSCode code) : ProblemTests(code), IClassFixture<VSCode>;

public sealed class ProblemsWithDevKit(VSCodeWithDevKit code) : ProblemTests(code), IClassFixture<VSCodeWithDevKit>;

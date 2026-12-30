using System.Composition;
using System.Threading.Tasks;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CodeRefactorings;

namespace ConstGenerics;

/// <summary>Extends the compiler in Visual Studio's own process when it looks for quick actions.</summary>
/// <remarks>
/// That process also has a compiler, for typing, completion and navigation, but it doesn't run generators or analyzers. It
/// does load refactorings and completion providers from packages. So this one does nothing else, and
/// <see cref="ConstantCompletion"/> does the same.
/// </remarks>
[ExportCodeRefactoringProvider(LanguageNames.CSharp, Name = Names.Namespace)]
[Shared]
public sealed class RefactoringActivator : CodeRefactoringProvider
{
    public RefactoringActivator() => HostWorkspaces.Watch();

    public override Task ComputeRefactoringsAsync(CodeRefactoringContext context)
    {
        HostWorkspaces.Add(context.Document.Project.Solution.Workspace);
        return Task.CompletedTask;
    }
}

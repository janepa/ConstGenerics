using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using ConstGenerics.Tests.Shared;
using Xunit;

namespace ConstGenerics.VisualStudio.Tests;

/// <summary>
/// A copy of this repository. Its samples use the package from the folder where the other projects put it, so Visual Studio
/// and the compiler use files that the next build replaces. It's also a large solution where most projects don't have the package.
/// </summary>
public sealed class RepositoryTests : IDisposable
{
    /// <summary>A short path: one of the build tools can't have more than 260 characters.</summary>
    private readonly string _folder = Path.Combine(Path.GetTempPath(), $"ConstGenerics-{Environment.ProcessId}");

    [Fact]
    public void OpenAndBuildAgain()
    {
        DeleteOldCopies();
        Copy(new DirectoryInfo(Repository.Folder), _folder);
        string solution = Path.Combine(_folder, "ConstGenerics.slnx");
        (int exitCode, string output) = Package.Run($"build \"{solution}\"", _folder);
        Assert.True(exitCode == 0, output);

        string samples = Path.Combine(_folder, "samples", "ConstGenerics.Examples"), matrix = Path.Combine(samples, "Matrix.cs");
        using var visualStudio = new VisualStudio(solution, Directory.GetFiles(samples, "*.cs"));
        AssertNavigates(); // also while the solution is loading
        // In a solution of this size, Visual Studio can check the open file before the package gets to run at all. Then its errors
        // show for a moment. After that there must be none, not even for a moment.
        visualStudio.AssertErrors([]);
        visualStudio.ForgetSeen();
        AssertBuilds();

        foreach (string project in new[] { "StartupHook", "BuildTasks", "CompilerExtension", "Editor", "Compiler" })
        {
            File.AppendAllText(Directory.EnumerateFiles(Path.Combine(_folder, "src", $"ConstGenerics.{project}"), "*.cs").First(), "\n// changed\n");
        }

        AssertBuilds();
        AssertBuilds();
        visualStudio.AssertErrors([]);
        Assert.True(visualStudio.Seen.Count == 0, string.Join("\n", visualStudio.SeenTexts));
        AssertNavigates();

        // Visual Studio does this in its own process, which finds no errors.
        void AssertNavigates()
        {
            Assert.Contains("Rows in Matrix<int Rows, int Columns>", visualStudio.Hover(matrix, "Matrix<int Rows", "Rows in Matrix<int Rows, int Columns>"));
            (string, string) declaration = ("Matrix.cs", "public class Matrix<int Rows, int Columns>");
            Assert.Equal(declaration, visualStudio.GoToDefinition(matrix, "Matrix<Columns", declaration));
        }

        void AssertBuilds()
        {
            (int failed, string text) = visualStudio.Build();
            Assert.True(failed == 0, text);
        }
    }

    public void Dispose() => Delete(_folder);

    /// <summary>The copies of earlier runs. One that is in use stays.</summary>
    private static void DeleteOldCopies()
    {
        foreach (string old in Directory.GetDirectories(Path.GetTempPath(), "ConstGenerics-*").Where(f => Directory.GetCreationTimeUtc(f) < DateTime.UtcNow.AddMinutes(-15)))
        {
            Delete(old);
        }
    }

    private static void Delete(string folder)
    {
        try
        {
            Directory.Delete(folder, recursive: true);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // the compiler server that built it still has a file open
        }
    }

    private static void Copy(DirectoryInfo from, string to)
    {
        Directory.CreateDirectory(to);
        foreach (FileInfo file in from.EnumerateFiles())
        {
            file.CopyTo(Path.Combine(to, file.Name));
        }

        IEnumerable<DirectoryInfo> folders = from.EnumerateDirectories().Where(f => f.Name is not ("bin" or "obj" or "artifacts") && !f.Name.StartsWith('.'));
        foreach (DirectoryInfo folder in folders)
        {
            Copy(folder, Path.Combine(to, folder.Name));
        }
    }
}

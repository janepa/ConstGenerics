using System.Collections.Generic;
using ConstGenerics.Tests.Shared;
using Xunit;

namespace ConstGenerics.VisualStudio.Tests;

[Collection(nameof(VisualStudio))]
public sealed class DebuggerTests(VisualStudio visualStudio)
{
    [Fact]
    public void StepsThroughTheUsersCode()
    {
        (List<string> lines, List<string> values) = visualStudio.Debug(
            SampleSolution.Started,
            visualStudio.Solution.PathOf(SampleSolution.Started, "Program.cs"),
            "var response",
            "// stop here",
            ["response.Code", "response.IsError", "code", "text", "sum", "_buffer.Length"]);

        Assert.Equal(["404", "true", "404", "\"text\"", "279", "128"], values);
        Assert.Equal("var response = new Response<string, 404>(\"missing\");", lines[0]);
        Assert.Contains("_buffer = new();", lines);
    }
}

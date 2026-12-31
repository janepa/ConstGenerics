using System;
using Xunit;

namespace ConstGenerics.Tests;

/// <summary>Several copies of the compiler extension in one process, as in an editor after the package was updated.</summary>
public sealed class AttemptTests
{
    private static readonly Guid Old = Guid.NewGuid(), New = Guid.NewGuid();

    private readonly Attempts _attempts = new(Guid.NewGuid().ToString());

    [Fact]
    public void OnlyTheFirstCopyExtendsTheCompiler()
    {
        Assert.NotNull(_attempts.Failure);
        Assert.True(_attempts.Start(Old));
        Assert.Null(_attempts.Failure);
        Assert.False(_attempts.Start(Old));
        Assert.False(_attempts.Start(New));
    }

    [Fact]
    public void AnotherVersionTriesAgainAfterAFailure()
    {
        Assert.True(_attempts.Start(Old));
        _attempts.Fail(Old, "a member is missing");
        Assert.Equal("a member is missing", _attempts.Failure);
        Assert.False(_attempts.Start(Old));
        Assert.True(_attempts.Start(New));
        Assert.Null(_attempts.Failure);
        Assert.False(_attempts.Start(Old));
    }

    [Fact]
    public void EachVersionTriesOnce()
    {
        Assert.True(_attempts.Start(Old));
        _attempts.Fail(Old, "a member is missing");
        Assert.True(_attempts.Start(New));
        _attempts.Fail(New, "another member is missing");
        Assert.Equal("another member is missing", _attempts.Failure);
        Assert.False(_attempts.Start(Old));
        Assert.False(_attempts.Start(New));
    }
}

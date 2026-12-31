using System.Collections.Generic;
using Xunit;

namespace ConstGenerics.Tests;

/// <summary>
/// Visual Studio can ask for quick actions while another thread still extends the compiler. If its files are parsed again then,
/// it's too early, and hovering and Go to Definition don't work until it's restarted.
/// </summary>
public sealed class WaitingListTests
{
    private readonly List<string> _done = [];
    private readonly WaitingList<string> _list;

    public WaitingListTests() => _list = new WaitingList<string>(_done.Add);

    [Fact]
    public void AnItemWaitsForTheStart()
    {
        _list.Add("early");
        Assert.Empty(_done);

        _list.Start();
        Assert.Equal(["early"], _done);
    }

    [Fact]
    public void ALaterItemDoesNotWait()
    {
        _list.Start();
        _list.Add("late");
        Assert.Equal(["late"], _done);
    }

    [Fact]
    public void EachItemIsDoneOnce()
    {
        _list.Add("a");
        _list.Add("a");
        _list.Start();
        _list.Start();
        _list.Add("a");
        Assert.Equal(["a"], _done);
        Assert.Equal(["a"], _list.Items);
    }
}

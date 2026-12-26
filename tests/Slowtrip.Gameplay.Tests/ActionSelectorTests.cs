using Slowtrip.Gameplay.Interaction;
using Xunit;

namespace Slowtrip.Gameplay.Tests;

public class ActionSelectorTests
{
    private readonly ActionSelector _selector = new();

    [Fact]
    public void TheHighestPriority_IsSelected()
    {
        _selector.Update(0b1010, @using: false);

        Assert.Equal(1, _selector.Current);
        Assert.Equal(3, _selector.Following);
        Assert.True(_selector.HasOthers);

        _selector.Update(0b1011, @using: false);
        Assert.Equal(0, _selector.Current);
    }

    [Fact]
    public void Next_GoesThroughAll_AndBack()
    {
        _selector.Update(0b1101, @using: false);
        _selector.Next();
        Assert.Equal(2, _selector.Current);
        _selector.Next();
        Assert.Equal(3, _selector.Current);
        _selector.Next();
        Assert.Equal(0, _selector.Current);
    }

    [Fact]
    public void AloneOrNone_ThereIsNoOther()
    {
        _selector.Next();
        Assert.Equal(-1, _selector.Current);

        _selector.Update(0b100, @using: false);
        _selector.Next();
        Assert.Equal(2, _selector.Current);
        Assert.False(_selector.HasOthers);
    }

    [Fact]
    public void ThePick_IsKept_WhileItIsPossible()
    {
        _selector.Update(0b110, @using: false);
        _selector.Next();
        _selector.Update(0b111, @using: false);
        Assert.Equal(2, _selector.Current);

        _selector.Update(0b011, @using: false);
        Assert.Equal(0, _selector.Current);
        _selector.Update(0b111, @using: false);
        Assert.Equal(0, _selector.Current); // Forgotten since.
    }

    [Fact]
    public void WhileUsed_NothingElseTakesItsPlace()
    {
        _selector.Update(0b10, @using: false);
        _selector.Update(0b11, @using: true);
        Assert.Equal(1, _selector.Current);

        _selector.Update(0b01, @using: true); // Over: the key is still held.
        Assert.Equal(-1, _selector.Current);
        _selector.Update(0b01, @using: false);
        Assert.Equal(0, _selector.Current);
    }

    [Fact]
    public void TheLastBit_Works()
    {
        _selector.Update(1u << 31 | 1u, @using: false);
        _selector.Next();
        Assert.Equal(31, _selector.Current);
        Assert.Equal(0, _selector.Following);
    }
}

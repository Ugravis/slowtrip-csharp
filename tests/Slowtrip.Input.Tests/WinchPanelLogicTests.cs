using Slowtrip.Input;
using Xunit;

namespace Slowtrip.Input.Tests;

public class WinchPanelLogicTests
{
    private const uint Front = 1;
    private const uint Rear = 2;

    private static WinchPanelLogic Open(int count, uint attached)
    {
        var panel = new WinchPanelLogic();
        panel.Update(count, attached);
        panel.Toggle();
        return panel;
    }

    [Fact]
    public void Toggle_WithoutAWinch_StaysClosed()
    {
        var panel = Open(0, 0);
        Assert.False(panel.IsOpen);
    }

    [Fact]
    public void Toggle_OneWinchHooked_UnhooksAndCloses()
    {
        var panel = Open(1, 0);
        Assert.Equal(0, panel.Aiming);
        panel.Update(1, Front);
        Assert.Equal(-1, panel.Aiming);
        Assert.Equal(WinchPanelAction.Closed, panel.Toggle());
        Assert.Equal(Front, panel.ToDetach);
        Assert.False(panel.IsOpen);
    }

    [Fact]
    public void Toggle_TwoWinches_UnhooksFirst_ThenCloses()
    {
        var panel = Open(2, Front);
        Assert.Equal(WinchPanelAction.Detach, panel.Toggle());
        Assert.Equal(Front, panel.ToDetach);
        Assert.True(panel.IsOpen);
        panel.Update(2, 0);
        Assert.Equal(WinchPanelAction.Closed, panel.Toggle());
        Assert.Equal(0u, panel.ToDetach);
    }

    [Fact]
    public void Toggle_SelectedNotHooked_UnhooksTheOther()
    {
        var panel = Open(2, Rear);
        panel.Pick(0);
        Assert.Equal(Front, panel.Selected);
        Assert.Equal(WinchPanelAction.Detach, panel.Toggle());
        Assert.Equal(Rear, panel.ToDetach);
    }

    [Fact]
    public void Pick_Hooked_AddsAndRemoves_TheLastOneStays()
    {
        var panel = Open(2, Front | Rear);
        panel.Pick(1);
        Assert.Equal(Front | Rear, panel.Selected);
        panel.Pick(0);
        Assert.Equal(Rear, panel.Selected);
        panel.Pick(1);
        Assert.Equal(Rear, panel.Selected);
    }

    [Theory]
    [InlineData(0u)]
    [InlineData(Front)]
    public void Pick_NotHooked_IsAlone(uint attached)
    {
        var panel = Open(2, attached);
        panel.Pick(1);
        Assert.Equal(Rear, panel.Selected);
        Assert.Equal(1, panel.Aiming);
        panel.Pick(0);
        Assert.Equal(Front, panel.Selected);
    }

    [Fact]
    public void Update_OneOfSeveralUnhooked_LeavesTheSelection()
    {
        var panel = Open(2, Front | Rear);
        panel.Pick(1);
        panel.Update(2, Rear);
        Assert.Equal(Rear, panel.Selected);
        panel.Update(2, Front | Rear);
        panel.Pick(0);
        panel.Update(2, 0);
        Assert.Equal(Front, panel.Selected);
    }

    [Theory]
    [InlineData(0u, new[] { Rear, Front })]
    [InlineData(Front, new[] { Rear, Front })]
    [InlineData(Front | Rear, new[] { Rear, Front | Rear, Front })]
    public void Cycle_EachAlone_ThenBothOnceHooked(uint attached, uint[] order)
    {
        var panel = Open(2, attached);
        Assert.Equal(Front, panel.Selected);
        foreach (var expected in order)
        {
            panel.Cycle();
            panel.Update(2, attached);
            Assert.Equal(expected, panel.Selected);
        }
    }

    [Fact]
    public void Show_OpensOnlyWithWinches()
    {
        var panel = new WinchPanelLogic();
        panel.Update(0, 0);
        panel.Show();
        Assert.False(panel.IsOpen);
        panel.Update(2, Rear);
        panel.Show();
        Assert.True(panel.IsOpen);
        Assert.Equal(Rear, panel.Selected);
    }
}

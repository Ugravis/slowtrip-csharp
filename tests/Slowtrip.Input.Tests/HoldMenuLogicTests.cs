using System.Numerics;
using Slowtrip.Input;
using Xunit;

namespace Slowtrip.Input.Tests;

public class HoldMenuLogicTests
{
    private const int A = 0;
    private const int B = 1;
    private const int Exit = 2;

    private static readonly Vector2 Far = new(HoldMenuLogic.ArmDistance * 2f, 0f);
    private static readonly MenuHit ToggleA = new(A, Sweeps: true);
    private static readonly MenuHit ToggleB = new(B, Sweeps: true);
    private static readonly MenuHit OneShot = new(Exit);

    private static HoldMenuLogic Opened()
    {
        var logic = new HoldMenuLogic();
        logic.Open(Vector2.Zero);
        logic.Advance(1f);
        return logic;
    }

    [Fact]
    public void Letting_go_runs_the_hovered_item()
    {
        var logic = Opened();
        Assert.Equal(HoldMenuLogic.None, logic.Move(Far, ToggleA));
        Assert.Equal(A, logic.Hovered);
        Assert.Equal(A, logic.Close());
        Assert.False(logic.IsOpen);
        Assert.Equal(HoldMenuLogic.None, logic.Close());
    }

    [Fact]
    public void Nothing_runs_before_the_cursor_travels()
    {
        var logic = Opened();
        logic.Move(new Vector2(HoldMenuLogic.ArmDistance * 0.5f, 0f), ToggleA);
        Assert.Equal(HoldMenuLogic.None, logic.Close());
    }

    [Fact]
    public void A_slip_on_the_key_runs_nothing()
    {
        var logic = new HoldMenuLogic();
        logic.Open(Vector2.Zero);
        logic.Advance(HoldMenuLogic.MinHoldSeconds * 0.5f);
        logic.Move(Far, ToggleA);
        Assert.Equal(HoldMenuLogic.None, logic.Close());
    }

    [Fact]
    public void A_clicked_item_does_not_run_again_on_letting_go()
    {
        var logic = Opened();
        Assert.Equal(A, logic.Press(ToggleA));
        logic.Release();
        logic.Move(Vector2.One, ToggleA);
        Assert.Equal(HoldMenuLogic.None, logic.Close());
    }

    [Fact]
    public void Leaving_a_clicked_item_and_coming_back_runs_it_on_letting_go()
    {
        var logic = Opened();
        logic.Press(ToggleA);
        logic.Release();
        logic.Move(Far, ToggleB);
        logic.Move(Vector2.Zero, ToggleA);
        Assert.Equal(A, logic.Close());
    }

    [Fact]
    public void A_drag_runs_each_toggle_once_and_skips_one_shot_actions()
    {
        var logic = Opened();
        Assert.Equal(A, logic.Press(ToggleA));
        Assert.Equal(HoldMenuLogic.None, logic.Move(Far, OneShot));
        Assert.Equal(HoldMenuLogic.None, logic.Hovered);
        Assert.Equal(B, logic.Move(Far * 2f, ToggleB));
        Assert.Equal(HoldMenuLogic.None, logic.Move(Far, ToggleA)); // Back over the first.
        logic.Release();
        Assert.Equal(HoldMenuLogic.None, logic.Close());
    }

    [Fact]
    public void A_drag_may_start_beside_the_items_but_not_on_a_one_shot()
    {
        var logic = Opened();
        logic.Press(MenuHit.Nothing);
        Assert.Equal(A, logic.Move(Far, ToggleA));
        logic.Release();

        Assert.Equal(Exit, logic.Press(OneShot));
        Assert.Equal(HoldMenuLogic.None, logic.Move(Far, ToggleB));
    }

    [Fact]
    public void Changed_contents_need_travel_again()
    {
        var logic = Opened();
        logic.Move(Far, OneShot);
        logic.Disarm();
        logic.Move(Far + Vector2.One, ToggleA);
        Assert.Equal(HoldMenuLogic.None, logic.Close());
    }

    [Fact]
    public void Sliding_hovers_nothing_until_released()
    {
        var logic = Opened();
        Assert.Equal(HoldMenuLogic.None, logic.Press(new MenuHit(HoldMenuLogic.None, Slider: true)));
        Assert.True(logic.Sliding);
        Assert.Equal(HoldMenuLogic.None, logic.Move(Far, ToggleA));
        Assert.Equal(HoldMenuLogic.None, logic.Hovered);
        logic.Release();
        logic.Move(Far, ToggleA);
        Assert.Equal(A, logic.Hovered);
    }

    [Fact]
    public void Cancel_runs_nothing()
    {
        var logic = Opened();
        logic.Move(Far, ToggleA);
        logic.Cancel();
        Assert.Equal(HoldMenuLogic.None, logic.Close());
        Assert.Equal(HoldMenuLogic.None, logic.Press(ToggleA));
    }
}

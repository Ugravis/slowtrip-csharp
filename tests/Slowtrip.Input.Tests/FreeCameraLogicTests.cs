using System.Numerics;
using Slowtrip.Input;
using Slowtrip.Render;
using Xunit;

namespace Slowtrip.Input.Tests;

public class FreeCameraLogicTests
{
    private static readonly Vector2 Somewhere = new(300f, 200f);

    private static FreeCameraLogic Freed()
    {
        var logic = new FreeCameraLogic();
        logic.OnEscape();
        return logic;
    }

    [Fact]
    public void StartsCaptured()
    {
        var logic = new FreeCameraLogic();

        Assert.True(logic.Captured);
        Assert.True(logic.OwnsMouse);
    }

    [Fact]
    public void Escape_WhenCaptured_Releases()
    {
        var logic = new FreeCameraLogic();

        Assert.Equal(CursorActions.Release, logic.OnEscape());
        Assert.False(logic.Captured);
        Assert.False(logic.OwnsMouse);
    }

    [Fact]
    public void Escape_WhenFree_DoesNothing()
    {
        Assert.Equal(CursorActions.None, Freed().OnEscape());
    }

    [Fact]
    public void Click_WhenFree_Captures()
    {
        var logic = Freed();

        Assert.Equal(CursorActions.BeginDrag, logic.OnLeftPress(Somewhere, uiWantsMouse: false));
        Assert.True(logic.OwnsMouse);
        Assert.Equal(CursorActions.EndDrag | CursorActions.Capture, logic.OnLeftRelease());
        Assert.True(logic.Captured);
    }

    [Fact]
    public void Click_WithinTolerance_StillCaptures()
    {
        var logic = Freed();
        logic.OnLeftPress(Somewhere, uiWantsMouse: false);
        logic.OnMouseMotion(new Vector2(FreeCameraLogic.ClickTolerance - 1f, 0f));

        Assert.Equal(CursorActions.EndDrag | CursorActions.Capture, logic.OnLeftRelease());
    }

    [Fact]
    public void Drag_WhenFree_LooksAndStaysFree()
    {
        var logic = Freed();
        logic.OnLeftPress(Somewhere, uiWantsMouse: false);
        logic.OnMouseMotion(new Vector2(10f, 0f));

        Assert.Equal(new Vector2(10f, 0f), logic.PendingLook);
        Assert.Equal(CursorActions.EndDrag, logic.OnLeftRelease());
        Assert.False(logic.Captured);
        Assert.Equal(Somewhere, logic.PressPosition);
    }

    [Fact]
    public void Drag_TravelAccumulatesAcrossMotionEvents()
    {
        var logic = Freed();
        logic.OnLeftPress(Somewhere, uiWantsMouse: false);
        for (var i = 0; i < 5; i++)
        {
            logic.OnMouseMotion(new Vector2(1f, 0f));
        }

        Assert.Equal(CursorActions.EndDrag, logic.OnLeftRelease());
    }

    [Fact]
    public void Press_OverUi_IsIgnored()
    {
        var logic = Freed();

        Assert.Equal(CursorActions.None, logic.OnLeftPress(Somewhere, uiWantsMouse: true));
        Assert.False(logic.OwnsMouse);
        Assert.Equal(CursorActions.None, logic.OnLeftRelease());
    }

    [Fact]
    public void Press_WhenCaptured_IsIgnored()
    {
        var logic = new FreeCameraLogic();

        Assert.Equal(CursorActions.None, logic.OnLeftPress(Somewhere, uiWantsMouse: false));
        Assert.False(logic.Pressing);
    }

    [Fact]
    public void Motion_WhenFreeAndNotPressing_IsIgnored()
    {
        var logic = Freed();
        logic.OnMouseMotion(new Vector2(50f, 50f));

        Assert.Equal(Vector2.Zero, logic.PendingLook);
    }

    [Fact]
    public void FocusLost_WhileDragging_EndsDragAndReleases()
    {
        var logic = Freed();
        logic.OnLeftPress(Somewhere, uiWantsMouse: false);

        Assert.Equal(CursorActions.EndDrag | CursorActions.Release, logic.OnFocusLost());
        Assert.False(logic.OwnsMouse);
    }

    [Fact]
    public void FocusLost_WhenCaptured_Releases()
    {
        var logic = new FreeCameraLogic();

        Assert.Equal(CursorActions.Release, logic.OnFocusLost());
        Assert.False(logic.Captured);
    }

    [Fact]
    public void Capture_DiscardsPendingLook()
    {
        var logic = new FreeCameraLogic();
        logic.OnMouseMotion(new Vector2(30f, 0f));
        logic.OnEscape();

        Assert.Equal(Vector2.Zero, logic.PendingLook);
    }

    [Fact]
    public void Wheel_ScalesSpeedWithinBounds()
    {
        var logic = new FreeCameraLogic { Speed = 20f };
        logic.OnWheel(1f, uiWantsMouse: false);
        Assert.Equal(24f, logic.Speed, precision: 3);

        logic.OnWheel(1000f, uiWantsMouse: false);
        Assert.Equal(FreeCameraLogic.MaxSpeed, logic.Speed);

        logic.OnWheel(-1000f, uiWantsMouse: false);
        Assert.Equal(FreeCameraLogic.MinSpeed, logic.Speed);
    }

    [Fact]
    public void Wheel_OverUi_KeepsSpeed()
    {
        var logic = new FreeCameraLogic { Speed = 20f };
        logic.OnWheel(3f, uiWantsMouse: true);

        Assert.Equal(20f, logic.Speed);
    }

    [Fact]
    public void Update_AppliesLookAndClampsPitch()
    {
        var logic = new FreeCameraLogic();
        var camera = Camera.Create(Vector3.Zero, yaw: 0f, pitch: 0f);
        logic.OnMouseMotion(new Vector2(100f, -100_000f));
        logic.Update(ref camera, default, 0f);

        Assert.Equal(-100f * FreeCameraLogic.LookSensitivity, camera.Yaw, precision: 5);
        Assert.Equal(FreeCameraLogic.PitchLimit, camera.Pitch);
        Assert.Equal(Vector2.Zero, logic.PendingLook);
    }

    [Fact]
    public void Update_ForwardIgnoresPitch()
    {
        var logic = new FreeCameraLogic { Speed = 10f };
        var camera = Camera.Create(Vector3.Zero, yaw: 0f, pitch: -1f);
        logic.Update(ref camera, new CameraMoveInput(Forward: 1f, Right: 0f, Up: 0f, Boost: false), 1f);

        Assert.Equal(0f, camera.Position.Y);
        Assert.Equal(-10f, camera.Position.Z, precision: 4); // Yaw 0 looks towards -Z.
    }

    [Fact]
    public void Update_DiagonalIsNormalized()
    {
        var logic = new FreeCameraLogic { Speed = 10f };
        var camera = Camera.Create(Vector3.Zero, yaw: 0f, pitch: 0f);
        logic.Update(ref camera, new CameraMoveInput(Forward: 1f, Right: 1f, Up: 0f, Boost: false), 1f);

        Assert.Equal(10f, new Vector2(camera.Position.X, camera.Position.Z).Length(), precision: 4);
    }

    [Fact]
    public void Update_BoostAndVertical()
    {
        var logic = new FreeCameraLogic { Speed = 10f };
        var camera = Camera.Create(Vector3.Zero, yaw: 0f, pitch: 0f);
        logic.Update(ref camera, new CameraMoveInput(Forward: 0f, Right: 0f, Up: 1f, Boost: true), 0.5f);

        Assert.Equal(10f * FreeCameraLogic.BoostFactor * 0.5f, camera.Position.Y, precision: 4);
    }
}

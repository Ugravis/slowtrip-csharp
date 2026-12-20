using System.Numerics;
using Slowtrip.Input;
using Slowtrip.Render;
using Xunit;

namespace Slowtrip.Input.Tests;

public class MapCameraLogicTests
{
    private const float Size = 960f;

    private static (MapCameraLogic Logic, Camera Camera) Framed()
    {
        var logic = new MapCameraLogic();
        var camera = Camera.Create(Vector3.Zero, 0f, 0f);
        logic.Frame(Vector2.Zero, new Vector2(Size), 50f, camera.FovY, 16f / 9f);
        logic.Update(ref camera, 900f);
        return (logic, camera);
    }

    [Fact]
    public void Pose_RoundTrips_AndCancelsDrags()
    {
        var (logic, _) = Framed();
        var saved = new MapCameraPose(new Vector3(1f, 2f, 3f), 42f, 0.5f, -0.7f, 900f);
        logic.OnLeftPress(uiWantsMouse: false);
        logic.Pose = saved;
        Assert.Equal(saved, logic.Pose);
        Assert.False(logic.OwnsMouse);
    }

    [Fact]
    public void Frame_LooksDownOnMapCenter_WholeMapInView()
    {
        var (logic, camera) = Framed();

        Assert.Equal(new Vector3(Size / 2f, 50f, Size / 2f), logic.Target);
        Assert.True(camera.Forward.Y < -0.99f);
        var halfVisible = logic.Distance * MathF.Tan(camera.FovY * 0.5f);
        Assert.True(halfVisible >= Size / 2f);
        Assert.Equal(logic.Target, camera.Position + (camera.Forward * logic.Distance), new Vector3EqualityComparer(1e-3f));
    }

    [Fact]
    public void Wheel_ZoomsIn_ClampedToMinDistance()
    {
        var (logic, camera) = Framed();
        var before = logic.Distance;

        logic.OnWheel(1f, uiWantsMouse: false);
        logic.Update(ref camera, 900f);
        Assert.Equal(before * MapCameraLogic.ZoomFactor, logic.Distance, 3);

        logic.OnWheel(1000f, uiWantsMouse: false);
        logic.Update(ref camera, 900f);
        Assert.Equal(MapCameraLogic.MinDistance, logic.Distance);
    }

    [Fact]
    public void Wheel_OverUi_Ignored()
    {
        var (logic, camera) = Framed();
        var before = logic.Distance;

        logic.OnWheel(3f, uiWantsMouse: true);
        logic.Update(ref camera, 900f);

        Assert.Equal(before, logic.Distance);
    }

    [Fact]
    public void LeftDrag_Orbits_PitchClamped()
    {
        var (logic, camera) = Framed();

        logic.OnLeftPress(uiWantsMouse: false);
        logic.OnMouseMotion(new Vector2(100f, -10000f));
        logic.Update(ref camera, 900f);

        Assert.True(logic.Yaw < 0f);
        Assert.Equal(MapCameraLogic.MaxPitch, logic.Pitch);
        Assert.Equal(new Vector3(Size / 2f, 50f, Size / 2f), logic.Target);
    }

    [Fact]
    public void RightDrag_PansHorizontally_Unbounded()
    {
        var (logic, camera) = Framed();

        logic.OnRightPress(uiWantsMouse: false);
        logic.OnMouseMotion(new Vector2(-50f, 0f));
        logic.Update(ref camera, 900f);
        Assert.True(logic.Target.X > Size / 2f);
        Assert.Equal(50f, logic.Target.Y);

        logic.OnMouseMotion(new Vector2(-1e6f, 1e6f));
        logic.Update(ref camera, 900f);
        Assert.True(logic.Target.X > Size * 10f);
        Assert.True(logic.Target.Z < -Size * 10f);
    }

    [Fact]
    public void ShiftLeftDrag_Pans()
    {
        var (logic, camera) = Framed();

        logic.OnLeftPress(uiWantsMouse: false, pan: true);
        logic.OnMouseMotion(new Vector2(-50f, 0f));
        logic.Update(ref camera, 900f);

        Assert.True(logic.Panning);
        Assert.Equal(0f, logic.Yaw);
        Assert.True(logic.Target.X > Size / 2f);

        logic.OnLeftRelease();
        Assert.False(logic.OwnsMouse);
    }

    [Fact]
    public void VerticalPan_AtHorizon_MovesInHeight()
    {
        var (logic, camera) = Framed();
        logic.Pitch = 0f;

        logic.OnLeftPress(uiWantsMouse: false, pan: true);
        logic.OnMouseMotion(new Vector2(0f, 100f)); // Drag down: the scene goes down, the target up.
        logic.Update(ref camera, 900f);

        Assert.True(logic.Target.Y > 50f + 50f);
        Assert.Equal(Size / 2f, logic.Target.Z, 2);
    }

    [Fact]
    public void Frame_PutsTargetOnGround()
    {
        var logic = new MapCameraLogic { GroundHeight = (x, _) => x * 0.1f };
        var camera = Camera.Create(Vector3.Zero, 0f, 0f);

        logic.Frame(Vector2.Zero, new Vector2(Size), 500f, camera.FovY, 1f);

        Assert.Equal(Size / 2f * 0.1f, logic.Target.Y, 3);
    }

    [Fact]
    public void VerticalPan_GoesBelowGround()
    {
        var logic = new MapCameraLogic { GroundHeight = (_, _) => 50f, Pitch = 0f };
        var camera = Camera.Create(Vector3.Zero, 0f, 0f);
        logic.Frame(Vector2.Zero, new Vector2(Size), 0f, camera.FovY, 1f);
        logic.Pitch = 0f;

        logic.OnLeftPress(uiWantsMouse: false, pan: true);
        logic.OnMouseMotion(new Vector2(0f, -100f));
        logic.Update(ref camera, 900f);

        Assert.True(logic.Target.Y < 0f);
    }

    [Fact]
    public void Press_OverUi_DoesNotDrag()
    {
        var logic = new MapCameraLogic();

        logic.OnLeftPress(uiWantsMouse: true);
        logic.OnRightPress(uiWantsMouse: true);

        Assert.False(logic.OwnsMouse);
    }

    [Fact]
    public void Cancel_EndsDragAndDropsMotion()
    {
        var (logic, camera) = Framed();
        logic.OnLeftPress(uiWantsMouse: false);
        logic.OnMouseMotion(new Vector2(200f, 0f));

        logic.Cancel();
        logic.Update(ref camera, 900f);

        Assert.False(logic.OwnsMouse);
        Assert.Equal(0f, logic.Yaw);
    }

    private sealed class Vector3EqualityComparer(float tolerance) : IEqualityComparer<Vector3>
    {
        public bool Equals(Vector3 a, Vector3 b) => Vector3.Distance(a, b) <= tolerance;

        public int GetHashCode(Vector3 v) => 0;
    }
}

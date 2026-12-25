using System.Numerics;
using Slowtrip.Input;
using Slowtrip.Render;
using Xunit;

namespace Slowtrip.Input.Tests;

public class ChaseCameraLogicTests
{
    private static float YawAfterRecentring(float orbitRadians)
    {
        var logic = new ChaseCameraLogic();
        var camera = Camera.Create(Vector3.Zero, 0f, 0f);
        logic.Update(ref camera, Vector3.Zero, -Vector3.UnitZ, 0f, 0.01f);
        logic.Orbit(new Vector2(-orbitRadians / ChaseCameraLogic.LookSensitivity, 0f));
        for (var i = 0; i < 300; i++)
        {
            logic.Update(ref camera, Vector3.Zero, -Vector3.UnitZ, 10f, 1f / 60f);
        }

        return camera.Yaw;
    }

    [Fact]
    public void Recentring_AfterSeveralTurns_TakesTheShortWayBack()
    {
        const float Offset = 0.8f;
        var expected = YawAfterRecentring(Offset);
        var afterTurns = YawAfterRecentring((3f * MathF.Tau) + Offset);
        Assert.Equal(expected, afterTurns, precision: 3);
    }

    [Fact]
    public void ZoomingIn_TakesBackTheTrailersSetback()
    {
        var logic = new ChaseCameraLogic { Setback = 6f, LeastSetback = 1f };
        logic.Zoom(50f);
        Assert.Equal(ChaseCameraLogic.MinDistance + 1f, logic.Distance + logic.Setback, 1e-3f);
        logic.Zoom(-50f);
        Assert.Equal(ChaseCameraLogic.MaxDistance, logic.Distance, 1e-3f);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Avoid_KeepsTheViewOutOfABody(bool over)
    {
        var camera = default(Camera);
        var half = new Vector3(1.25f, 2f, 7f);
        for (var orbit = 0; orbit < 24; orbit++)
        {
            var logic = new ChaseCameraLogic { Distance = 5f };
            logic.Orbit(new Vector2(MathF.Tau * orbit / 24f / ChaseCameraLogic.LookSensitivity, 0f));
            for (var i = 0; i < 200; i++)
            {
                logic.Avoid(new Vector3(0f, 2f, 0f), Quaternion.Identity, half, over);
                logic.Update(ref camera, Vector3.Zero, -Vector3.UnitZ, 0f, 1f / 60f);
            }

            var at = Vector3.Abs(camera.Position - new Vector3(0f, 2f, 0f));
            Assert.True(at.X > half.X || at.Y > half.Y || at.Z > half.Z, $"inside at {camera.Position}");
        }
    }
}

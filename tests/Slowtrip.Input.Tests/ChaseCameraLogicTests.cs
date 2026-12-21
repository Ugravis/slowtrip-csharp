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
}

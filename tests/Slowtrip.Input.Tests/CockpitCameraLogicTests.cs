using System.Numerics;
using Slowtrip.Input;
using Slowtrip.Render;
using Xunit;

namespace Slowtrip.Input.Tests;

public class CockpitCameraLogicTests
{
    [Fact]
    public void LooksAlong_TheVehicle_AndRollsWithIt()
    {
        var roll = 0.3f;
        var rotation = Quaternion.CreateFromAxisAngle(Vector3.UnitY, 1f);
        rotation = Quaternion.CreateFromAxisAngle(Vector3.Transform(-Vector3.UnitZ, rotation), roll) * rotation;
        var camera = Camera.Create(Vector3.Zero, 0f, 0f);
        new CockpitCameraLogic().Update(ref camera, Vector3.One, rotation, 0f, 0.01f);

        var forward = Vector3.Transform(-Vector3.UnitZ, rotation);
        var up = Vector3.Transform(Vector3.UnitY, rotation);
        Assert.Equal(Vector3.One, camera.Position);
        Assert.True(Vector3.Distance(forward, camera.Forward) < 1e-4f);
        Assert.True(Vector3.Distance(up, camera.Up) < 1e-4f);
    }

    [Fact]
    public void HeadTurn_IsLimited()
    {
        var logic = new CockpitCameraLogic();
        logic.Look(new Vector2(-100000f, 100000f));
        Assert.Equal(CockpitCameraLogic.MaxHeadYaw, logic.HeadYaw);
        Assert.Equal(-CockpitCameraLogic.MaxHeadPitchDown, logic.HeadPitch);
    }

    [Fact]
    public void HeadTurnedLeft_LooksLeft_OfALevelVehicle()
    {
        var logic = new CockpitCameraLogic();
        logic.Look(new Vector2(-MathF.PI * 0.5f / FreeCameraLogic.LookSensitivity, 0f));
        var camera = Camera.Create(Vector3.Zero, 0f, 0f);
        logic.Update(ref camera, Vector3.Zero, Quaternion.Identity, 0f, 0.01f);
        Assert.True(Vector3.Distance(-Vector3.UnitX, camera.Forward) < 1e-4f);
        Assert.Equal(0f, camera.Roll, precision: 4);
    }

    [Fact]
    public void Head_SwingsBack_AfterADelay_OnlyWhileMoving()
    {
        var logic = new CockpitCameraLogic();
        var camera = Camera.Create(Vector3.Zero, 0f, 0f);
        logic.Look(new Vector2(-300f, -100f));
        for (var i = 0; i < 600; i++)
        {
            logic.Update(ref camera, Vector3.Zero, Quaternion.Identity, 0f, 1f / 60f);
        }

        Assert.NotEqual(0f, logic.HeadYaw);
        for (var i = 0; i < 600; i++)
        {
            logic.Update(ref camera, Vector3.Zero, Quaternion.Identity, 10f, 1f / 60f);
        }

        Assert.Equal(0f, logic.HeadYaw, precision: 2);
        Assert.Equal(0f, logic.HeadPitch, precision: 2);
    }
}

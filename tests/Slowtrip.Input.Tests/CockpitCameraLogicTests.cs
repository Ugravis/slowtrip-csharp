using System.Numerics;
using Slowtrip.Input;
using Slowtrip.Render;
using Slowtrip.Render.Props;
using Slowtrip.Vehicles.Definitions;
using Slowtrip.Vehicles.Display;
using Xunit;

namespace Slowtrip.Input.Tests;

public class CockpitCameraLogicTests
{
    private static readonly HeadMount Head = new(Neck: new Vector3(-0.4f, 1.5f, 0.1f), Eye: new Vector3(-0.4f, 1.58f, 0f), WindowX: -0.9f);

    [Fact]
    public void LooksAlong_TheVehicle_AndRollsWithIt()
    {
        var roll = 0.3f;
        var rotation = Quaternion.CreateFromAxisAngle(Vector3.UnitY, 1f);
        rotation = Quaternion.CreateFromAxisAngle(Vector3.Transform(-Vector3.UnitZ, rotation), roll) * rotation;
        var camera = Camera.Create(Vector3.Zero, 0f, 0f);
        new CockpitCameraLogic().Update(ref camera, Head, Vector3.One, rotation, 0f, 0.01f);

        var forward = Vector3.Transform(-Vector3.UnitZ, rotation);
        var up = Vector3.Transform(Vector3.UnitY, rotation);
        Assert.True(Vector3.Distance(Vector3.One + Vector3.Transform(Head.Eye, rotation), camera.Position) < 1e-4f);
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
        logic.Update(ref camera, Head, Vector3.Zero, Quaternion.Identity, 0f, 0.01f);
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
            logic.Update(ref camera, Head, Vector3.Zero, Quaternion.Identity, 0f, 1f / 60f);
        }

        Assert.NotEqual(0f, logic.HeadYaw);
        for (var i = 0; i < 600; i++)
        {
            logic.Update(ref camera, Head, Vector3.Zero, Quaternion.Identity, 10f, 1f / 60f);
        }

        Assert.Equal(0f, logic.HeadYaw, precision: 2);
        Assert.Equal(0f, logic.HeadPitch, precision: 2);
    }

    [Fact]
    public void Eyes_SwingAboutTheNeck_BeforeAnyLean()
    {
        var eye = Turned(yaw: 1.1f, pitch: 0f).EyePosition(Head);
        var expected = Head.Neck + new Vector3(-0.1f * MathF.Sin(1.1f), 0.08f, -0.1f * MathF.Cos(1.1f));
        Assert.True(Vector3.Distance(expected, eye) < 1e-4f, $"{eye}");
    }

    [Fact]
    public void LookingBackLeft_PutsTheEyesOutOfTheWindow()
    {
        var eye = Turned(yaw: 2.5f, pitch: 0f).EyePosition(Head);
        Assert.Equal(Head.WindowX - 0.2f, eye.X, precision: 4);
        Assert.Equal(Head.Eye.Y - 0.04f, eye.Y, precision: 4);
        Assert.Equal(Head.Neck.Z - (0.1f * MathF.Cos(2.5f)) - 0.08f, eye.Z, precision: 4);
    }

    [Fact]
    public void LookingBackRight_LeansIntoTheCab()
    {
        var eye = Turned(yaw: -2.7f, pitch: 0f).EyePosition(Head);
        Assert.Equal(Head.Neck.X + (0.1f * MathF.Sin(2.7f)) + 0.26f, eye.X, precision: 4);
        Assert.Equal(Head.Eye.Y + 0.03f, eye.Y, precision: 4);
        Assert.Equal(Head.Neck.Z - (0.1f * MathF.Cos(2.7f)) + 0.05f, eye.Z, precision: 4);
    }

    [Fact]
    public void LookingDown_LeansTowardsTheWheel()
    {
        var down = CockpitCameraLogic.MaxHeadPitchDown;
        var eye = Turned(yaw: 0f, pitch: -down).EyePosition(Head);
        var (sin, cos) = MathF.SinCos(down * 0.5f); // The neck does half of it.
        Assert.Equal(Head.Neck.Y + (0.08f * cos) - (0.1f * sin) - 0.03f, eye.Y, precision: 4);
        Assert.Equal(Head.Neck.Z - (0.1f * cos) - (0.08f * sin) - 0.07f, eye.Z, precision: 4);
    }

    /// <summary>Wherever the driver looks, whatever the seat, the near plane (up to 21:9) stays clear of their own body.</summary>
    [Theory]
    [InlineData(12f)]
    [InlineData(22f)]
    [InlineData(38f)]
    public void View_NeverGoesThroughTheBody(float recline)
    {
        var driver = new DriverDefinition { Recline = recline };
        var head = new HeadMount(driver.NeckPivot, driver.EyePosition, -0.88f);
        var tan = MathF.Tan(MathF.PI / 6f);
        var clearance = CockpitCameraLogic.NearPlane * MathF.Sqrt(1f + (tan * tan * (1f + (21f / 9f * 21f / 9f))));
        var vertices = new PropVertex[SeatedMannequinMesh.VertexCount];
        foreach (var turn in new[] { -SteeringGrip.MaxDown, 0f, SteeringGrip.MaxUp })
        {
            var mesh = new PropMeshBuilder(vertices);
            SeatedMannequinMesh.Add(ref mesh, DriverPose.Place(driver, turn, new HandPose(turn, 0f), new HandPose(-turn, 1f)), Matrix4x4.Identity, Vector3.One, fromInside: true);
            for (var yaw = -2.7f; yaw <= 2.7f; yaw += 0.15f)
            {
                for (var pitch = -1.3f; pitch <= 1f; pitch += 0.1f)
                {
                    var eye = Turned(yaw, pitch).EyePosition(head);
                    for (var i = 0; i < mesh.Count; i += 3)
                    {
                        var distance = Distance(eye, vertices[i].Position, vertices[i + 1].Position, vertices[i + 2].Position);
                        Assert.True(distance > clearance, $"{distance} m from the body, yaw {yaw}, pitch {pitch}, wheel {turn}, triangle {i / 3}");
                    }
                }
            }
        }
    }

    /// <summary>From a point to a triangle.</summary>
    private static float Distance(Vector3 p, Vector3 a, Vector3 b, Vector3 c)
    {
        var n = Vector3.Normalize(Vector3.Cross(b - a, c - a));
        var inside = Vector3.Dot(Vector3.Cross(b - a, p - a), n) >= 0f && Vector3.Dot(Vector3.Cross(c - b, p - b), n) >= 0f && Vector3.Dot(Vector3.Cross(a - c, p - c), n) >= 0f;
        return inside ? MathF.Abs(Vector3.Dot(p - a, n)) : MathF.Min(ToEdge(a, b), MathF.Min(ToEdge(b, c), ToEdge(c, a)));

        float ToEdge(Vector3 from, Vector3 to)
        {
            var edge = to - from;
            return Vector3.Distance(p, from + (edge * Math.Clamp(Vector3.Dot(p - from, edge) / edge.LengthSquared(), 0f, 1f)));
        }
    }

    /// <summary>Half a degree of head turn never moves the eyes more than a couple of centimetres.</summary>
    [Fact]
    public void Eyes_NeverJump()
    {
        const float Step = MathF.PI / 360f;
        var logic = Turned(-CockpitCameraLogic.MaxHeadYaw, -0.6f);
        var previous = logic.EyePosition(Head);
        while (logic.HeadYaw < CockpitCameraLogic.MaxHeadYaw)
        {
            logic.Look(new Vector2(-Step / FreeCameraLogic.LookSensitivity, 0f));
            var eye = logic.EyePosition(Head);
            Assert.True(Vector3.Distance(previous, eye) < 0.02f, $"{Vector3.Distance(previous, eye)} m at {logic.HeadYaw}");
            previous = eye;
        }
    }

    private static CockpitCameraLogic Turned(float yaw, float pitch)
    {
        var logic = new CockpitCameraLogic();
        logic.Look(new Vector2(-yaw, -pitch) / FreeCameraLogic.LookSensitivity);
        return logic;
    }
}

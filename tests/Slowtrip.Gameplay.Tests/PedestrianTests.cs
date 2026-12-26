using System.Numerics;
using Slowtrip.Gameplay.Characters;
using Slowtrip.Gameplay.Geometry;
using Xunit;

namespace Slowtrip.Gameplay.Tests;

public class PedestrianTests
{
    private const float Dt = 1f / 120f;
    private static readonly Func<float, float, float> Flat = (_, _) => 0f;

    private static Pedestrian OnGround(Vector3 feet)
    {
        var p = new Pedestrian(new PedestrianSettings());
        p.Place(feet);
        Run(p, 0.1f, Flat);
        return p;
    }

    private static void Run(Pedestrian p, float seconds, Func<float, float, float> ground, params OrientedBox[] obstacles)
    {
        for (var t = 0f; t < seconds; t += Dt)
        {
            p.Step(Dt, ground, obstacles);
        }
    }

    [Fact]
    public void Walking_Forward_AtYawZero_GoesTowardsMinusZ_AtWalkSpeed()
    {
        var p = OnGround(Vector3.Zero);
        p.Input = new PedestrianInput(new Vector2(0f, 1f), 0f, Run: false, Crouch: false);
        Run(p, 2f, Flat);
        Assert.True(p.Grounded);
        Assert.Equal(-p.Settings.WalkSpeed, p.Velocity.Z, precision: 3);
        Assert.Equal(-p.Settings.WalkSpeed * 2f, p.Position.Z, precision: 1);
        Assert.Equal(0f, p.Position.Y, precision: 4);
    }

    [Fact]
    public void Walking_StopsAtTheEdgeOfTheArea()
    {
        var p = OnGround(Vector3.Zero);
        p.Area = (new Vector2(-1f), new Vector2(1f));
        p.Input = new PedestrianInput(new Vector2(0f, 1f), 0f, Run: true, Crouch: false);
        Run(p, 2f, Flat);
        Assert.Equal(-1f, p.Position.Z, precision: 4);
        Assert.True(p.Grounded);
    }

    [Fact]
    public void Carried_MovesByJustThat_AndTheEyeFollowsSmoothly()
    {
        var p = OnGround(Vector3.Zero);
        p.Carry(new Vector3(0.1f, 0f, 0.2f));
        p.Step(Dt, Flat, []);
        Assert.Equal(new Vector3(0.1f, 0f, 0.2f), p.Position);
        Assert.Equal(0.05f, p.InterpolatedEye(0.5f).X, precision: 4);
        Assert.Equal(Vector3.Zero, p.Velocity);
        p.Step(Dt, Flat, []);
        Assert.Equal(0.1f, p.Position.X, precision: 5);
    }

    [Fact]
    public void Running_IsFasterThanWalking_AndCrouching_Slower()
    {
        var run = OnGround(Vector3.Zero);
        run.Input = new PedestrianInput(new Vector2(1f, 0f), 0f, Run: true, Crouch: false);
        var crouch = OnGround(Vector3.Zero);
        crouch.Input = new PedestrianInput(new Vector2(1f, 0f), 0f, Run: true, Crouch: true);
        Run(run, 1f, Flat);
        Run(crouch, 1f, Flat);
        Assert.Equal(run.Settings.RunSpeed, run.Velocity.X, precision: 3);
        Assert.Equal(crouch.Settings.CrouchSpeed, crouch.Velocity.X, precision: 3);
        Assert.Equal(crouch.Settings.CrouchHeight, crouch.Height, precision: 3);
    }

    [Theory]
    [InlineData(true, 0.5f, 0.7f)]
    [InlineData(false, 0.2f, 0.3f)]
    public void Released_GlidesAShortWay_AndAlmostStopsIn025s(bool run, float min, float max)
    {
        var p = OnGround(Vector3.Zero);
        p.Input = new PedestrianInput(new Vector2(0f, 1f), 0f, run, Crouch: false);
        Run(p, 2f, Flat);
        var released = p.Position.Z;
        p.Input = default;
        Run(p, 0.25f, Flat);
        Assert.True(p.Velocity.Length() < 0.1f * (run ? p.Settings.RunSpeed : p.Settings.WalkSpeed));
        Run(p, 1f, Flat);
        Assert.Equal(Vector3.Zero, p.Velocity);
        Assert.InRange(released - p.Position.Z, min, max);
    }

    [Fact]
    public void Jump_ReachesItsHeight_AndLands()
    {
        var p = OnGround(Vector3.Zero);
        p.RequestJump();
        var apex = 0f;
        for (var i = 0; i < 240; i++)
        {
            p.Step(Dt, Flat, []);
            apex = MathF.Max(apex, p.Position.Y);
        }

        Assert.InRange(apex, 0.85f, 0.92f);
        Assert.True(p.Grounded);
        Assert.Equal(0f, p.Position.Y);
    }

    [Fact]
    public void HoldingJump_JumpsAgain_OnEveryLanding()
    {
        var p = OnGround(Vector3.Zero);
        p.Input = new PedestrianInput(Vector2.Zero, 0f, Run: false, Crouch: false, Jump: true);
        var takeOffs = 0;
        var wasGrounded = true;
        for (var i = 0; i < 360; i++)
        {
            p.Step(Dt, Flat, []);
            takeOffs += wasGrounded && !p.Grounded ? 1 : 0;
            wasGrounded = p.Grounded;
        }

        Assert.InRange(takeOffs, 3, 4); // 3 s, about 0.86 s per jump.
    }

    [Fact]
    public void StandsOn_ATiltedRoof_AtItsSurface()
    {
        var tilt = Quaternion.CreateFromAxisAngle(Vector3.UnitZ, 0.2f);
        var box = new OrientedBox(new Vector3(0f, 1.2f, 0f), new Vector3(1f, 0.7f, 2.5f), tilt);
        var p = new Pedestrian(new PedestrianSettings());
        p.Place(new Vector3(0f, 6f, 0f));
        Run(p, 3f, Flat, box);
        Assert.True(p.Grounded);

        // The capsule's round bottom rests on the slope: its centre is one radius off the face.
        var up = Vector3.Transform(Vector3.UnitY, tilt);
        var sphere = p.Position + new Vector3(0f, p.Settings.Radius, 0f);
        Assert.Equal(0.7f + p.Settings.Radius, Vector3.Dot(sphere - box.Center, up), precision: 2);
    }

    [Fact]
    public void WalksUnder_NothingButHits_ABoxAtHeadHeight()
    {
        var beam = new OrientedBox(new Vector3(0f, 1.6f, -3f), new Vector3(2f, 0.1f, 0.2f), Quaternion.Identity);
        var p = OnGround(Vector3.Zero);
        p.Input = new PedestrianInput(new Vector2(0f, 1f), 0f, Run: false, Crouch: false);
        Run(p, 3f, Flat, beam);
        Assert.True(p.Position.Z > -3f, "Stopped by the beam at head height.");

        var crouched = OnGround(Vector3.Zero);
        crouched.Input = new PedestrianInput(new Vector2(0f, 1f), 0f, Run: false, Crouch: true);
        Run(crouched, 4f, Flat, beam);
        Assert.True(crouched.Position.Z < -3.5f, "Crouched, passes under it.");
    }

    [Fact]
    public void WalksOff_ARoof_OntoALowerBox()
    {
        OrientedBox[] pickup =
        [
            new(new Vector3(0f, 0.9f, 0f), new Vector3(1f, 0.4f, 2.7f), Quaternion.Identity), // Lower body, top 1.3 m.
            new(new Vector3(0f, 1.575f, 0f), new Vector3(0.9f, 0.275f, 1f), Quaternion.Identity), // Cab, top 1.85 m.
        ];
        var p = new Pedestrian(new PedestrianSettings());
        p.Place(new Vector3(0f, 1.85f, 0f));
        Run(p, 0.2f, Flat, pickup);
        Assert.Equal(1.85f, p.Position.Y, precision: 2);
        p.Input = new PedestrianInput(new Vector2(0f, 1f), 0f, Run: false, Crouch: false);
        Run(p, 0.45f, Flat, pickup); // Off the cab's front edge (z = -1), onto the hood (to z = -2.7).
        p.Input = default;
        Run(p, 1f, Flat, pickup);
        Assert.True(p.Position.Z < -1f);
        Assert.Equal(1.3f, p.Position.Y, precision: 2);
    }

    [Fact]
    public void JumpingInARow_TurnsRound_AtOnce()
    {
        var p = OnGround(Vector3.Zero);
        p.Input = new PedestrianInput(new Vector2(0f, 1f), 0f, Run: true, Crouch: false, Jump: true);
        Run(p, 2f, Flat);
        p.Input = p.Input with { Yaw = MathF.PI }; // About-turn, still running and jumping.
        p.Step(Dt, Flat, []);
        Assert.Equal(p.Settings.RunSpeed, p.Velocity.Z, precision: 3);
    }

    [Fact]
    public void Dropped_FromHigh_FallsToTheGround()
    {
        var p = new Pedestrian(new PedestrianSettings());
        p.Place(new Vector3(0f, 30f, 0f));
        Run(p, 5f, (_, _) => 2f);
        Assert.True(p.Grounded);
        Assert.Equal(2f, p.Position.Y, precision: 4);
    }

    [Fact]
    public void Walks_DownAGentleSlope_WithoutLeavingIt()
    {
        static float Slope(float x, float z) => z * 0.3f; // Goes down towards -Z.
        var p = new Pedestrian(new PedestrianSettings());
        p.Place(Vector3.Zero);
        Run(p, 0.1f, Slope); // Settle on it first.
        p.Input = new PedestrianInput(new Vector2(0f, 1f), 0f, Run: true, Crouch: false);
        for (var i = 0; i < 240; i++)
        {
            p.Step(Dt, Slope, []);
            Assert.True(p.Grounded);
        }

        Assert.Equal(Slope(p.Position.X, p.Position.Z), p.Position.Y, precision: 3);
    }

    [Fact]
    public void Cannot_WalkUpAWall()
    {
        static float Cliff(float x, float z) => z < -1f ? 5f : 0f;
        var p = OnGround(Vector3.Zero);
        p.Input = new PedestrianInput(new Vector2(0f, 1f), 0f, Run: false, Crouch: false);
        Run(p, 3f, Cliff);
        Assert.True(p.Position.Z > -1f);
        Assert.Equal(0f, p.Position.Y);
    }

    [Fact]
    public void Is_PushedOutOf_AVehicleBox_AndStopsAgainstIt()
    {
        var box = new OrientedBox(new Vector3(0f, 1.2f, -3f), new Vector3(1f, 0.7f, 2.5f), Quaternion.CreateFromAxisAngle(Vector3.UnitY, MathF.PI * 0.5f));
        var p = OnGround(Vector3.Zero);
        p.Input = new PedestrianInput(new Vector2(0f, 1f), 0f, Run: false, Crouch: false);
        Run(p, 4f, Flat, box);

        // Turned a quarter, the box's width runs along Z: its near face is at z = -3 + 1.
        Assert.InRange(p.Position.Z, -2f + p.Settings.Radius - 0.01f, -2f + p.Settings.Radius + 0.01f);
    }

    [Fact]
    public void Lands_OnARoof_WhenDroppedAboveIt()
    {
        var box = new OrientedBox(new Vector3(0f, 1.2f, 0f), new Vector3(1f, 0.7f, 2.5f), Quaternion.Identity);
        var p = new Pedestrian(new PedestrianSettings());
        p.Place(new Vector3(0.2f, 10f, 0.5f));
        Run(p, 3f, Flat, box);
        Assert.True(p.Grounded);
        Assert.Equal(1.9f, p.Position.Y, precision: 4);
    }

    [Fact]
    public void Placed_InsideABox_EndsUpBesideIt()
    {
        var box = new OrientedBox(new Vector3(0f, 1.2f, 0f), new Vector3(1f, 0.7f, 2.5f), Quaternion.Identity);
        var p = new Pedestrian(new PedestrianSettings());
        p.Place(new Vector3(0.8f, 0f, 0f));
        Run(p, 0.1f, Flat, box);
        Assert.Equal(1f + p.Settings.Radius, p.Position.X, precision: 3);
    }
}

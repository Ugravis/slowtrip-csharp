using System.Numerics;
using Slowtrip.Vehicles.Definitions;
using Slowtrip.Vehicles.Display;
using Slowtrip.Vehicles.Simulation;
using Xunit;

namespace Slowtrip.Vehicles.Tests;

/// <summary>The seated driver and the steering wheel, in every shipped vehicle.</summary>
public class DriverPoseTests
{
    private const float Degree = MathF.PI / 180f;
    private const float Frame = 1f / 60f;

    public static TheoryData<string> Vehicles =>
        ["suv_compact", "pickup_ifs", "pickup_hd_ifs_leaf", "pickup_hd_coil_leaf", "loader_articulated", "harvester_8w", "forwarder_8w", "truck_6x6", "military_10x10", "tractor_4x2", "tractor_6x4", "tractor_low", "rigid_6x4", "race_gt3", "van_cargo", "van_camper_4x4"];

    [Theory]
    [MemberData(nameof(Vehicles))]
    public void Driver_FitsInTheCab_AndSeesOverTheBelt(string id)
    {
        var d = TestWorld.Load(id);
        var eye = d.Driver.EyePosition;
        var cabFront = -d.Chassis.BodyForward - d.Chassis.CabForward - (d.Chassis.CabLength * 0.5f);
        var toWindscreen = eye.Z - cabFront;
        Assert.InRange(toWindscreen, 0.6f, 1.2f);
        Assert.True(eye.Y > d.Chassis.BeltHeight + 0.15f, $"eyes at {eye.Y}");
        var headroom = d.Chassis.Height - (d.Driver.TorsoTop.Y + SeatedBody.HeadRise + SeatedBody.HeadRadius);
        Assert.InRange(headroom, 0.08f, d.Chassis.Height > 3.5f || d.Category == VehicleCategory.Van ? 1.1f : 0.5f); // One stands up in a sleeper cab, or a van.
        Assert.True(-d.Driver.Offset - SeatedBody.ShoulderHalfWidth > -d.CabHalfWidth, "shoulder through the door");
    }

    /// <summary>Lock to lock and back: arms reach the hands, nothing jumps, one hand always holds and they never cross.</summary>
    [Theory]
    [MemberData(nameof(Vehicles))]
    public void Hands_ReachTheWheel_FromLockToLock(string id)
    {
        var driver = TestWorld.Load(id).Driver;
        var motion = new SteeringMotion();
        var previous = DriverPose.Place(driver, 0f, default, default);
        for (var i = 0; i < 600; i++)
        {
            var target = (i / 150) switch { 0 => 1f, 1 => -1f, 2 => 1f, _ => 0f } * driver.Wheel.LockAngle * Degree;
            motion.Update(target, steering: target != 0f, Frame);
            var pose = DriverPose.Place(driver, motion.WheelAngle, motion.Left, motion.Right);
            Check(pose.LeftArm, previous.LeftArm, motion.Left, -1f);
            Check(pose.RightArm, previous.RightArm, motion.Right, 1f);
            Assert.True(motion.Left.Lift == 0f || motion.Right.Lift == 0f, $"no hand on the wheel at frame {i}");
            Assert.True(pose.RightArm.Tip.X - pose.LeftArm.Tip.X > 0.03f, $"hands cross at frame {i}");
            previous = pose;

            void Check(LimbPose arm, LimbPose before, HandPose hand, float side)
            {
                var off = Vector3.Distance(SteeringGrip.Hand(driver, motion.WheelAngle, hand, side), arm.Tip);
                Assert.True(off < 0.005f, $"hand {off} m out of reach at {hand.Turn / Degree}°");
                Assert.Equal(SeatedBody.UpperArm, Vector3.Distance(arm.Root, arm.Joint), precision: 3);
                Assert.Equal(SeatedBody.Forearm, Vector3.Distance(arm.Joint, arm.Tip), precision: 3);
                var speed = Vector3.Distance(arm.Tip, before.Tip) / Frame;
                Assert.True(speed < 2.2f, $"hand at {speed} m/s, frame {i}");
                Assert.True(Vector3.Distance(arm.Joint, before.Joint) / Frame < 2.5f, $"elbow jumps at frame {i}");
            }
        }
    }

    /// <summary>Hands at rest, elbows are bent as a relaxed driver's: neither folded against the chest nor stretched.</summary>
    [Theory]
    [MemberData(nameof(Vehicles))]
    public void Elbows_AreRelaxed(string id)
    {
        var arm = DriverPose.Place(TestWorld.Load(id).Driver, 0f, default, default).LeftArm;
        var opening = MathF.Acos(Vector3.Dot(Vector3.Normalize(arm.Root - arm.Joint), Vector3.Normalize(arm.Tip - arm.Joint))) / Degree;
        Assert.InRange(opening, 100f, 135f);
    }

    [Fact]
    public void SmallTurn_HandsHoldTheRim()
    {
        var motion = new SteeringMotion();
        for (var i = 0; i < 60; i++)
        {
            motion.Update(0.5f, steering: true, Frame);
            Assert.Equal(motion.WheelAngle, motion.Left.Turn, precision: 4);
            Assert.Equal(motion.WheelAngle, motion.Right.Turn, precision: 4);
            Assert.Equal(0f, motion.Left.Lift + motion.Right.Lift);
        }
    }

    /// <summary>A full lock takes a few grips, not a flurry.</summary>
    [Fact]
    public void FullLock_TakesAFewGrips()
    {
        var motion = new SteeringMotion();
        var grips = 0;
        var moving = false;
        for (var i = 0; i < 120; i++)
        {
            motion.Update(270f * Degree, steering: true, Frame);
            var now = motion.Left.Lift + motion.Right.Lift > 0f;
            grips += now && !moving ? 1 : 0;
            moving = now;
        }

        Assert.Equal(270f * Degree, motion.WheelAngle, precision: 2);
        Assert.InRange(grips, 1, 4);
    }

    [Fact]
    public void KeysReleased_HandsGoToRest_WhileTheWheelComesBack()
    {
        var motion = new SteeringMotion();
        for (var i = 0; i < 25; i++)
        {
            motion.Update(4f, steering: true, Frame);
        }

        for (var i = 0; i < 90; i++)
        {
            motion.Update(0f, steering: false, Frame);
        }

        Assert.Equal(0f, motion.Left.Turn, precision: 2);
        Assert.Equal(0f, motion.Right.Turn, precision: 2);
        Assert.Equal(0f, motion.Left.Lift + motion.Right.Lift);
        Assert.Equal(0f, motion.WheelAngle, precision: 2);
    }

    [Theory]
    [MemberData(nameof(Vehicles))]
    public void Feet_ReachThePedals_AndTheWheelClearsTheThighs(string id)
    {
        var driver = TestWorld.Load(id).Driver;
        var pose = DriverPose.Place(driver, 0f, default, default);
        Assert.Equal(-driver.PedalForward, pose.LeftLeg.End.Z, precision: 3);
        Assert.True(pose.LeftLeg.Joint.Y > pose.LeftLeg.End.Y + 0.1f, "knee bends upwards");

        var bottom = Vector3.Transform(SteeringGrip.Rim(driver.Wheel, MathF.PI), SteeringGrip.WheelToVehicle(driver));
        var leg = pose.LeftLeg;
        var t = Math.Clamp((bottom.Z - leg.Root.Z) / (leg.Joint.Z - leg.Root.Z), 0f, 1f);
        Assert.True(bottom.Y - float.Lerp(leg.Root.Y, leg.Joint.Y, t) > 0.08f, $"rim {bottom.Y - float.Lerp(leg.Root.Y, leg.Joint.Y, t)} m over the thigh's middle");
        var chest = float.Lerp(driver.Hip.Z, driver.TorsoTop.Z, 0.5f) - 0.11f;
        Assert.True(chest - bottom.Z > 0.05f, $"rim {chest - bottom.Z} m from the chest");
    }

    [Fact]
    public void Hands_StartAtNineAndThree_AndFollowTheRim()
    {
        var driver = TestWorld.Load("pickup_ifs").Driver;
        var r = driver.Wheel.Radius;
        Assert.True(Matrix4x4.Invert(SteeringGrip.WheelToVehicle(driver), out var toWheel));
        Assert.True(Vector3.Distance(new Vector3(-r, 0f, 0f), Vector3.Transform(SteeringGrip.Hand(driver, 0f, new HandPose(0f, 0f), -1f), toWheel)) < 1e-3f);
        Assert.True(Vector3.Distance(new Vector3(r, 0f, 0f), Vector3.Transform(SteeringGrip.Hand(driver, 0f, new HandPose(0f, 0f), 1f), toWheel)) < 1e-3f);

        // To the right, clockwise: the left hand goes up, the right one down.
        Assert.True(Vector3.Transform(SteeringGrip.Hand(driver, 0.5f, new HandPose(0.5f, 0f), -1f), toWheel).Y > 0.05f);
        Assert.True(Vector3.Transform(SteeringGrip.Hand(driver, 0.5f, new HandPose(0.5f, 0f), 1f), toWheel).Y < -0.05f);
    }

    [Fact]
    public void SteeringWheel_FollowsTheFrontWheels()
    {
        using var world = new TestWorld();
        var vehicle = world.Spawn(TestWorld.Load("pickup_ifs"));
        Assert.Equal(0f, vehicle.InterpolateSteering(1f));
        vehicle.Controls = new VehicleControls { Steer = 1f };
        world.Run(vehicle, 1f);
        Assert.InRange(vehicle.InterpolateSteering(1f), 0.9f, 1f);
        vehicle.Controls = VehicleControls.None;
        world.Run(vehicle, 1f);
        Assert.Equal(0f, vehicle.InterpolateSteering(1f), precision: 3);
    }

    [Fact]
    public void Place_AllocatesNothing()
    {
        var driver = TestWorld.Load("truck_6x6").Driver;
        var sum = 0f;
        Allocations.AssertNone(() =>
        {
            for (var i = 0; i < 1000; i++)
            {
                sum += DriverPose.Place(driver, i * 0.01f, new HandPose(i * 0.001f, 0f), default).LeftArm.Joint.Y;
            }
        });
        Assert.NotEqual(0f, sum);
    }
}

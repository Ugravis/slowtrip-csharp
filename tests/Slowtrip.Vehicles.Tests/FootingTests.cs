using System.Numerics;
using Slowtrip.Vehicles.Definitions;
using Slowtrip.Vehicles.Display;
using Slowtrip.Vehicles.Simulation;
using Xunit;

namespace Slowtrip.Vehicles.Tests;

/// <summary>What the feet of a rider do as they start, coast, turn and stop.</summary>
public class FootingTests
{
    public static TheoryData<string> Bicycles => ["bike_road", "bike_mtb"];

    public static TheoryData<string> Motorcycles => ["moto_road", "moto_cross"];

    [Theory]
    [MemberData(nameof(Bicycles))]
    public void Start_PushesOnceWithTheFootThenPedals(string id)
    {
        using var world = new TestWorld();
        var bike = Mount(world, id);
        Assert.Equal(MathF.PI * 0.25f, bike.InterpolateCranks(1f), 0.1f); // The right pedal ready.
        bike.Controls = new VehicleControls { Drive = 1f };
        var (pushes, last) = (0, false);
        var planted = float.NaN;
        for (var i = 0; i < 360; i++)
        {
            world.Run(bike, TestWorld.Step);
            pushes += bike.Kicking && !last ? 1 : 0;
            last = bike.Kicking;
            if (!bike.Kicking)
            {
                continue;
            }

            Assert.Equal(0f, bike.Cadence);
            var toe = bike.Body.Position + Vector3.Transform(Rider(bike).LeftLeg.Tip, bike.Body.Rotation);
            Assert.InRange(toe.Y, 0f, 0.13f);
            var at = toe.Z;
            planted = float.IsNaN(planted) ? at : planted;
            Assert.InRange(at - planted, -0.12f, 0.12f); // Does not slide.
        }

        Assert.Equal(1, pushes);
        Assert.Equal(0f, bike.FootDown);
        Assert.Equal(0f, bike.Posture.Stride);
        Assert.True(bike.Cadence > 0f);
        Assert.True(bike.ForwardSpeed > 3f);
    }

    [Theory]
    [MemberData(nameof(Bicycles))]
    public void Push_GetsTheBikeRolling(string id)
    {
        using var world = new TestWorld();
        var bike = Mount(world, id);
        bike.Controls = new VehicleControls { Drive = 1f };
        world.Run(bike, TestWorld.Step);
        Assert.True(bike.Kicking);
        while (bike.Kicking)
        {
            world.Run(bike, TestWorld.Step);
        }

        Assert.InRange(bike.ForwardSpeed, 0.8f, 1.8f);
    }

    [Theory]
    [MemberData(nameof(Bicycles))]
    public void Coasting_BendsOneLegMore_TheInsideOneInTurns(string id)
    {
        using var world = new TestWorld();
        var bike = Mount(world, id);
        bike.Controls = new VehicleControls { Drive = 1f };
        world.Run(bike, 12f);
        bike.Controls = default;
        world.Run(bike, 1.2f);
        Assert.True(MathF.Abs(LeftMoreBent(bike)) > 0.12f, $"{LeftMoreBent(bike)}");
        Assert.Equal(0f, bike.Cadence);

        foreach (var side in (ReadOnlySpan<float>)[1f, -1f, 1f])
        {
            bike.Controls = new VehicleControls { Steer = side };
            world.Run(bike, 1.3f);
            Assert.True(bike.ForwardSpeed > 3f, $"{bike.ForwardSpeed}");
            Assert.True(LeftMoreBent(bike) * -side > 0.12f, $"{side}: {LeftMoreBent(bike)}");
            Assert.True(bike.Posture.Hang * side > 0.3f);
        }
    }

    [Theory]
    [MemberData(nameof(Bicycles))]
    public void Stop_LandsTheFootAheadThenBringsThePedalUp(string id)
    {
        using var world = new TestWorld();
        var bike = Mount(world, id);
        bike.Controls = new VehicleControls { Drive = 1f };
        world.Run(bike, 6f);
        bike.Controls = new VehicleControls { Drive = -0.5f };
        var ahead = 0f;
        while (bike.ForwardSpeed > 0.45f)
        {
            world.Run(bike, TestWorld.Step);
            ahead = MathF.Min(ahead, bike.Posture.Stride);
        }

        Assert.True(ahead < -0.05f, $"{ahead}");
        Assert.Equal(MathF.PI, bike.InterpolateCranks(1f), 0.4f); // On the right pedal, down.
        bike.Controls = default;
        world.Run(bike, 2f);
        Assert.Equal(1f, bike.FootDown);
        Assert.InRange(bike.Posture.Stride, -0.2f, 0.11f);
        Assert.Equal(MathF.PI * 0.25f, bike.InterpolateCranks(1f), 0.1f);
    }

    /// <summary>However slowly the bike stops, the foot does not take longer.</summary>
    [Theory]
    [InlineData("bike_road", 0f)]
    [InlineData("bike_mtb", 0f)]
    [InlineData("moto_road", 0f)]
    [InlineData("bike_road", -0.2f)]
    [InlineData("bike_mtb", -1f)]
    [InlineData("moto_cross", -0.3f)]
    public void Stop_PutsTheFootDownInOneGo(string id, float drive)
    {
        using var world = new TestWorld();
        var bike = Mount(world, id);
        for (var v = 0.1f; v <= 2.5f; v += 0.1f)
        {
            bike.Body.SetVelocity(new Vector3(0f, 0f, -v), Vector3.Zero);
            world.Run(bike, TestWorld.Step);
        }

        world.Run(bike, 0.3f);
        Assert.Equal(0f, bike.FootDown);
        var (moving, last) = (0f, 0f);
        for (var i = 0; i < 120 * 40 && bike.FootDown < 1f; i++)
        {
            bike.Controls = new VehicleControls { Drive = drive };
            world.Run(bike, TestWorld.Step);
            Assert.True(bike.FootDown >= last); // Never back up on the way.
            last = bike.FootDown;
            moving += last is > 0f and < 1f ? TestWorld.Step : 0f;
        }

        Assert.Equal(1f, bike.FootDown);
        Assert.InRange(moving, 0.2f, 0.3f);
    }

    [Theory]
    [MemberData(nameof(Bicycles))]
    public void Turning_OffThePedals_TheRiderIsReadyAtOnce(string id)
    {
        using var world = new TestWorld();
        var bike = Mount(world, id);
        bike.Controls = new VehicleControls { Drive = 1f };
        world.Run(bike, 8f);
        foreach (var side in (ReadOnlySpan<float>)[1f, -1f])
        {
            bike.Controls = new VehicleControls { Steer = side };
            world.Run(bike, 0.45f);
            Assert.True(LeftMoreBent(bike) * -side > 0.12f, $"{side}: {LeftMoreBent(bike)}");
            Assert.Equal(side, bike.Posture.Gaze, 0.01f);
            Assert.True(Rider(bike).Gaze.X * side > 0.4f);
        }
    }

    [Theory]
    [InlineData("bike_road")]
    [InlineData("bike_mtb")]
    [InlineData("moto_road")]
    [InlineData("moto_cross")]
    public void Backwards_StepsWithBothFeet(string id)
    {
        using var world = new TestWorld();
        var bike = Mount(world, id);
        bike.Controls = new VehicleControls { Drive = -1f };
        world.Run(bike, 1.5f);
        var steps = 0;
        var last = 0f;
        for (var i = 0; i < 240; i++)
        {
            world.Run(bike, TestWorld.Step);
            var rider = Rider(bike);
            var left = bike.Body.Position + Vector3.Transform(rider.LeftLeg.Tip, bike.Body.Rotation);
            var right = bike.Body.Position + Vector3.Transform(rider.RightLeg.Tip, bike.Body.Rotation);
            Assert.InRange(MathF.Min(left.Y, right.Y), 0f, 0.13f); // One on the ground.
            var ahead = MathF.Sign(left.Z - right.Z);
            steps += ahead != last ? 1 : 0;
            last = ahead;
        }

        Assert.InRange(steps, 3, 12);
        bike.Controls = new VehicleControls { Drive = 1f };
        world.Run(bike, 4f);
        Assert.Equal(0f, bike.Posture.Walk);
        Assert.Equal(0f, bike.Posture.Step);
    }

    public static TheoryData<string, float, float> Flips
    {
        get
        {
            var data = new TheoryData<string, float, float>();
            foreach (var id in (ReadOnlySpan<string>)["bike_mtb", "moto_road", "moto_cross"])
            {
                foreach (var drive in (ReadOnlySpan<float>)[0f, 1f, -1f])
                {
                    data.Add(id, drive, 1f);
                    data.Add(id, drive, -1f);
                }
            }

            return data;
        }
    }

    /// <summary>Upside down, the bike goes backwards: no reason to put a foot out, nor to lean on it.</summary>
    [Theory]
    [MemberData(nameof(Flips))]
    public void Flip_StaysInItsPlaneWithTheFeetOn(string id, float drive, float way)
    {
        using var world = new TestWorld();
        var bike = Mount(world, id);
        RollAt(world, bike, 10f);
        bike.Teleport(new Vector3(0f, 40f, 0f), Quaternion.Identity);
        bike.Unfreeze();
        bike.Body.SetVelocity(new Vector3(0f, 6f, -10f), Vector3.Zero);
        world.Run(bike, 0.4f);
        bike.Controls = new VehicleControls { Drive = drive, Lift = way };
        bike.Body.SetVelocity(bike.Body.LinearVelocity, new Vector3(0f, 0f, 0.3f)); // Off a ramp taken a little askew.
        var (turned, last) = (0f, 0f);
        for (var i = 0; i < 300; i++)
        {
            world.Run(bike, TestWorld.Step);
            Assert.Equal(0f, bike.FootDown);
            Assert.Equal(0f, bike.Posture.Walk);
            var right = Vector3.Transform(Vector3.UnitX, bike.Body.Rotation);
            Assert.True(right.X > 0.99f, $"{i}: {right}"); // Neither rolls nor turns aside.
            var ahead = Vector3.Transform(-Vector3.UnitZ, bike.Body.Rotation);
            var pitch = MathF.Atan2(ahead.Y, -ahead.Z);
            turned += MathF.IEEERemainder(pitch - last, MathF.Tau);
            last = pitch;
        }

        Assert.True(turned * way > MathF.Tau, $"{turned}");
    }

    [Theory]
    [InlineData("bike_mtb")]
    [InlineData("moto_road")]
    public void RollingBackFast_KeepsTheFeetOnUntilWalkingPace(string id)
    {
        using var world = new TestWorld();
        var bike = Mount(world, id);
        bike.Controls = new VehicleControls { Drive = -1f };
        for (var v = 0.1f; v <= 5f; v += 0.05f)
        {
            bike.Body.SetVelocity(new Vector3(0f, bike.Body.LinearVelocity.Y, v), Vector3.Zero);
            world.Run(bike, TestWorld.Step);
        }

        for (var i = 0; i < 60; i++)
        {
            bike.Body.SetVelocity(new Vector3(0f, bike.Body.LinearVelocity.Y, 5f), Vector3.Zero);
            world.Run(bike, TestWorld.Step);
        }

        Assert.Equal(0f, bike.FootDown);
        Assert.Equal(0f, bike.Posture.Walk);
        for (var v = 5f; v >= 1.2f; v -= 0.05f)
        {
            bike.Body.SetVelocity(new Vector3(0f, bike.Body.LinearVelocity.Y, v), Vector3.Zero);
            world.Run(bike, TestWorld.Step);
        }

        world.Run(bike, 1f);
        Assert.Equal(1f, bike.Posture.Walk); // Slow enough to walk.
    }

    [Fact]
    public void Slide_MountainBikerPutsTheInsideFootOut()
    {
        foreach (var (id, slides) in (ReadOnlySpan<(string, bool)>)[("bike_mtb", true), ("bike_road", false)])
        {
            using var world = new TestWorld();
            var bike = Mount(world, id);
            bike.Controls = new VehicleControls { Drive = 1f };
            world.Run(bike, 12f);
            bike.Controls = new VehicleControls { Steer = 1f, Drift = true, Sprint = true };
            world.Run(bike, 0.9f);
            Assert.True(bike.DriftAmount > 0.5f);
            Assert.Equal(slides, bike.Posture.Slide > 0.5f);
            var toe = bike.Body.Position + Vector3.Transform(Rider(bike).RightLeg.Tip, bike.Body.Rotation);
            Assert.True(toe.Y > 0f, $"{toe.Y}"); // Over the ground, not in it.
            Assert.Equal(slides, Rider(bike).RightLeg.End.X > 0.3f);
        }
    }

    [Fact]
    public void Cranks_AtRest_NeverGoForwardsFasterThanTheWheel()
    {
        var pedals = TestWorld.LoadCycle("bike_road").Cycle!.Pedals!;
        foreach (var wheel in (ReadOnlySpan<float>)[0f, 1f, 4f, 20f])
        {
            for (var target = 0f; target < MathF.Tau; target += 0.3f)
            {
                var s = default(PedalState);
                for (var i = 0; i < 360; i++)
                {
                    var before = s.Angle;
                    PedalDrive.Rest(ref s, pedals, target, 14f, wheel, TestWorld.Step);
                    Assert.True(s.Angle - before <= (wheel / pedals.Gears[0] * TestWorld.Step) + 1e-4f);
                }

                Assert.InRange(MathF.IEEERemainder(s.Angle - target, MathF.Tau), -0.06f, 0.06f);
            }
        }
    }

    [Theory]
    [MemberData(nameof(Motorcycles))]
    public void Motorcycle_TrailsItsFootThenPutsItOnThePeg(string id)
    {
        using var world = new TestWorld();
        var bike = Mount(world, id);
        bike.ToggleEngine();
        world.Run(bike, bike.IgnitionDuration + 1f);
        bike.Controls = new VehicleControls { Drive = 1f };
        var furthest = 0f;
        for (var i = 0; i < 240; i++)
        {
            world.Run(bike, TestWorld.Step);
            furthest = MathF.Max(furthest, bike.Posture.Stride);
        }

        Assert.InRange(furthest, 0.3f, 0.45f);
        Assert.Equal(0f, bike.FootDown);
        Assert.Equal(0f, bike.Posture.Stride);
    }

    /// <summary>Gently: a jump in speed is a blow.</summary>
    private static void RollAt(TestWorld world, Vehicle bike, float speed)
    {
        for (var v = 0.1f; v <= speed; v += 0.1f)
        {
            bike.Body.SetVelocity(new Vector3(0f, bike.Body.LinearVelocity.Y, -v), Vector3.Zero);
            world.Run(bike, TestWorld.Step);
        }
    }

    /// <summary>m the left ankle is closer to its hip than the right one.</summary>
    private static float LeftMoreBent(Vehicle bike)
    {
        var rider = Rider(bike);
        return Vector3.Distance(rider.RightLeg.Root, rider.RightLeg.End) - Vector3.Distance(rider.LeftLeg.Root, rider.LeftLeg.End);
    }

    private static DriverPose Rider(Vehicle bike)
    {
        Span<WheelPose> wheels = stackalloc WheelPose[4];
        bike.Interpolate(1f, out _, out _, wheels);
        return new CyclePose(bike.Definition, wheels[0], wheels[2], bike.InterpolateCranks(1f), bike.Posture).Rider();
    }

    private static Vehicle Mount(TestWorld world, string id)
    {
        var bike = world.Spawn(TestWorld.LoadCycle(id));
        world.Run(bike, 1f);
        bike.Unfreeze();
        world.Run(bike, 1.5f);
        return bike;
    }
}

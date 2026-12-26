using System.Numerics;
using Slowtrip.Vehicles.Definitions;
using Slowtrip.Vehicles.Display;
using Slowtrip.Vehicles.Parking;
using Slowtrip.Vehicles.Simulation;
using Xunit;

namespace Slowtrip.Vehicles.Tests;

public class CycleTests
{
    private const float Rad = MathF.PI / 180f;

    /// <summary>Every bicycle shipped.</summary>
    public static TheoryData<string> Cycles => ["bike_road", "bike_mtb"];

    [Theory]
    [MemberData(nameof(Cycles))]
    public void Parked_LeansOnItsStandAndSleeps(string id)
    {
        using var world = new TestWorld();
        var bike = world.Spawn(TestWorld.LoadCycle(id));
        world.Run(bike, 4f);

        Assert.InRange(Lean(bike), -9f, -5f); // To the left, where the stand is.
        Assert.InRange(bike.Body.Position.Y, -0.02f, 0.02f);
        Assert.True(bike.AtRest);
        var load = 0f;
        foreach (var w in bike.Wheels)
        {
            load += w.Load;
        }

        var weight = bike.Definition.RunningMass * 9.81f;
        Assert.Equal(weight, load, tolerance: weight * 0.05f);
    }

    [Theory]
    [MemberData(nameof(Cycles))]
    public void Tires_DeflateAndInflateWithinTheirOwnRange_ParkedOrRidden(string id)
    {
        using var world = new TestWorld();
        var bike = world.Spawn(TestWorld.LoadCycle(id));
        var range = bike.Definition.Tire.Pressure;
        world.Run(bike, 4f);
        Assert.Equal(range.Road, bike.TirePressure);
        Assert.Equal(range.Road, bike.TirePressureTarget);
        var squash = bike.Wheels[0].TireDeflection;

        bike.TirePressureTarget = 0f;
        world.Run(bike, 8f);
        Assert.Equal(range.Min, bike.TirePressure);
        Assert.InRange(bike.Wheels[0].TireDeflection, squash * 1.2f, bike.Layout[0].RimDeflection * 0.9f); // Softer, off the rim.
        Assert.InRange(Lean(bike), -10f, -5f);
        Assert.True(bike.AtRest);

        bike.TirePressureTarget = 99f;
        world.Run(bike, 12f);
        Assert.Equal(range.Max, bike.TirePressure);
        Assert.True(bike.Wheels[0].TireDeflection < squash);
        Assert.True(bike.AtRest);
    }

    [Theory]
    [MemberData(nameof(Cycles))]
    public void SoftTires_RollSlowerOnTheRoad_AndStayUpright(string id)
    {
        var speeds = new float[2];
        for (var soft = 0; soft < 2; soft++)
        {
            using var world = new TestWorld();
            var bike = Mount(world, id);
            bike.Controls = new VehicleControls { Drive = 1f };
            world.Run(bike, 5f);
            bike.TirePressureTarget = soft == 1 ? 0f : bike.TirePressureTarget;
            world.Run(bike, 30f);
            speeds[soft] = bike.ForwardSpeed;
            Assert.False(bike.Fallen);
            Assert.InRange(Lean(bike), -1f, 1f);
        }

        Assert.InRange(speeds[1] / speeds[0], 0.5f, 0.97f);
    }

    [Theory]
    [InlineData("bike_road", 38f, 46f)]
    [InlineData("bike_mtb", 30f, 40f)]
    public void Pedalling_ReachesACruisingSpeedInAHighGear(string id, float least, float most)
    {
        using var world = new TestWorld();
        var bike = Mount(world, id);
        bike.Controls = new VehicleControls { Drive = 1f };
        world.Run(bike, 40f);

        Assert.InRange(bike.ForwardSpeed * 3.6f, least, most);
        Assert.InRange(bike.Cadence, PedalDrive.ShiftDownRpm, 110f);
        Assert.True(bike.CycleGear >= bike.Definition.Cycle!.Pedals!.Gears.Length - 3);
        Assert.InRange(Lean(bike), -1f, 1f);
        Assert.InRange(bike.Body.Position.X, -1f, 1f);

        var cruising = bike.ForwardSpeed;
        bike.Controls = new VehicleControls { Drive = 1f, Sprint = true };
        world.Run(bike, 10f);
        Assert.True(bike.ForwardSpeed > cruising * 1.15f);
    }

    [Theory]
    [MemberData(nameof(Cycles))]
    public void Turning_LeansIntoTheTurnAndHoldsIt(string id)
    {
        using var world = new TestWorld();
        var bike = Mount(world, id);
        bike.Controls = new VehicleControls { Drive = 1f };
        world.Run(bike, 15f);
        foreach (var side in (ReadOnlySpan<float>)[1f, -1f])
        {
            bike.Controls = new VehicleControls { Drive = 1f, Steer = side };
            world.Run(bike, 2f);
            for (var i = 0; i < 240; i++)
            {
                world.Run(bike, TestWorld.Step);
                Assert.InRange(Lean(bike) * side, 15f, 27f);
                Assert.True(bike.Body.AngularVelocity.Y * side < -0.4f); // Right is clockwise from above.
                Assert.InRange(bike.Body.LinearVelocity.Y, -0.1f, 0.1f); // No bouncing.
            }
        }
    }

    [Theory]
    [MemberData(nameof(Cycles))]
    public void BrakingHard_StopsWithoutGoingOverTheBar(string id)
    {
        using var world = new TestWorld();
        var bike = Mount(world, id);
        bike.Controls = new VehicleControls { Drive = 1f, Sprint = true };
        world.Run(bike, 20f);
        var speed = bike.ForwardSpeed;
        var from = TestWorld.Progress(bike);
        bike.Controls = new VehicleControls { Drive = -1f };
        var time = 0f;
        while (bike.ForwardSpeed > 0.5f && time < 6f)
        {
            world.Run(bike, TestWorld.Step);
            time += TestWorld.Step;
            bike.Attitude(out var pitch, out _);
            Assert.InRange(pitch / Rad, -12f, 5f);
        }

        Assert.InRange(TestWorld.Progress(bike) - from, speed * speed / (2f * 9f), speed * speed / (2f * 4.5f)); // 4.5 to 9 m/s².
        bike.Controls = default;
        world.Run(bike, 3f);
        Assert.InRange(bike.Body.LinearVelocity.Length(), 0f, 0.02f);
        Assert.Equal(1f, bike.FootDown);
    }

    [Theory]
    [MemberData(nameof(Cycles))]
    public void Backwards_IsWalkedNotRidden(string id)
    {
        using var world = new TestWorld();
        var bike = Mount(world, id);
        bike.Controls = new VehicleControls { Drive = -1f };
        world.Run(bike, 5f);
        Assert.InRange(bike.ForwardSpeed, -1.9f, -1.3f);
    }

    [Theory]
    [MemberData(nameof(Cycles))]
    public void Slope_HoldsParkedAndIsClimbed(string id)
    {
        using var world = new TestWorld(slopeDegrees: 8f);
        var bike = world.Spawn(TestWorld.LoadCycle(id));
        world.Run(bike, 5f);
        Assert.InRange(TestWorld.Progress(bike), -0.1f, 0.1f);

        bike.Unfreeze();
        bike.Controls = new VehicleControls { Drive = 1f };
        world.Run(bike, 15f);
        Assert.True(bike.ForwardSpeed > 1.5f);
        Assert.True(TestWorld.Progress(bike) > 15f);
        Assert.InRange(Lean(bike), -3f, 3f);
    }

    /// <summary>At any speed: swept with its wheels, the thin body once took a kerb for a wall from 7 m/s on.</summary>
    [Theory]
    [InlineData("bike_mtb", 0.05f, 0f, 11f)]
    [InlineData("bike_mtb", 0.1f, 35f, 8f)]
    [InlineData("bike_mtb", 0.17f, 0f, 2f)]
    [InlineData("bike_mtb", 0.17f, 0f, 11f)]
    [InlineData("bike_mtb", 0.17f, 35f, 8f)]
    [InlineData("bike_road", 0.05f, 0f, 11f)]
    [InlineData("bike_road", 0.1f, 0f, 4f)]
    [InlineData("bike_road", 0.1f, 65f, 8f)]
    [InlineData("bike_road", 0.17f, 0f, 6f)]
    public void Kerb_IsRiddenOverInLine(string id, float height, float angle, float speed)
    {
        using var world = new TestWorld();
        var bike = Mount(world, id);
        var turn = Quaternion.CreateFromAxisAngle(Vector3.UnitY, angle * Rad);
        AddBox(world, new Vector3(0f, height * 0.5f, -10f) + Vector3.Transform(new Vector3(0f, 0f, -4f), turn), new Vector3(30f, height * 0.5f, 4f), turn);
        RollAt(world, bike, speed);
        for (var i = 0; i < 6 * 120; i++)
        {
            world.Run(bike, TestWorld.Step);
            Assert.InRange(Lean(bike), -10f, 10f);
            Assert.InRange(Heading(bike), -10f, 10f);
            Assert.InRange(bike.Body.Position.Y, -0.1f, height + 0.35f);
        }

        Assert.False(bike.Fallen);
        Assert.True(TestWorld.Progress(bike) > 14f);
    }

    [Fact]
    public void Stairs_MountainBikeClimbsSmallOnes()
    {
        const float Rise = 0.15f;
        using var world = new TestWorld();
        var bike = Mount(world, "bike_mtb");
        for (var i = 1; i <= 6; i++)
        {
            AddBox(world, new Vector3(0f, i * Rise * 0.5f, -15f - (0.3f * i)), new Vector3(3f, i * Rise * 0.5f, 5f), Quaternion.Identity);
        }

        RollAt(world, bike, 4f);
        var highest = 0f;
        for (var i = 0; i < 5 * 120; i++)
        {
            world.Run(bike, TestWorld.Step);
            highest = MathF.Max(highest, bike.Body.Position.Y);
            Assert.False(bike.Fallen);
        }

        Assert.True(highest > 6 * Rise * 0.95f, $"{highest} m");
    }

    [Theory]
    [MemberData(nameof(Cycles))]
    public void Wall_AtSpeed_ThrowsTheRiderAndTheBikeLiesDownQuietly(string id)
    {
        using var world = new TestWorld();
        var bike = Mount(world, id);
        AddBox(world, new Vector3(0f, 1f, -12f), new Vector3(5f, 1f, 1f), Quaternion.Identity);
        RollAt(world, bike, 9f);
        for (var i = 0; i < 6 * 120; i++)
        {
            world.Run(bike, TestWorld.Step);
            if (bike.Fallen)
            {
                Assert.InRange(bike.Body.Position.Y, -0.5f, 1.5f);
            }
        }

        Assert.True(bike.RiderFell);
        Assert.True(bike.Frozen);
        Assert.InRange(MathF.Abs(Lean(bike)), 55f, 100f);
        Assert.False(bike.Body.IsActive);
    }

    /// <summary>The wheels are cast downwards: a wall is met by the bike's own boxes.</summary>
    [Theory]
    [InlineData("bike_road", 0f)]
    [InlineData("bike_road", 20f)]
    [InlineData("bike_road", 45f)]
    [InlineData("bike_mtb", 0f)]
    [InlineData("bike_mtb", 20f)]
    [InlineData("bike_mtb", 45f)]
    public void Wall_StopsTheFrontWheelAndTheBar(string id, float angle)
    {
        using var world = new TestWorld();
        var bike = Mount(world, id);
        var turn = Quaternion.CreateFromAxisAngle(Vector3.UnitY, angle * Rad);
        var inwards = Vector3.Transform(-Vector3.UnitZ, turn);
        var face = new Vector3(0f, 0f, -6f);
        AddBox(world, face + inwards + Vector3.UnitY, new Vector3(20f, 1f, 1f), turn);
        bike.Controls = new VehicleControls { Drive = 1f };
        var axle = bike.Definition.Axles[0];
        for (var i = 0; i < 5 * 120; i++)
        {
            world.Run(bike, TestWorld.Step);
            var tip = new Vector3(0f, axle.Wheel.Radius, -axle.Forward - axle.Wheel.Radius);
            Assert.InRange(Vector3.Dot(bike.Body.Position + Vector3.Transform(tip, bike.Body.Rotation) - face, inwards), -20f, 0.06f);
            foreach (var side in (ReadOnlySpan<float>)[-1f, 1f])
            {
                var grip = bike.Definition.Cycle!.Handlebar.Grip(side);
                Assert.InRange(Vector3.Dot(bike.Body.Position + Vector3.Transform(grip, bike.Body.Rotation) - face, inwards), -20f, 0.07f);
            }
        }
    }

    [Theory]
    [InlineData("bike_road", 0f)]
    [InlineData("bike_road", 25f)]
    [InlineData("bike_mtb", 0f)]
    [InlineData("bike_mtb", -25f)]
    [InlineData("bike_mtb", 45f)]
    public void Landing_OnTheWheels_IsRiddenOut(string id, float pitch)
    {
        using var world = new TestWorld();
        var bike = Mount(world, id);
        bike.Controls = new VehicleControls { Drive = 1f };
        world.Run(bike, 5f);
        var velocity = bike.Body.LinearVelocity;
        bike.Teleport(bike.Body.Position + new Vector3(0f, 3f, 0f), Quaternion.CreateFromAxisAngle(Vector3.UnitX, pitch * Rad));
        bike.Body.SetVelocity(velocity, Vector3.Zero);
        world.Run(bike, 4f);
        Assert.False(bike.Fallen);
        Assert.True(bike.ForwardSpeed > 4f);
    }

    /// <summary>However high the jump: what counts is to come down about on the wheels.</summary>
    [Theory]
    [InlineData("bike_road", 8f, 12f, 0f, 0f)]
    [InlineData("bike_road", 20f, 25f, 15f, 0f)]
    [InlineData("bike_road", 45f, 30f, -20f, 0f)]
    [InlineData("bike_road", 12f, 15f, 0f, 25f)]
    [InlineData("bike_road", 12f, 15f, 30f, -20f)]
    [InlineData("bike_mtb", 8f, 12f, 0f, 0f)]
    [InlineData("bike_mtb", 20f, 25f, 15f, 0f)]
    [InlineData("bike_mtb", 45f, 30f, -20f, 0f)]
    [InlineData("bike_mtb", 12f, 15f, 0f, 25f)]
    [InlineData("bike_mtb", 12f, 15f, 30f, -20f)]
    [InlineData("moto_road", 8f, 12f, 0f, 0f)]
    [InlineData("moto_road", 20f, 25f, 15f, 0f)]
    [InlineData("moto_road", 45f, 30f, -20f, 0f)]
    [InlineData("moto_road", 12f, 15f, 0f, 25f)]
    [InlineData("moto_road", 12f, 15f, 30f, -20f)]
    [InlineData("moto_cross", 8f, 12f, 0f, 0f)]
    [InlineData("moto_cross", 20f, 25f, 15f, 0f)]
    [InlineData("moto_cross", 45f, 30f, -20f, 0f)]
    [InlineData("moto_cross", 12f, 15f, 0f, 25f)]
    [InlineData("moto_cross", 12f, 15f, 30f, -20f)]
    public void Landing_FromAnyHeight_IsRiddenOut(string id, float height, float speed, float pitch, float lean)
    {
        using var world = new TestWorld();
        var bike = Mount(world, id);
        if (bike.Definition.HasEngine)
        {
            bike.ToggleEngine();
        }

        RollAt(world, bike, 10f);
        bike.Teleport(new Vector3(0f, height, 0f), Quaternion.CreateFromAxisAngle(Vector3.UnitX, pitch * Rad) * Quaternion.CreateFromAxisAngle(Vector3.UnitZ, lean * Rad));
        bike.Body.SetVelocity(new Vector3(0f, 0f, -speed), Vector3.Zero);
        bike.Controls = new VehicleControls { Drive = 1f };
        world.Run(bike, MathF.Sqrt(2f * height / 9.81f) + 3f);
        Assert.False(bike.Fallen);
        Assert.InRange(bike.Body.Position.Y, -0.1f, 0.1f);
        Assert.InRange(Lean(bike), -3f, 3f);
        Assert.True(bike.ForwardSpeed > speed * 0.5f);
    }

    /// <summary>Up a steep ramp and off its end, as fast as each goes.</summary>
    [Theory]
    [InlineData("bike_road", 12f, 25f)]
    [InlineData("bike_mtb", 14f, 25f)]
    [InlineData("moto_road", 40f, 15f)]
    [InlineData("moto_road", 25f, 30f)]
    [InlineData("moto_cross", 35f, 25f)]
    [InlineData("moto_cross", 20f, 40f)]
    public void Ramp_IsJumpedAndLanded(string id, float speed, float slope)
    {
        using var world = new TestWorld();
        var bike = Mount(world, id);
        if (bike.Definition.HasEngine)
        {
            bike.ToggleEngine();
        }

        const float Length = 12f;
        var foot = -((speed * speed / 24f) + 15f);
        var turn = Quaternion.CreateFromAxisAngle(Vector3.UnitX, slope * Rad);
        AddBox(world, new Vector3(0f, 0f, foot) + Vector3.Transform(new Vector3(0f, -3f, -Length * 0.5f), turn), new Vector3(20f, 3f, Length * 0.5f), turn);
        RollAt(world, bike, speed);
        var highest = 0f;
        for (var i = 0; i < 12 * 120; i++)
        {
            world.Run(bike, TestWorld.Step);
            highest = MathF.Max(highest, bike.Body.Position.Y);
            Assert.False(bike.Fallen, $"at {bike.Body.Position}, {bike.ThrownVelocity}, up {Vector3.Transform(Vector3.UnitY, bike.Body.Rotation)}");
        }

        Assert.True(highest > Length * MathF.Sin(slope * Rad), $"{highest} m");
        Assert.InRange(bike.Body.Position.Y, -0.1f, 0.1f);
    }

    /// <summary>The higher, the more it comes back up, once, and the deeper the legs bend. A small one does not.</summary>
    [Theory]
    [MemberData(nameof(Cycles))]
    [InlineData("moto_road")]
    [InlineData("moto_cross")]
    public void Landing_FromHigh_BouncesOnce(string id)
    {
        var (small, _) = Land(0.25f);
        var (medium, bent) = Land(4f);
        var (high, deep) = Land(15f);
        Assert.True(small < 0.12f, $"{small}");
        Assert.InRange(medium, small + 0.05f, 0.6f);
        Assert.InRange(high, medium + 0.1f, 1f);
        Assert.True(bent < -0.3f && deep < -0.95f);

        (float Back, float Bent) Land(float height)
        {
            using var world = new TestWorld();
            var bike = Mount(world, id);
            RollAt(world, bike, 8f);
            bike.Teleport(new Vector3(0f, height, 0f), Quaternion.Identity);
            bike.Body.SetVelocity(new Vector3(0f, 0f, -8f), Vector3.Zero);
            while (!bike.Wheels[0].InContact)
            {
                world.Run(bike, TestWorld.Step);
            }

            var (lowest, back, bent) = (0f, 0f, 0f);
            for (var i = 0; i < 180; i++)
            {
                world.Run(bike, TestWorld.Step);
                lowest = MathF.Min(lowest, bike.Body.Position.Y);
                back = i > 10 ? MathF.Max(back, bike.Body.Position.Y) : 0f;
                bent = MathF.Min(bent, bike.Posture.Hop);
            }

            world.Run(bike, 2f);
            Assert.False(bike.Fallen);
            Assert.InRange(bike.Body.Position.Y, -0.05f, 0.05f);
            Assert.Equal(0f, bike.Posture.Hop);
            return (back, bent);
        }
    }

    /// <summary>Upside down is no landing.</summary>
    [Theory]
    [InlineData("bike_mtb")]
    [InlineData("moto_cross")]
    public void Landing_OnTheHead_Throws(string id)
    {
        using var world = new TestWorld();
        var bike = Mount(world, id);
        bike.Teleport(new Vector3(0f, 4f, 0f), Quaternion.CreateFromAxisAngle(Vector3.UnitZ, 170f * Rad));
        world.Run(bike, 3f);
        Assert.True(bike.RiderFell);
    }

    [Theory]
    [InlineData("bike_road", 0.09f, 0.17f)]
    [InlineData("bike_mtb", 0.36f, 0.48f)]
    public void Hop_OnePressOneHopOfItsHeight(string id, float least, float most)
    {
        using var world = new TestWorld();
        var bike = Mount(world, id);
        bike.Controls = new VehicleControls { Drive = 1f };
        world.Run(bike, 4f);
        bike.Controls = new VehicleControls { Drive = 1f, Jump = true }; // Held: still one.
        var (highest, crouched, stretched) = (0f, 0f, 0f);
        for (var i = 0; i < 120; i++)
        {
            world.Run(bike, TestWorld.Step);
            highest = MathF.Max(highest, bike.Body.Position.Y);
            crouched = MathF.Min(crouched, bike.Posture.Hop);
            stretched = MathF.Max(stretched, bike.Posture.Hop);
        }

        Assert.InRange(highest, least, most);
        Assert.True(crouched < -0.8f && stretched > 0.2f);
        world.Run(bike, 1f);
        Assert.False(bike.Hopping);
        Assert.False(bike.Fallen);
        Assert.InRange(bike.Body.Position.Y, -0.02f, 0.02f);
    }

    [Theory]
    [InlineData("bike_road")]
    [InlineData("bike_mtb")]
    public void HopLanding_IsTakenInOnceThenTheRiderSitsBackDown(string id)
    {
        using var world = new TestWorld();
        var bike = Mount(world, id);
        bike.Controls = new VehicleControls { Drive = 1f };
        world.Run(bike, 4f);
        var seated = Neck();
        bike.Controls = new VehicleControls { Drive = 1f, Jump = true };
        world.Run(bike, 0.3f);
        while (!bike.Wheels[0].InContact && !bike.Wheels[1].InContact)
        {
            world.Run(bike, TestWorld.Step);
        }

        world.Run(bike, 0.12f);
        var bent = Neck();
        Assert.True(bent < seated - 0.05f);
        var (highest, fastest) = (0f, 0f);
        for (var (i, last) = (0, bent); i < 240; i++)
        {
            world.Run(bike, TestWorld.Step);
            highest = MathF.Max(highest, Neck());
            fastest = MathF.Max(fastest, (Neck() - last) / TestWorld.Step);
            last = Neck();
        }

        Assert.True(highest < seated + 0.03f, $"{highest} {seated}"); // Up to where they sit, no higher: no second hop.
        Assert.True(fastest < 1.3f, $"{fastest}");

        float Neck()
        {
            CyclePose.Trunk(bike.Definition, bike.Posture, 0f, out _, out var neck, out _);
            return neck.Y + bike.Body.Position.Y;
        }
    }

    [Fact]
    public void Posture_WithoutExtensions_BendsALittleWithTheSpeed()
    {
        using var world = new TestWorld();
        var bike = Mount(world, "bike_mtb");
        bike.Controls = new VehicleControls { Drive = 1f };
        world.Run(bike, 2f);
        Assert.Equal(0f, bike.Posture.Fast);
        world.Run(bike, 38f);
        Assert.InRange(bike.Posture.Fast, 0.75f, 1f);
        Assert.InRange(Lean(bike.Posture) - Lean(default), 8f, 14f);
        bike.Controls = new VehicleControls { Drive = -1f };
        world.Run(bike, 0.8f);
        Assert.Equal(0f, bike.Posture.Fast); // Up to brake.

        float Lean(RiderPosture posture)
        {
            CyclePose.Trunk(bike.Definition, posture, 0f, out var hip, out var neck, out _);
            return MathF.Atan2(hip.Z - neck.Z, neck.Y - hip.Y) * (180f / MathF.PI);
        }
    }

    [Fact]
    public void Rider_LiesWithTheForearmsOnTheExtensions()
    {
        var d = TestWorld.LoadCycle("bike_road");
        var front = new WheelPose { Center = new Vector3(0f, d.Axles[0].Wheel.Radius, -d.Axles[0].Forward) };
        var rear = new WheelPose { Center = new Vector3(0f, d.Axles[1].Wheel.Radius, -d.Axles[1].Forward) };
        var pose = new CyclePose(d, front, rear, 0f, new RiderPosture(0f, 0f, 0f, 1f, 0f, 0f, 0f));
        var arm = pose.Rider().RightArm;
        var height = d.Cycle!.Handlebar.AeroHeight + HandlebarDefinition.ForearmRise;
        Assert.Equal(height, arm.Joint.Y, 0.01f);
        Assert.Equal(height, arm.Tip.Y, 0.01f);
        Assert.Equal(SeatedBody.UpperArm, Vector3.Distance(arm.Root, arm.Joint), 0.01f);
        var trunk = pose.Rider().TorsoTop;
        Assert.InRange(Vector3.Distance(arm.Root, trunk), 0.15f, 0.3f); // Still its own shoulder.
    }

    [Fact]
    public void Posture_FollowsWhatTheRiderDoes()
    {
        using var world = new TestWorld();
        var bike = Mount(world, "bike_road");
        Assert.Equal(1f, bike.Posture.FootDown);
        bike.Controls = new VehicleControls { Drive = 1f };
        world.Run(bike, 25f);
        Assert.Equal(new RiderPosture(0f, 0f, 0f, 1f, 0f, 0f, 0f), bike.Posture); // Fast: on the extensions.

        bike.Controls = new VehicleControls { Drive = 1f, Sprint = true, Drift = true };
        world.Run(bike, 1f);
        Assert.True(bike.Sprinting);
        Assert.Equal(new RiderPosture(0f, 1f, 1f, 0f, 0f, 0f, 0f), bike.Posture); // On the pedals, hands on the drops.

        using var hill = new TestWorld(slopeDegrees: 9f);
        var climbing = Mount(hill, "bike_road");
        climbing.Controls = new VehicleControls { Drive = 1f };
        hill.Run(climbing, 4f);
        Assert.Equal(new RiderPosture(0f, 1f, 0f, 0f, 0f, 0f, 0f), climbing.Posture); // On the pedals, hands on the hoods.
    }

    [Theory]
    [MemberData(nameof(Cycles))]
    public void Drift_SlidesTheTailThenRidesOn(string id)
    {
        using var world = new TestWorld();
        var bike = Mount(world, id);
        bike.Controls = new VehicleControls { Drive = 1f };
        world.Run(bike, 15f);
        bike.Controls = new VehicleControls { Steer = 1f, Drift = true, Sprint = true };
        world.Run(bike, 1.2f);
        Assert.InRange(MathF.Abs(bike.SlideAngle) / Rad, 10f, 35f);
        Assert.False(bike.Sprinting);

        bike.Controls = new VehicleControls { Drive = 1f };
        world.Run(bike, 3f);
        Assert.False(bike.Fallen);
        Assert.InRange(MathF.Abs(bike.SlideAngle) / Rad, 0f, 2f);
        Assert.InRange(Lean(bike), -3f, 3f);
    }

    [Theory]
    [InlineData("bike_road", 1f)]
    [InlineData("bike_road", -1f)]
    [InlineData("bike_mtb", 1f)]
    [InlineData("bike_mtb", -1f)]
    public void Lift_ComesBackDownWhenLetGoInTimeElseGoesOver(string id, float way)
    {
        foreach (var held in (ReadOnlySpan<float>)[0.35f, 3f])
        {
            using var world = new TestWorld();
            var bike = Mount(world, id);
            bike.Controls = new VehicleControls { Drive = 1f };
            world.Run(bike, 6f);
            bike.Controls = new VehicleControls { Drive = 1f, Lift = way };
            var most = 0f;
            for (var t = 0f; t < 5f; t += TestWorld.Step)
            {
                if (t > held)
                {
                    bike.Controls = new VehicleControls { Drive = 1f };
                }

                world.Run(bike, TestWorld.Step);
                bike.Attitude(out var pitch, out _);
                most = MathF.Max(most, pitch * way / Rad);
            }

            Assert.True(most > 15f, $"{most}°");
            Assert.Equal(held > 1f, bike.Fallen);
            Assert.Equal(held > 1f, bike.RiderFell);
        }
    }

    [Fact]
    public void Lift_StandingStill_DoesNothing()
    {
        using var world = new TestWorld();
        var bike = Mount(world, "bike_mtb");
        bike.Controls = new VehicleControls { Lift = 1f };
        world.Run(bike, 2f);
        bike.Attitude(out var pitch, out _);
        Assert.InRange(pitch / Rad, -2f, 2f);
    }

    [Fact]
    public void Posture_IsKeptInATurn()
    {
        using var world = new TestWorld();
        var bike = Mount(world, "bike_road");
        bike.Controls = new VehicleControls { Drive = 1f };
        world.Run(bike, 25f);
        bike.Controls = new VehicleControls { Drive = 1f, Steer = 1f };
        world.Run(bike, 1.5f);
        Assert.Equal(1f, bike.Posture.Aero);
        bike.Controls = new VehicleControls { Drive = 1f, Steer = 1f, Sprint = true, Drift = true };
        world.Run(bike, 1.5f);
        Assert.True(bike.Sprinting);
        Assert.Equal(1f, bike.Posture.Standing);
        Assert.Equal(0f, bike.DriftAmount);
    }

    [Theory]
    [InlineData("bike_road", 3.2f)]
    [InlineData("bike_mtb", 3.6f)]
    public void SettingOff_IsLively(string id, float most)
    {
        using var world = new TestWorld();
        var bike = Mount(world, id);
        bike.Controls = new VehicleControls { Drive = 1f, Sprint = true };
        var time = 0f;
        while (bike.ForwardSpeed < 25f / 3.6f && time < 20f)
        {
            world.Run(bike, TestWorld.Step);
            time += TestWorld.Step;
        }

        Assert.InRange(time, 1f, most);
    }

    [Theory]
    [MemberData(nameof(Cycles))]
    public void KnockedOver_StaysDownUntilSomeoneRidesIt(string id)
    {
        using var world = new TestWorld();
        var bike = world.Spawn(TestWorld.LoadCycle(id));
        bike.Teleport(new Vector3(0f, 0.3f, 0f), Quaternion.CreateFromAxisAngle(Vector3.UnitZ, -80f * Rad));
        world.Run(bike, 5f);
        Assert.InRange(MathF.Abs(Lean(bike)), 55f, 100f);
        Assert.False(bike.Body.IsActive);

        bike.Unfreeze();
        for (var i = 0; i < 3 * 120; i++)
        {
            world.Run(bike, TestWorld.Step);
            Assert.InRange(bike.Body.Position.Y, -0.1f, 0.4f); // Picked up, not thrown up.
        }

        Assert.InRange(Lean(bike), -10f, 5f);
        Assert.InRange(bike.Body.Position.Y, -0.05f, 0.05f);
    }

    [Theory]
    [InlineData("bike_road", 95f)]
    [InlineData("bike_road", 110f)]
    [InlineData("bike_mtb", -110f)]
    [InlineData("bike_mtb", -140f)]
    public void ThrownDownWhileRiding_LosesItsRiderUntilStoodUp(string id, float lean)
    {
        using var world = new TestWorld();
        var bike = Mount(world, id);
        bike.Teleport(new Vector3(0f, 0.6f, 0f), Quaternion.CreateFromAxisAngle(Vector3.UnitZ, -lean * Rad));
        bike.Body.SetVelocity(new Vector3(1f, 0f, -6f), new Vector3(0f, 1f, 2f));
        var highest = 0f;
        for (var i = 0; i < 8 * 120; i++)
        {
            world.Run(bike, TestWorld.Step);
            highest = MathF.Max(highest, bike.Body.CenterOfMass.Y);
        }

        Assert.InRange(highest, 0f, 2f);
        Assert.True(bike.RiderFell);
        Assert.InRange(MathF.Abs(Lean(bike)), 55f, 100f);
        bike.Unfreeze();
        world.Run(bike, 2f);
        Assert.False(bike.RiderFell);
        Assert.InRange(Lean(bike), -10f, 5f);
        Assert.InRange(bike.Body.Position.Y, -0.05f, 0.05f);
    }

    [Theory]
    [MemberData(nameof(Cycles))]
    public void Riding_AllocatesNothing(string id)
    {
        using var world = new TestWorld();
        var bike = Mount(world, id);
        bike.Controls = new VehicleControls { Drive = 1f, Steer = 0.3f };
        world.Run(bike, 3f);
        Allocations.AssertNone(() => world.Run(bike, 1f));
    }

    [Fact]
    public void Cycle_HasNothingOfAMotorVehicle()
    {
        using var world = new TestWorld();
        var bike = Mount(world, "bike_road");
        bike.ToggleIgnition();
        bike.ToggleEngine();
        world.Run(bike, 1f);
        Assert.False(bike.EngineRunning);
        Assert.False(bike.Cranking);
        Assert.False(bike.EngineBroken);
        Assert.Equal(0f, bike.DamageLevel);
        Assert.Equal(VehicleCategory.Cycle, bike.Definition.Category);
        Assert.Equal(2, bike.WheelColliders.Length);
        Assert.Equal(0, bike.UnderbodyColliders.Length);
    }

    [Theory]
    [InlineData("\"track\": 0, \"driven\": true", "\"track\": 0.4, \"driven\": true")]
    [InlineData("\"power\": 400", "\"power\": 0")]
    [InlineData("[1.13, 1.3", "[1.4, 1.3")]
    public void Parse_BrokenCycle_Throws(string from, string to)
    {
        var json = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Cycles", "bike_road.json"));
        Assert.Contains(from, json, StringComparison.Ordinal);
        Assert.Throws<InvalidDataException>(() => VehicleDefinitionLoader.Parse(System.Text.Encoding.UTF8.GetBytes(json.Replace(from, to, StringComparison.Ordinal))));
    }

    [Fact]
    public void Fleet_CyclesAreDrivenAfterTheVehiclesFromTheirOwnRow()
    {
        using var world = new TestWorld();
        Vector2[] slots = [new(2f, 5f), new(2f, 5f)];
        VehicleDefinition[] cars = [TestWorld.Load("suv_compact")];
        VehicleDefinition[] bikes = [TestWorld.LoadCycle("bike_road"), TestWorld.LoadCycle("bike_mtb")];
        VehicleDefinition[] trailers = [TestWorld.LoadTrailer("trailer_utility")];
        var fleet = new VehicleFleet(
            world.World,
            cars,
            ParkingLayout.Create(slots.AsSpan(0, 1), new Vector2(0f, 30f), 0.5f),
            (_, _) => 0f,
            trailers,
            ParkingLayout.Create(slots.AsSpan(0, 1), new Vector2(0f, 15f), 0.5f),
            bikes,
            ParkingLayout.Create(slots, Vector2.Zero, 0.5f));

        Assert.Equal(3, fleet.Vehicles.Length);
        Assert.Equal(2, fleet.Cycles.Length);
        Assert.Equal(1, fleet.Trailers.Length);
        Assert.True(fleet.Trailers[0].IsTrailer);
        Assert.InRange(fleet.Cycles[0].Body.Position.Z, -1f, 1f);
        fleet.Select(fleet.IndexOf("bike_mtb"));
        fleet.Enter();
        Assert.True(fleet.Active.IsCycle);
        Assert.False(fleet.Active.HandbrakeEngaged); // Ready to go.
        fleet.Active.Controls = new VehicleControls { Drive = 1f };
        var from = fleet.Active.Body.Position.Z;
        for (var i = 0; i < 360; i++)
        {
            fleet.Tick(TestWorld.Step);
        }

        Assert.True(fleet.Active.Body.Position.Z > from + 3f); // Parked facing +Z.
        fleet.Reset(0);
        Assert.InRange(fleet.Cycles[1].Body.Position.Z, -1f, 1f);
    }

    [Theory]
    [MemberData(nameof(Cycles))]
    public void Rider_HoldsTheBarAndThePedals(string id)
    {
        var d = TestWorld.LoadCycle(id);
        for (var i = 0; i < 16; i++)
        {
            var front = new WheelPose { Center = new Vector3(0f, d.Axles[0].Wheel.Radius, -d.Axles[0].Forward), Steer = MathF.Sin(i) * 30f * Rad };
            var rear = new WheelPose { Center = new Vector3(0f, d.Axles[1].Wheel.Radius, -d.Axles[1].Forward) };
            var pose = new CyclePose(d, front, rear, MathF.Tau * i / 16f);
            var rider = pose.Rider();
            Near(Vector3.Transform(d.Cycle!.Handlebar.Grip(-1f), pose.Steering), rider.LeftArm.Tip, 0.1f);
            Near(Vector3.Transform(d.Cycle.Handlebar.Grip(1f), pose.Steering), rider.RightArm.Tip, 0.1f);
            Near(pose.Pedal(-1f) + new Vector3(0f, SeatedBody.AnkleHeight, 0.09f), rider.LeftLeg.End, 0.06f);
            Near(pose.Pedal(1f) + new Vector3(0f, SeatedBody.AnkleHeight, 0.09f), rider.RightLeg.End, 0.06f);
            Assert.True(rider.LeftLeg.Joint.Z < rider.LeftLeg.Root.Z); // Knees ahead of the hips.
        }

        static void Near(Vector3 expected, Vector3 actual, float tolerance) =>
            Assert.True(Vector3.Distance(expected, actual) < tolerance, $"{actual} is {Vector3.Distance(expected, actual):F3} m from {expected}");
    }

    [Theory]
    [MemberData(nameof(Cycles))]
    public void Blueprint_HasOneOfEachWheelAndNoEngine(string id)
    {
        var blueprint = new VehicleBlueprint(TestWorld.LoadCycle(id));
        Assert.Equal(2, blueprint.CountOf(BlueprintPartKind.Wheel));
        Assert.Equal(2, blueprint.CountOf(BlueprintPartKind.Tire));
        Assert.Equal(1, blueprint.CountOf(BlueprintPartKind.Cranks));
        Assert.Equal(1, blueprint.CountOf(BlueprintPartKind.Fork));
        Assert.Equal(0, blueprint.CountOf(BlueprintPartKind.Engine));
        Assert.Equal(0, blueprint.CountOf(BlueprintPartKind.Differential));
        foreach (var part in blueprint.Parts)
        {
            Assert.True(part.HalfExtents.X > 0f && part.HalfExtents.Y > 0f && part.HalfExtents.Z > 0f, $"{part.Kind}");
        }
    }

    private static Vehicle Mount(TestWorld world, string id)
    {
        var bike = world.Spawn(TestWorld.LoadCycle(id));
        world.Run(bike, 1f);
        bike.Unfreeze();
        return bike;
    }

    /// <summary>Degrees, positive to the right.</summary>
    private static float Lean(Vehicle bike)
    {
        var up = Vector3.Transform(Vector3.UnitY, bike.Body.Rotation);
        var right = Vector3.Transform(Vector3.UnitX, bike.Body.Rotation);
        return MathF.Atan2(-right.Y, up.Y) / Rad;
    }

    /// <summary>Degrees off -Z, positive to the right.</summary>
    private static float Heading(Vehicle bike)
    {
        var ahead = Vector3.Transform(-Vector3.UnitZ, bike.Body.Rotation);
        return MathF.Atan2(ahead.X, -ahead.Z) / Rad;
    }

    /// <summary>Brought to speed gently: a jump in speed is a blow. Then pedalling.</summary>
    private static void RollAt(TestWorld world, Vehicle bike, float speed)
    {
        for (var v = 0.1f; v <= speed; v += 0.1f)
        {
            bike.Body.SetVelocity(new Vector3(0f, 0f, -v), Vector3.Zero);
            world.Run(bike, TestWorld.Step);
        }

        bike.Controls = new VehicleControls { Drive = 1f };
    }

    private static void AddBox(TestWorld world, Vector3 center, Vector3 half, Quaternion rotation)
    {
        var corners = new Vector3[8];
        for (var i = 0; i < corners.Length; i++)
        {
            corners[i] = center + Vector3.Transform(new Vector3((i & 1) == 0 ? -half.X : half.X, (i & 2) == 0 ? -half.Y : half.Y, (i & 4) == 0 ? -half.Z : half.Z), rotation);
        }

        world.World.AddStaticMesh(corners, [0, 4, 2, 2, 4, 6, 1, 3, 5, 3, 7, 5, 0, 1, 4, 1, 5, 4, 2, 6, 3, 3, 6, 7, 0, 2, 1, 1, 2, 3, 4, 5, 6, 5, 7, 6]);
    }
}

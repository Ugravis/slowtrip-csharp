using System.Numerics;
using Slowtrip.Physics;
using Slowtrip.Sim.Courses;
using Slowtrip.Sim.Terrain;
using Slowtrip.Vehicles.Definitions;
using Slowtrip.Vehicles.Display;
using Slowtrip.Vehicles.Simulation;
using Xunit;

namespace Slowtrip.Vehicles.Tests;

public class MotorcycleTests
{
    private const float Rad = MathF.PI / 180f;

    /// <summary>Every motorcycle shipped.</summary>
    public static TheoryData<string> Motorcycles => ["moto_road", "moto_cross"];

    [Theory]
    [MemberData(nameof(Motorcycles))]
    public void Parked_LeansOnItsStandAndSleeps(string id)
    {
        using var world = new TestWorld();
        var bike = world.Spawn(TestWorld.LoadCycle(id));
        world.Run(bike, 5f);

        Assert.InRange(Lean(bike), -12f, -6f);
        Assert.InRange(bike.Body.Position.Y, -0.03f, 0.03f);
        Assert.True(bike.AtRest);
        Assert.False(bike.EngineRunning);
    }

    [Theory]
    [MemberData(nameof(Motorcycles))]
    public void Throttle_StartsTheEngineThenRides(string id)
    {
        using var world = new TestWorld();
        var bike = world.Spawn(TestWorld.LoadCycle(id));
        world.Run(bike, 1f);
        bike.Unfreeze();
        world.Run(bike, 0.5f);
        Assert.False(bike.EngineRunning);
        bike.Controls = new VehicleControls { Drive = 1f };
        world.Run(bike, 0.1f);
        Assert.True(bike.Cranking);
        world.Run(bike, bike.IgnitionDuration + 3f);
        Assert.True(bike.EngineRunning);
        Assert.True(bike.ForwardSpeed > 10f);
        Assert.Equal(0f, bike.FootDown);
    }

    /// <summary>km/h: what it reaches without insisting, then at full power.</summary>
    [Theory]
    [InlineData("moto_road", 235f, 275f, 285f, 310f)]
    [InlineData("moto_cross", 110f, 132f, 130f, 148f)]
    public void Boost_GivesTheRestOfThePower(string id, float least, float most, float boostedLeast, float boostedMost)
    {
        float cruising, burnt;
        using (var world = new TestWorld())
        {
            var bike = Mount(world, id);
            RollAt(world, bike, least * 0.95f / 3.6f);
            world.Run(bike, 7f);
            cruising = bike.ForwardSpeed * 3.6f;
            burnt = bike.FuelRate;
            Assert.InRange(cruising, least, most);
            Assert.InRange(Lean(bike), -1f, 1f);
        }

        using (var world = new TestWorld())
        {
            var bike = Mount(world, id);
            RollAt(world, bike, boostedLeast * 0.95f / 3.6f);
            bike.Controls = new VehicleControls { Drive = 1f, Boost = true };
            world.Run(bike, 6f);
            Assert.Equal(1f, bike.Boost);
            Assert.InRange(bike.ForwardSpeed * 3.6f, boostedLeast, boostedMost);
            Assert.True(bike.ForwardSpeed * 3.6f > cruising * 1.05f);
            Assert.True(bike.FuelRate > burnt * 1.15f);
            Assert.InRange(Lean(bike), -1f, 1f);

            bike.Controls = new VehicleControls { Drive = 1f };
            world.Run(bike, 1f);
            Assert.Equal(0f, bike.Boost);
        }
    }

    [Theory]
    [InlineData("moto_road", 2.6f, 4.5f)]
    [InlineData("moto_cross", 2.6f, 5f)]
    public void FullPower_FromAStandstill_IsQuickAndKeepsTheFrontWheelDown(string id, float least, float most)
    {
        using var world = new TestWorld();
        var bike = Mount(world, id);
        bike.Controls = new VehicleControls { Drive = 1f, Boost = true };
        var time = 0f;
        while (bike.ForwardSpeed < 100f / 3.6f && time < 12f)
        {
            world.Run(bike, TestWorld.Step);
            time += TestWorld.Step;
            bike.Attitude(out var pitch, out _);
            Assert.InRange(pitch / Rad, -5f, 12f);
        }

        Assert.False(bike.Fallen);
        Assert.InRange(time, least, most);
        Assert.InRange(bike.Body.Position.X, -1f, 1f);
    }

    [Theory]
    [InlineData("moto_road", 12f, 36f, 47f)]
    [InlineData("moto_road", 30f, 38f, 47f)]
    [InlineData("moto_road", 60f, 38f, 47f)]
    [InlineData("moto_cross", 12f, 30f, 42f)]
    [InlineData("moto_cross", 25f, 30f, 42f)]
    public void Turning_LeansFarAndHoldsIt(string id, float speed, float least, float most)
    {
        using var world = new TestWorld();
        var bike = Mount(world, id);
        RollAt(world, bike, speed);
        foreach (var side in (ReadOnlySpan<float>)[1f, -1f])
        {
            bike.Controls = new VehicleControls { Drive = 0.4f, Steer = side };
            world.Run(bike, 2f);
            for (var i = 0; i < 180; i++)
            {
                world.Run(bike, TestWorld.Step);
                Assert.False(bike.Fallen);
                Assert.InRange(Lean(bike) * side, least, most);
                Assert.True(bike.Body.AngularVelocity.Y * side < -0.08f);
                Assert.InRange(bike.Body.LinearVelocity.Y, -0.15f, 0.15f);
            }

            Assert.InRange(bike.Posture.Hang * side, 0.6f, 1f);
        }
    }

    [Theory]
    [MemberData(nameof(Motorcycles))]
    public void FullPower_OutOfATurn_DoesNotThrowItDown(string id)
    {
        using var world = new TestWorld();
        var bike = Mount(world, id);
        RollAt(world, bike, 12f);
        bike.Controls = new VehicleControls { Drive = 1f, Steer = 1f, Boost = true, Drift = true };
        world.Run(bike, 6f);
        Assert.False(bike.Fallen);
        Assert.True(bike.ForwardSpeed > 13f);
        Assert.InRange(MathF.Abs(bike.SlideAngle) / Rad, 0f, 10f);
    }

    [Theory]
    [InlineData("moto_road", 70f)]
    [InlineData("moto_cross", 30f)]
    public void BrakingHard_StopsWithoutGoingOverTheBar(string id, float speed)
    {
        using var world = new TestWorld();
        var bike = Mount(world, id);
        RollAt(world, bike, speed);
        speed = bike.ForwardSpeed;
        var from = TestWorld.Progress(bike);
        bike.Controls = new VehicleControls { Drive = -1f };
        for (var i = 0; bike.ForwardSpeed > 0.5f && i < 1800; i++)
        {
            world.Run(bike, TestWorld.Step);
            bike.Attitude(out var pitch, out _);
            Assert.InRange(pitch / Rad, -14f, 5f);
        }

        Assert.False(bike.Fallen);
        Assert.InRange(TestWorld.Progress(bike) - from, speed * speed / (2f * 14f), speed * speed / (2f * 6f));
    }

    [Theory]
    [MemberData(nameof(Motorcycles))]
    public void Backwards_IsWalked(string id)
    {
        using var world = new TestWorld();
        var bike = Mount(world, id);
        bike.Controls = new VehicleControls { Drive = -1f };
        world.Run(bike, 5f);
        Assert.InRange(bike.ForwardSpeed, -1.9f, -1.2f);
    }

    /// <summary>The slide opens to its angle, stays there, and the heading does not swing from side to side.</summary>
    [Theory]
    [InlineData("moto_road", 12f)]
    [InlineData("moto_road", 20f)]
    [InlineData("moto_cross", 12f)]
    [InlineData("moto_cross", 20f)]
    public void Drift_HoldsItsAngleWithoutJerks(string id, float speed)
    {
        foreach (var side in (ReadOnlySpan<float>)[1f, -1f])
        {
            using var world = new TestWorld();
            var bike = Mount(world, id);
            RollAt(world, bike, speed);
            bike.Controls = new VehicleControls { Steer = side, Drift = true, Boost = true };
            world.Run(bike, 0.7f);
            var (yaw, least, most) = (bike.Body.AngularVelocity.Y, 90f, 0f);
            while (bike.DriftAmount == 1f)
            {
                world.Run(bike, TestWorld.Step);
                Assert.InRange(MathF.Abs(bike.Body.AngularVelocity.Y - yaw) / TestWorld.Step, 0f, 12f); // rad/s².
                yaw = bike.Body.AngularVelocity.Y;
                var slide = -bike.SlideAngle * side / Rad;
                (least, most) = (MathF.Min(least, slide), MathF.Max(most, slide));
            }

            Assert.InRange(least, bike.Definition.Handling.DriftAngle * 0.8f, 40f);
            Assert.True(most - least < 5f, $"{least} to {most} degrees");
            Assert.False(bike.Fallen);
        }
    }

    /// <summary>
    /// The Lab's rocks, up to about 45 cm: they shake, slow or stop the bike, but its rider holds on. Ridden along several lines: where a bike bounces next
    /// hangs on the last digit, which is not the same on every machine, and once in a long while it does go over the bar.
    /// </summary>
    [Theory]
    [InlineData("moto_road", 9f)]
    [InlineData("moto_road", 16f)]
    [InlineData("moto_cross", 9f)]
    [InlineData("moto_cross", 16f)]
    [InlineData("bike_mtb", 9f)]
    public void Rocks_HardlyEverThrowTheRider(string id, float speed)
    {
        const int Lines = 7;
        var map = new Slowtrip.Sim.MapInstance(TerrainSettings.Lab);
        var course = LabCourse.Build(map.Spawn, TerrainSettings.LabGroundHeight);
        using var world = new PhysicsWorld(2048);
        TerrainCollider.Build(world, map.Terrain);
        CourseCollider.Build(world, course.Solids, i => LabCourse.SurfaceOf((StationId)i));
        var station = course.Stations[(int)StationId.RockGarden];
        var ahead = new Vector3(station.Heading.X, 0f, station.Heading.Y);
        var right = Vector3.Cross(ahead, Vector3.UnitY);
        var facing = Quaternion.CreateFromAxisAngle(Vector3.UnitY, MathF.Atan2(-ahead.X, -ahead.Z));
        var (falls, furthest) = (0, 0f);
        for (var line = 0; line < Lines; line++)
        {
            var aside = (line - (Lines / 2)) * 0.7f;
            var bike = new Vehicle(TestWorld.LoadCycle(id), world, station.Entry + (right * aside) + new Vector3(0f, 0.05f, 0f), facing);
            bike.Unfreeze();
            bike.ToggleEngine();
            for (var i = 0; i < 15 * 120 && !bike.Fallen; i++)
            {
                var way = bike.Body.Position - station.Entry;
                var along = Vector3.Dot(way, ahead);
                furthest = MathF.Max(furthest, along);
                if (along > 100f)
                {
                    break;
                }

                var heading = Vector3.Dot(Vector3.Transform(-Vector3.UnitZ, bike.Body.Rotation), right);
                bike.Controls = new VehicleControls { Drive = bike.ForwardSpeed < speed ? 1f : 0f, Steer = Math.Clamp(((aside - Vector3.Dot(way, right)) * 0.3f) - (heading * 2f), -1f, 1f) };
                bike.Step(world, TestWorld.Step);
                world.Step(TestWorld.Step);
                bike.EndStep();
            }

            falls += bike.Fallen ? 1 : 0;
            bike.Body.Leave(); // Out of the way of the next one.
        }

        Assert.InRange(falls, 0, 1);
        Assert.True(furthest > 40f);
    }

    /// <summary>Turned at walking pace: about upright, at a steady pace, neither on the spot nor speeding up by itself.</summary>
    [Theory]
    [InlineData("moto_road", 1.5f, 12f)]
    [InlineData("moto_road", 3f, 18f)]
    [InlineData("moto_road", 5f, 30f)]
    [InlineData("moto_cross", 1.5f, 12f)]
    [InlineData("moto_cross", 3f, 18f)]
    [InlineData("moto_cross", 5f, 30f)]
    public void Turning_Slowly_IsCalm(string id, float speed, float mostLean)
    {
        using var world = new TestWorld();
        var bike = Mount(world, id);
        for (var i = 0; i < 9 * 120; i++)
        {
            bike.Controls = new VehicleControls { Drive = Math.Clamp((speed - bike.ForwardSpeed) * 0.6f, 0f, 1f), Steer = i > 360 ? 1f : 0f };
            world.Run(bike, TestWorld.Step);
            if (i > 480)
            {
                Assert.InRange(bike.ForwardSpeed, speed * 0.75f, speed * 1.15f);
                Assert.InRange(Lean(bike), 0f, mostLean);
                Assert.InRange(-bike.Body.AngularVelocity.Y, 0.3f, 1.4f);
            }
        }
    }

    /// <summary>However it is thrown into turns, sliding or not, nothing but an obstacle throws the rider.</summary>
    [Theory]
    [InlineData("moto_road", 8f)]
    [InlineData("moto_road", 20f)]
    [InlineData("moto_road", 40f)]
    [InlineData("moto_road", 65f)]
    [InlineData("moto_cross", 8f)]
    [InlineData("moto_cross", 20f)]
    [InlineData("moto_cross", 33f)]
    public void TurningAndSliding_NeverThrows(string id, float speed)
    {
        foreach (var brake in (ReadOnlySpan<float>)[0f, -1f, 1f])
        {
            foreach (var period in (ReadOnlySpan<float>)[0.4f, 1.1f, 30f])
            {
                using var world = new TestWorld();
                var bike = Mount(world, id);
                RollAt(world, bike, speed);
                for (var i = 0; i < 6 * 120; i++)
                {
                    var time = i * TestWorld.Step;
                    var held = time % 2.3f < 1.5f; // Shift comes and goes: slides start and catch.
                    bike.Controls = new VehicleControls { Steer = time % (2f * period) < period ? 1f : -1f, Drive = brake, Drift = held, Boost = held };
                    world.Run(bike, TestWorld.Step);
                    Assert.False(bike.Fallen, $"{speed} m/s, drive {brake}, every {period} s, after {time:F2} s");
                }
            }
        }
    }

    [Fact]
    public void Hits_DamageNothing()
    {
        using var world = new TestWorld();
        var bike = Mount(world, "moto_road");
        RollAt(world, bike, 20f);
        AddWall(world, bike.Body.Position.Z - 4f);
        world.Run(bike, 2f);
        Assert.True(bike.Fallen);
        Assert.Equal(0f, bike.Damage);
        Assert.False(bike.EngineBroken);
    }

    [Theory]
    [MemberData(nameof(Motorcycles))]
    public void FrontWheel_LiftsOnlyWhenAsked(string id)
    {
        using var world = new TestWorld();
        var bike = Mount(world, id);
        RollAt(world, bike, 12f);
        bike.Controls = new VehicleControls { Drive = 0.5f, Lift = 1f };
        world.Run(bike, 0.7f);
        bike.Attitude(out var pitch, out _);
        Assert.InRange(pitch / Rad, 8f, 60f);
        Assert.False(bike.Wheels[0].InContact);
        bike.Controls = new VehicleControls { Drive = 0.5f };
        world.Run(bike, 2.5f);
        Assert.False(bike.Fallen);
        Assert.True(bike.Wheels[0].InContact);
    }

    [Fact]
    public void Posture_FollowsTheSpeedAndTheBoost()
    {
        using var world = new TestWorld();
        var road = Mount(world, "moto_road");
        RollAt(world, road, 50f);
        world.Run(road, 2f);
        Assert.Equal(1f, road.Posture.Fast);
        Assert.Equal(0f, road.Posture.Low);
        road.Controls = new VehicleControls { Drive = 1f, Boost = true };
        world.Run(road, 1f);
        Assert.Equal(1f, road.Posture.Low); // On the tank.
        Assert.Equal(0f, road.Posture.Standing);

        using var dirt = new TestWorld();
        var cross = Mount(dirt, "moto_cross");
        RollAt(dirt, cross, 12f);
        cross.Controls = new VehicleControls { Drive = 1f, Boost = true };
        dirt.Run(cross, 1f);
        Assert.Equal(1f, cross.Posture.Standing); // On the pegs.
        Assert.Equal(0f, cross.Posture.Low);
    }

    [Fact]
    public void Boost_IsOnlyForVehiclesThatHaveOne()
    {
        using var world = new TestWorld();
        var car = world.Spawn(TestWorld.Load("race_gt3"));
        car.Unfreeze();
        car.ToggleEngine();
        car.ToggleHandbrake();
        car.Controls = new VehicleControls { Drive = 1f, Boost = true };
        world.Run(car, 2f);
        Assert.False(car.Boosting);
        Assert.Equal(0f, car.Boost);

        // Any with an engine may be given one: nothing about it is a motorcycle's.
        using var other = new TestWorld();
        var boosted = other.Spawn(TestWorld.Load("race_gt3") with { Boost = new BoostDefinition { Torque = 1.3f } });
        boosted.Unfreeze();
        boosted.ToggleEngine();
        boosted.ToggleHandbrake();
        boosted.Controls = new VehicleControls { Drive = 1f, Boost = true };
        other.Run(boosted, 2f);
        Assert.Equal(1f, boosted.Boost);
        world.Run(car, 4f);
        other.Run(boosted, 4f);
        Assert.True(boosted.ForwardSpeed > car.ForwardSpeed + 1f);
    }

    [Fact]
    public void Fall_StopsTheEngineAndStandingItUpStartsAfresh()
    {
        using var world = new TestWorld();
        var bike = Mount(world, "moto_road");
        RollAt(world, bike, 15f);
        AddWall(world, bike.Body.Position.Z - 4f);
        world.Run(bike, 3f);
        Assert.True(bike.Fallen);
        Assert.True(bike.RiderFell);
        Assert.False(bike.EngineRunning);
        bike.Unfreeze();
        Assert.False(bike.Fallen);
        bike.Teleport(new Vector3(100f, 0.05f, 0f), Quaternion.Identity); // Clear of the wall.
        bike.Controls = new VehicleControls { Drive = 1f };
        world.Run(bike, 6f);
        Assert.True(bike.ForwardSpeed > 10f);
    }

    [Theory]
    [MemberData(nameof(Motorcycles))]
    public void Rider_HoldsTheBarAndThePegs(string id)
    {
        var d = TestWorld.LoadCycle(id);
        var motor = d.Cycle!.Motor!;
        Span<RiderPosture> postures =
        [
            default,
            new(0f, 0f, 0f, 0f, 0f, 0f, 1f),
            motor.Stance == RidingStance.Tuck ? new(0f, 0f, 1f, 0f, 0f, 0f, 1f) : new(0f, 1f, 0f, 0f, 0f, 0f, 1f),
            new(0f, 0f, 0f, 0f, 0f, 0f, 0f, 1f),
            new(0f, 0f, 0f, 0f, 0f, 0f, 1f, -1f),
        ];
        foreach (var posture in postures)
        {
            var front = new WheelPose { Center = new Vector3(0f, d.Axles[0].Wheel.Radius, -d.Axles[0].Forward) };
            var rear = new WheelPose { Center = new Vector3(0f, d.Axles[1].Wheel.Radius, -d.Axles[1].Forward) };
            var pose = new CyclePose(d, front, rear, 0f, posture);
            var rider = pose.Rider();
            Near(d.Cycle.Handlebar.Grip(-1f), rider.LeftArm.Tip, 0.06f, $"left hand, {posture}");
            Near(d.Cycle.Handlebar.Grip(1f), rider.RightArm.Tip, 0.06f, $"right hand, {posture}");
            if (posture.Hang >= 0f || motor.Stance == RidingStance.Tuck)
            {
                Near(pose.Pedal(-1f) + new Vector3(0f, SeatedBody.AnkleHeight, 0.09f), rider.LeftLeg.End, 0.05f, $"left foot, {posture}");
            }

            Assert.True(rider.LeftLeg.Joint.Z < rider.LeftLeg.Root.Z);
        }

        static void Near(Vector3 expected, Vector3 actual, float tolerance, string what) =>
            Assert.True(Vector3.Distance(expected, actual) < tolerance, $"{what}: {actual} is {Vector3.Distance(expected, actual):F3} m from {expected}");
    }

    [Theory]
    [MemberData(nameof(Motorcycles))]
    public void Blueprint_HasAnEngineAndNoPedals(string id)
    {
        var blueprint = new VehicleBlueprint(TestWorld.LoadCycle(id));
        Assert.Equal(2, blueprint.CountOf(BlueprintPartKind.Wheel));
        Assert.Equal(1, blueprint.CountOf(BlueprintPartKind.Engine));
        Assert.Equal(1, blueprint.CountOf(BlueprintPartKind.FuelTank));
        Assert.Equal(0, blueprint.CountOf(BlueprintPartKind.Cranks));
        Assert.Equal(0, blueprint.CountOf(BlueprintPartKind.Differential));
        foreach (var part in blueprint.Parts)
        {
            Assert.True(part.HalfExtents.X > 0f && part.HalfExtents.Y > 0f && part.HalfExtents.Z > 0f, $"{part.Kind}");
        }
    }

    [Theory]
    [MemberData(nameof(Motorcycles))]
    public void Riding_AllocatesNothing(string id)
    {
        using var world = new TestWorld();
        var bike = Mount(world, id);
        bike.Controls = new VehicleControls { Drive = 1f, Boost = true };
        world.Run(bike, 2f);
        Span<WheelPose> wheels = stackalloc WheelPose[4];
        var before = GC.GetAllocatedBytesForCurrentThread();
        for (var i = 0; i < 240; i++)
        {
            bike.Controls = new VehicleControls { Drive = 1f, Boost = true, Steer = MathF.Sin(i * 0.02f) };
            world.Run(bike, TestWorld.Step);
            bike.Interpolate(0.5f, out _, out _, wheels);
            _ = new CyclePose(bike.Definition, wheels[0], wheels[2], 0f, bike.Posture).Rider();
        }

        Assert.Equal(before, GC.GetAllocatedBytesForCurrentThread());
    }

    /// <summary>Across the way, 3 m high, its face at <paramref name="z"/>.</summary>
    private static void AddWall(TestWorld world, float z) =>
        world.World.AddStaticMesh([new(-20f, 0f, z), new(20f, 0f, z), new(-20f, 3f, z), new(20f, 3f, z)], [0, 1, 2, 1, 3, 2]);

    private static Vehicle Mount(TestWorld world, string id)
    {
        var bike = world.Spawn(TestWorld.LoadCycle(id));
        world.Run(bike, 1f);
        bike.Unfreeze();
        bike.ToggleEngine();
        return bike;
    }

    /// <summary>Degrees, positive to the right.</summary>
    private static float Lean(Vehicle bike)
    {
        var up = Vector3.Transform(Vector3.UnitY, bike.Body.Rotation);
        var right = Vector3.Transform(Vector3.UnitX, bike.Body.Rotation);
        return MathF.Atan2(-right.Y, up.Y) / Rad;
    }

    /// <summary>Brought to speed gently, near where it stands: a jump in speed is a blow. Then full throttle, without boost.</summary>
    private static void RollAt(TestWorld world, Vehicle bike, float speed)
    {
        bike.Controls = new VehicleControls { Drive = 1f };
        for (var v = 0.1f; v <= speed; v += 0.1f)
        {
            bike.Body.SetVelocity(new Vector3(0f, bike.Body.LinearVelocity.Y, -v), Vector3.Zero);
            world.Run(bike, TestWorld.Step);
        }
    }
}

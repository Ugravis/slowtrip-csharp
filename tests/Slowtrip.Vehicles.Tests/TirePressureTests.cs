using System.Numerics;
using Slowtrip.Physics;
using Slowtrip.Sim;
using Slowtrip.Sim.Courses;
using Slowtrip.Sim.Terrain;
using Slowtrip.Vehicles.Definitions;
using Slowtrip.Vehicles.Display;
using Slowtrip.Vehicles.Simulation;
using Xunit;

namespace Slowtrip.Vehicles.Tests;

public class TirePressureTests
{
    private static readonly TireDefinition Tire = new();

    [Fact]
    public void Effects_FollowThePressure()
    {
        Assert.Equal(1.35f, TirePressure.GripFactor(Tire, TirePressure.Min, SurfaceKind.Rock), precision: 4);
        Assert.Equal(0.9f, TirePressure.GripFactor(Tire, TirePressure.Max, SurfaceKind.Rock), precision: 4);
        Assert.Equal(0.8f, TirePressure.LateralFactor(Tire, TirePressure.Min), precision: 4);

        var rollingMin = TirePressure.RollingFactor(Tire, TirePressure.Min, SurfaceKind.Hard);
        var rollingMax = TirePressure.RollingFactor(Tire, TirePressure.Max, SurfaceKind.Hard);
        Assert.True(rollingMin > 3f, $"Rolling resistance at the lowest pressure: x{rollingMin:F2}.");
        Assert.True(rollingMax < 1f, $"Rolling resistance at the highest pressure: x{rollingMax:F2}.");

        // A flat tire still carries load: the carcass keeps some stiffness.
        Assert.True(TirePressure.Stiffness(Tire, 1000f, 0f) > 100f);
        Assert.True(TirePressure.Stiffness(Tire, 1000f, TirePressure.Max) > 1000f);
    }

    [Fact]
    public void Deflating_PaysOffRoadOnly()
    {
        foreach (var surface in Enum.GetValues<SurfaceKind>())
        {
            Assert.Equal(1f, TirePressure.GripFactor(Tire, TirePressure.Reference, surface), precision: 4);
            Assert.Equal(1f, TirePressure.RollingFactor(Tire, TirePressure.Reference, surface), precision: 4);
            var soft = TirePressure.GripFactor(Tire, TirePressure.PresetValue(TirePressurePreset.Sand), surface);
            Assert.True(surface == SurfaceKind.Hard ? soft < 1f : soft > 1.1f, $"Grip on {surface} at sand pressure: x{soft:F2}.");
        }

        Assert.True(TirePressure.RollingFactor(Tire, TirePressure.Min, SurfaceKind.Sand) < 1f);
    }

    [Fact]
    public void Presets_MatchTheGroundTheyAreFor()
    {
        Assert.Equal(2.4f, TirePressure.PresetValue(TirePressurePreset.Road));
        Assert.Equal(1.8f, TirePressure.PresetValue(TirePressurePreset.Gravel));
        Assert.Equal(1.3f, TirePressure.PresetValue(TirePressurePreset.Mud));
        Assert.Equal(1.1f, TirePressure.PresetValue(TirePressurePreset.Rock));
        Assert.Equal(0.9f, TirePressure.PresetValue(TirePressurePreset.Sand));
    }

    [Fact]
    public void Inflation_DeflatesFasterThanItInflates()
    {
        using var world = new TestWorld();
        var vehicle = world.Spawn(TestWorld.Load("pickup_ifs"));
        world.Run(vehicle, 1f);
        Assert.Equal(TirePressure.Reference, vehicle.TirePressure);

        vehicle.TirePressureTarget = 0f; // Clamped to the lowest.
        Assert.Equal(TirePressure.Min, vehicle.TirePressureTarget);
        world.Run(vehicle, 1f);
        Assert.Equal(TirePressure.Reference - 0.6f, vehicle.TirePressure, tolerance: 0.02f);

        vehicle.TirePressureTarget = 9f;
        Assert.Equal(TirePressure.Max, vehicle.TirePressureTarget);
        world.Run(vehicle, 1f);
        Assert.Equal(TirePressure.Reference - 0.6f + 0.3f, vehicle.TirePressure, tolerance: 0.02f);
    }

    [Theory]
    [MemberData(nameof(VehicleDynamicsTests.Vehicles), MemberType = typeof(VehicleDynamicsTests))]
    public void Deflating_SquashesTheTiresAndLowersTheVehicle(string id)
    {
        using var world = new TestWorld();
        var vehicle = world.Spawn(TestWorld.Load(id));
        world.Run(vehicle, 3f);
        var roadHeight = vehicle.Body.Position.Y;
        var expected = new float[vehicle.Wheels.Length]; // The rated deflection, less where the tires are made for a far heavier load.
        for (var i = 0; i < expected.Length; i++)
        {
            expected[i] = vehicle.Layout[i].StaticLoad / vehicle.Layout[i].TireRate;
            Assert.InRange(vehicle.Wheels[i].TireDeflection, 0.7f * expected[i], 1.3f * expected[i]);
        }

        vehicle.TirePressureTarget = TirePressure.Min;
        world.Run(vehicle, 6f);
        Assert.True(roadHeight - vehicle.Body.Position.Y > expected.Average(), $"Lowered by {roadHeight - vehicle.Body.Position.Y:F3} m.");
        for (var i = 0; i < vehicle.Wheels.Length; i++)
        {
            var w = vehicle.Wheels[i];
            Assert.True(w.TireDeflection > 1.7f * expected[i], $"Wheel {i} squashed {w.TireDeflection:F3} m.");
            Assert.True(w.TireDeflection <= vehicle.Layout[i].RimDeflection, "Past the rim.");
            Assert.True(w.InContact);
        }
    }

    /// <summary>The drawn tire lies flat on the ground where it touches, and is round everywhere else.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Shape_OnFlatGround_FollowsItsPlane(bool rays)
    {
        using var world = new TestWorld();
        var vehicle = world.Spawn(TestWorld.Load("pickup_ifs"));
        vehicle.TirePressureTarget = TirePressure.Min;
        world.Run(vehicle, 6f);
        var radius = vehicle.Definition.Axles[0].Wheel.Radius;
        var poses = new WheelPose[vehicle.Wheels.Length];
        vehicle.Interpolate(1f, out var position, out var rotation, poses);
        var ground = new float[TireShape.Length];
        TireShape.Measure(vehicle, 0, poses[0], position, rotation, rays ? world.World : null, ground);
        for (var line = 0; line < TireShape.Lines; line++)
        {
            for (var k = 0; k < TireShape.Samples; k++)
            {
                var angle = (k - (TireShape.Samples / 2)) * TireShape.Step;
                var flat = MathF.Abs(angle) < 1.4f ? (radius - vehicle.Wheels[0].TireDeflection) / MathF.Cos(angle) : float.MaxValue;
                Assert.Equal(MathF.Min(flat, radius), MathF.Min(ground[(line * TireShape.Samples) + k], radius), tolerance: 0.01f);
            }
        }
    }

    /// <summary>
    /// Rolling over a low step at walking pace: the wheel climbs its lip, never drops back to the ground
    /// before it, so the load stays within a few times the static one.
    /// </summary>
    [Theory]
    [MemberData(nameof(StepCases))]
    public void LowStep_IsClimbedWithoutLoadSpike(string id, float height, float pressure)
    {
        using var world = new TestWorld();
        AddStep(world, face: -4.2f, height);
        var vehicle = world.Spawn(TestWorld.Load(id));
        vehicle.TirePressureTarget = pressure;
        world.Run(vehicle, 5f);
        vehicle.ToggleEngine();
        vehicle.ToggleHandbrake();
        vehicle.Controls = new VehicleControls { Drive = 0.3f };
        var peak = 0f;
        for (var t = 0f; t < 3f; t += TestWorld.Step)
        {
            world.Run(vehicle, TestWorld.Step);
            peak = MathF.Max(peak, vehicle.Wheels[0].Load / vehicle.NominalWheelLoad);
        }

        Assert.True(vehicle.Body.Position.Z < -3f, $"Stopped at {vehicle.Body.Position.Z:F1} m.");
        Assert.True(peak < 5f, $"Load peaked at x{peak:F1}.");
    }

    public static TheoryData<string, float, float> StepCases()
    {
        var data = new TheoryData<string, float, float>();
        foreach (var id in (ReadOnlySpan<string>)["pickup_ifs", "pickup_hd_coil_leaf", "pickup_hd_coil_leaf"])
        {
            foreach (var height in (ReadOnlySpan<float>)[0.06f, 0.12f, 0.2f])
            {
                data.Add(id, height, TirePressure.Reference);
                data.Add(id, height, TirePressure.Min);
            }
        }

        return data;
    }

    /// <summary>A wheel overlapping two faces reports the deepest, whichever was added first.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void WheelSweep_OverlappingTwoWalls_ReportsTheDeepest(bool deepestFirst)
    {
        Vector3[] shallow = [new(-5f, -3f, -0.41f), new(5f, -3f, -0.41f), new(5f, 3f, -0.41f), new(-5f, 3f, -0.41f)];
        Vector3[] deep = [new(-0.05f, -3f, 5f), new(-0.05f, -3f, -5f), new(-0.05f, 3f, -5f), new(-0.05f, 3f, 5f)];
        int[] indices = [0, 1, 2, 0, 2, 3];
        using var world = new PhysicsWorld(64);
        world.AddStaticMesh(deepestFirst ? deep : shallow, indices);
        world.AddStaticMesh(deepestFirst ? shallow : deep, indices);
        world.OptimizeBroadPhase();
        world.CastWheelStatic(world.CreateWheelShape(0.46f, 0.17f), Vector3.Zero, Quaternion.Identity, new Vector3(0f, -0.4f, 0f), 0.26f, out var hits);
        Assert.Null(hits.Support);
        Assert.Equal(1f, hits.Wall!.Value.Normal.X, precision: 3);
        Assert.Equal(0.12f, hits.Wall.Value.Penetration, precision: 2);
    }

    /// <summary>Parked with a sidewall just touching a wall: not taken for a face the tread is pushed into.</summary>
    [Fact]
    public void WallAlongside_DoesNotSquashTheTire()
    {
        using var world = new TestWorld();
        var definition = TestWorld.Load("pickup_hd_coil_leaf");
        var x = (definition.Axles[0].Track * 0.5f) + (definition.Axles[0].Wheel.Width * 0.5f) - 0.01f;
        Vector3[] wall = [new(x, 0f, 20f), new(x, 0f, -20f), new(x, 0.45f, -20f), new(x, 0.45f, 20f)];
        world.World.AddStaticMesh(wall, [0, 2, 1, 0, 3, 2]);
        var vehicle = world.Spawn(definition);
        world.Run(vehicle, 4f);
        Assert.True(vehicle.Wheels[1].WallSquash < 0.005f, $"Squashed {vehicle.Wheels[1].WallSquash:F3} m.");
        Assert.True(MathF.Abs(vehicle.Body.Position.X) < 0.015f, $"Pushed {vehicle.Body.Position.X:F3} m.");
    }

    /// <summary>
    /// Driven slowly into a step taller than the tires can climb (under the bumper): the tires stop
    /// at its face, never go into it, and do not throw the vehicle back.
    /// </summary>
    [Theory]
    [MemberData(nameof(VehicleDynamicsTests.OffRoaders), MemberType = typeof(VehicleDynamicsTests))] // The bumper of the others meets it first.
    public void TallStep_SquashesTheTiresWithoutPenetrationOrRebound(string id)
    {
        var definition = TestWorld.Load(id);
        var face = -definition.Axles[0].Forward - 1.2f; // Step face, world Z; the vehicle faces -Z.
        var height = MathF.Max(0.55f, definition.Axles[0].Wheel.Radius + 0.05f); // Above every hub: a face to stop against, no lip to climb.
        using var world = new TestWorld();
        AddStep(world, face, height);
        var vehicle = world.Spawn(definition);
        world.Run(vehicle, 1f);
        vehicle.ToggleEngine();
        vehicle.ToggleHandbrake();
        vehicle.Controls = new VehicleControls { Drive = 0.5f };

        var front = definition.Axles[0];
        var touched = false;
        var minSpeed = 0f;
        var squash = 0f;
        for (var t = 0f; t < 5f; t += TestWorld.Step)
        {
            world.Run(vehicle, TestWorld.Step);
            var hubZ = vehicle.Body.Position.Z - front.Forward;
            var wallSquash = vehicle.Wheels[0].WallSquash;
            squash = MathF.Max(squash, wallSquash);
            // Against the face, the hub closes on it by the squash; wrapped round its lip, by what the squashed tire reaches along the contact normal.
            var w = vehicle.Wheels[0];
            var across = w.OnEdge ? MathF.Abs(w.ContactNormal.Z) : 1f;
            var give = front.Wheel.Radius - ((front.Wheel.Radius - MathF.Max(wallSquash, w.TireDeflection)) * across);
            Assert.True(hubZ - front.Wheel.Radius > face - give - 0.03f, $"Tire {face - (hubZ - front.Wheel.Radius):F3} m into the step, {give:F3} m allowed, at {t:F2} s.");
            Assert.True(give <= vehicle.Layout[0].RimDeflection + 0.03f || w.OnEdge, $"Hub {give:F3} m too close.");
            touched |= hubZ - front.Wheel.Radius < face + 0.05f;
            if (touched)
            {
                minSpeed = MathF.Min(minSpeed, vehicle.ForwardSpeed);
            }
        }

        Assert.True(touched, "Never reached the step.");
        Assert.True(minSpeed > -0.3f, $"Thrown back at {minSpeed:F2} m/s.");
        Assert.True(squash > 0.01f, $"Pushed into the step, squashed only {squash:F3} m.");
    }

    [Fact]
    public void Ridge_SquashesTheTireDeeperThanFlatGround()
    {
        var definition = TestWorld.Load("pickup_ifs");
        var flat = SettledFrontDeflection(definition, ridge: false);
        var ridge = SettledFrontDeflection(definition, ridge: true);
        Assert.True(ridge > flat * 1.3f, $"Ridge {ridge:F3} m vs flat {flat:F3} m.");
    }

    private static float SettledFrontDeflection(VehicleDefinition definition, bool ridge)
    {
        using var world = new TestWorld();
        if (ridge)
        {
            // A sharp ridge across the width, right under the front hubs.
            const float Half = 20f, Height = 0.12f, Base = 0.1f;
            var z = -definition.Axles[0].Forward;
            Vector3[] vertices =
            [
                new(-Half, 0f, z + Base), new(Half, 0f, z + Base), new(Half, Height, z), new(-Half, Height, z),
                new(-Half, 0f, z - Base), new(Half, 0f, z - Base),
            ];
            int[] indices = [0, 1, 2, 0, 2, 3, 3, 2, 5, 3, 5, 4];
            world.World.AddStaticMesh(vertices, indices);
        }

        var vehicle = world.Spawn(definition);
        vehicle.TirePressureTarget = TirePressure.Min;
        world.Run(vehicle, 6f);
        Assert.True(vehicle.Wheels[0].InContact);
        return vehicle.Wheels[0].TireDeflection;
    }

    /// <summary>Box step across the whole width, its face at <paramref name="face"/> looking +Z, running 5 m towards -Z.</summary>
    /// <summary>Bench measurements of a tire this size (LT235/85R16, flat plate, about 5.2 kN).</summary>
    [Theory]
    [InlineData(1f, 0.048f)]
    [InlineData(2f, 0.032f)]
    public void Deflection_MatchesBenchMeasurements(float pressure, float expected)
    {
        using var world = new TestWorld();
        var vehicle = world.Spawn(TestWorld.Load("pickup_ifs"));
        vehicle.TirePressureTarget = pressure;
        world.Run(vehicle, 6f);

        var mean = 0f;
        foreach (var w in vehicle.Wheels)
        {
            mean += w.TireDeflection / vehicle.Wheels.Length;
        }

        Assert.Equal(expected, mean, tolerance: 0.004f);
    }

    /// <summary>Over logs, roots and rocks at walking pace, hubs rise and fall with the ground: they do not shake from one frame to the next.</summary>
    [Theory]
    [InlineData(StationId.ForestTrail)]
    [InlineData(StationId.CrossAxle)]
    [InlineData(StationId.RoughGround)]
    public void Obstacles_DoNotShakeTheHubs(StationId id)
    {
        const float Shake = 0.003f; // m per frame, one way then the other.
        const int Frame = 2; // Steps.
        var map = new MapInstance(TerrainSettings.Lab);
        var course = LabCourse.Build(map.Spawn, TerrainSettings.LabGroundHeight);
        using var world = new PhysicsWorld(2048);
        TerrainCollider.Build(world, map.Terrain);
        CourseCollider.Build(world, course.Solids, i => LabCourse.SurfaceOf((StationId)i));
        var station = course.Stations[(int)id];
        var heading = Quaternion.CreateFromAxisAngle(Vector3.UnitY, MathF.Atan2(-station.Heading.X, -station.Heading.Y));
        var vehicle = new Vehicle(TestWorld.Load("pickup_ifs"), world, station.Entry + new Vector3(0f, 0.05f, 0f), heading);
        vehicle.ToggleEngine();
        vehicle.ToggleHandbrake();
        vehicle.ToggleFourWheelDrive();

        var hub = new float[vehicle.Wheels.Length];
        var last = new float[vehicle.Wheels.Length];
        var shakes = 0;
        for (var step = 0; step < 3000; step++)
        {
            vehicle.Controls = new VehicleControls { Drive = vehicle.ForwardSpeed < 1.2f ? 0.5f : 0f };
            vehicle.Step(world, TestWorld.Step);
            world.Step(TestWorld.Step);
            vehicle.EndStep();
            if (step % Frame != 0)
            {
                continue;
            }

            for (var i = 0; i < hub.Length; i++)
            {
                var moved = vehicle.Wheels[i].HubCompression - hub[i];
                shakes += step > 200 && moved * last[i] < 0f && MathF.Min(MathF.Abs(moved), MathF.Abs(last[i])) > Shake ? 1 : 0;
                hub[i] += moved;
                last[i] = moved;
            }
        }

        Assert.True(Vector3.Distance(vehicle.Body.Position, station.Entry) > 20f, "Did not cross the station.");
        Assert.True(shakes < 15, $"Hubs shook {shakes} times.");
    }

    /// <summary>A wheel losing the ground falls as fast as its damper lets it: it is never found hanging a step later.</summary>
    [Theory]
    [InlineData("pickup_ifs", StationId.CrossAxle)]
    [InlineData("pickup_hd_coil_leaf", StationId.CrossAxle)]
    [InlineData("pickup_hd_ifs_leaf", StationId.CrossAxle)]
    [InlineData("pickup_hd_ifs_leaf", StationId.StepsAndStairs)]
    public void HangingWheels_FallWithoutJumping(string id, StationId station)
    {
        var map = new MapInstance(TerrainSettings.Lab);
        var course = LabCourse.Build(map.Spawn, TerrainSettings.LabGroundHeight);
        using var world = new PhysicsWorld(2048);
        TerrainCollider.Build(world, map.Terrain);
        CourseCollider.Build(world, course.Solids, i => LabCourse.SurfaceOf((StationId)i));
        var s = course.Stations[(int)station];
        var heading = Quaternion.CreateFromAxisAngle(Vector3.UnitY, MathF.Atan2(-s.Heading.X, -s.Heading.Y));
        var vehicle = new Vehicle(TestWorld.Load(id), world, s.Entry + new Vector3(0f, 0.05f, 0f), heading);
        vehicle.ToggleEngine();
        vehicle.ToggleHandbrake();
        vehicle.ToggleFourWheelDrive();
        var last = new float[vehicle.Wheels.Length];
        var fall = 0f;
        for (var step = 0; step < 2400; step++)
        {
            vehicle.Controls = new VehicleControls { Drive = vehicle.ForwardSpeed < 4f ? 0.5f : 0f };
            vehicle.Step(world, TestWorld.Step);
            world.Step(TestWorld.Step);
            vehicle.EndStep();
            for (var i = 0; i < last.Length; i++)
            {
                fall = step > 0 ? MathF.Max(fall, last[i] - vehicle.Wheels[i].Compression) : 0f;
                last[i] = vehicle.Wheels[i].Compression;
            }
        }

        Assert.True(fall < 0.045f, $"A wheel dropped {fall:F3} m in one step.");
    }

    /// <summary>
    /// Crawling over rocks up to 75 cm: whatever the sweep finds beside or under a wheel, the vehicle
    /// is lifted over them, not thrown.
    /// </summary>
    [Theory]
    [InlineData(1.5f, 0f, 2.4f, 115f)]
    [InlineData(1.5f, -1.2f, 1.1f, 55f)]
    [InlineData(1.5f, 0f, 1.1f, 85f)]
    [InlineData(3f, 0f, 1.1f, 85f)]
    public void Rocks_DoNotThrowTheVehicle(float speed, float side, float pressure, float from)
    {
        var map = new MapInstance(TerrainSettings.Lab);
        var course = LabCourse.Build(map.Spawn, TerrainSettings.LabGroundHeight);
        using var world = new PhysicsWorld(2048);
        TerrainCollider.Build(world, map.Terrain);
        CourseCollider.Build(world, course.Solids, i => LabCourse.SurfaceOf((StationId)i));
        var station = course.Stations[(int)StationId.RockGarden];
        var heading = Quaternion.CreateFromAxisAngle(Vector3.UnitY, MathF.Atan2(-station.Heading.X, -station.Heading.Y));
        var right = Vector3.Transform(Vector3.UnitX, heading);
        var start = station.Entry + (right * side) + Vector3.Transform(new Vector3(0f, 1f, -from), heading);
        var vehicle = new Vehicle(TestWorld.Load("pickup_ifs"), world, start, heading) { TirePressureTarget = pressure };
        vehicle.ToggleEngine();
        vehicle.ToggleHandbrake();
        vehicle.ToggleFourWheelDrive();
        var thrown = 0f;
        for (var step = 0; step < 3000; step++)
        {
            var off = Vector3.Dot(vehicle.Body.Position - start, right);
            var turned = Vector3.Dot(Vector3.Transform(-Vector3.UnitZ, vehicle.Body.Rotation), right);
            vehicle.Controls = new VehicleControls
            {
                Drive = step > 120 && vehicle.ForwardSpeed < speed ? 0.7f : 0f,
                Steer = Math.Clamp((-0.3f * off) - (2f * turned), -1f, 1f),
            };
            vehicle.Step(world, TestWorld.Step);
            world.Step(TestWorld.Step);
            vehicle.EndStep();
            thrown = step > 240 ? MathF.Max(thrown, vehicle.Body.LinearVelocity.Y) : 0f;
        }

        Assert.True(thrown < 1.6f, $"Thrown up at {thrown:F1} m/s.");
    }

    /// <summary>Jolt sometimes reports ground far below as a deep overlap at the start: the sweep must not pass it on.</summary>
    [Fact]
    public void WheelSweep_OnAPlane_NeverReportsAFalseOverlap()
    {
        using var world = new TestWorld(30f);
        var shape = world.World.CreateWheelShape(0.39f, 0.1325f);
        var rotation = Quaternion.CreateFromAxisAngle(Vector3.UnitX, world.Slope);
        var up = Vector3.Transform(Vector3.UnitY, rotation);
        for (var i = 0; i < 20000; i++)
        {
            var clearance = 0.02f + (0.25f * (i % 997) / 997f);
            var x = -5f + (10f * i / 20000f);
            var ground = new Vector3(x, world.GroundHeight(-1f), -1f);
            world.World.CastWheelStatic(shape, ground + (up * (0.39f + clearance)), rotation, -up * 0.4f, 0.26f, out var hits);
            Assert.NotNull(hits.Support);
            Assert.Equal(clearance, hits.Support.Value.Fraction * 0.4f, tolerance: 0.0101f);
        }
    }

    /// <summary>
    /// Driven into a ledge about as high as the hub, or a little lower: the wheels hit it and stop, or climb it.
    /// They are never found on top of it, which threw the vehicle in the air.
    /// </summary>
    [Theory]
    [InlineData("pickup_ifs", 0.35f, 2.4f, 5f)]
    [InlineData("pickup_ifs", 0.35f, 1.1f, 5f)]
    [InlineData("pickup_ifs", 0.45f, 2.4f, 5f)]
    [InlineData("pickup_hd_coil_leaf", 0.45f, 2.4f, 5f)]
    [InlineData("pickup_hd_coil_leaf", 0.45f, 1.1f, 5f)]
    [InlineData("pickup_hd_coil_leaf", 0.6f, 1.1f, 5f)]
    [InlineData("pickup_ifs", 0.33f, 2.4f, 5f)]
    [InlineData("pickup_ifs", 0.3f, 1.1f, 8f)]
    [InlineData("pickup_hd_coil_leaf", 0.42f, 2.4f, 8f)]
    [InlineData("pickup_hd_coil_leaf", 0.39f, 1.1f, 5f)]
    [InlineData("pickup_hd_ifs_leaf", 0.42f, 2.4f, 8f)]
    [InlineData("pickup_hd_ifs_leaf", 0.39f, 1.1f, 8f)]
    public void LedgeAtHubHeight_DoesNotThrowTheVehicle(string id, float height, float pressure, float speed)
    {
        using var world = new TestWorld();
        AddStep(world, face: -9f, height);
        var vehicle = world.Spawn(TestWorld.Load(id));
        vehicle.TirePressureTarget = pressure;
        world.Run(vehicle, 3f);
        vehicle.ToggleEngine();
        vehicle.ToggleHandbrake();
        vehicle.ToggleFourWheelDrive();
        var start = vehicle.Body.Position.Y;
        var rise = 0f;
        var climb = 0f;
        for (var step = 0; step < 600; step++)
        {
            vehicle.Controls = new VehicleControls { Drive = vehicle.ForwardSpeed < speed ? 0.7f : 0f };
            world.Run(vehicle, TestWorld.Step);
            rise = MathF.Max(rise, vehicle.Body.Position.Y - start);
            climb = MathF.Max(climb, vehicle.Body.LinearVelocity.Y);
        }

        Assert.True(climb < 2f, $"Thrown up at {climb:F1} m/s.");
        Assert.True(rise < height + 0.15f, $"Rose {rise:F2} m.");
    }

    private static void AddStep(TestWorld world, float face, float height)
    {
        const float Half = 20f;
        var back = face - 5f;
        Vector3[] vertices =
        [
            new(-Half, 0f, face), new(Half, 0f, face), new(Half, height, face), new(-Half, height, face),
            new(-Half, height, back), new(Half, height, back),
        ];

        // Counter-clockwise seen from the front: the face looks +Z, the top looks up.
        int[] indices = [0, 1, 2, 0, 2, 3, 3, 2, 5, 3, 5, 4];
        world.World.AddStaticMesh(vertices, indices);
    }
}

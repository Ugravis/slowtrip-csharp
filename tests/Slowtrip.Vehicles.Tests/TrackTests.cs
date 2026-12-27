using System.Numerics;
using Slowtrip.Vehicles.Definitions;
using Slowtrip.Vehicles.Display;
using Slowtrip.Vehicles.Simulation;
using Xunit;

namespace Slowtrip.Vehicles.Tests;

/// <summary>Vehicles on tracks.</summary>
public class TrackTests(ITestOutputHelper output)
{
    public static readonly TheoryData<string> Tracked =
        ["tracked_transport", "excavator_medium", "crawler_carrier", "crawler_carrier_bogie", "bulldozer", "crawler_fast_bogie"];

    [Theory]
    [MemberData(nameof(Tracked))]
    public void Parked_StandsAtItsHeight_ThenSleeps(string id)
    {
        using var world = new TestWorld();
        var vehicle = world.Spawn(TestWorld.Load(id));
        world.Run(vehicle, 4f);
        Assert.False(vehicle.Body.IsActive);
        Assert.InRange(vehicle.Body.Position.Y, -0.01f, 0.01f);
        Assert.InRange(Loads(vehicle), 0.99f * vehicle.Mass * Gravity, 1.01f * vehicle.Mass * Gravity);
    }

    [Theory]
    [MemberData(nameof(Tracked))]
    public void Steering_AtRest_TurnsOnTheSpot_AndStops(string id)
    {
        using var world = new TestWorld();
        var vehicle = Start(world, id);
        vehicle.Controls = new VehicleControls { Steer = 1f };
        world.Run(vehicle, 3f);
        var about = vehicle.Definition.Tracks!.Steering == TrackSteering.ClutchBrake;
        output.WriteLine($"{Yaw(vehicle)}°/s, belts {vehicle.BeltSpeed(0)} {vehicle.BeltSpeed(1)}");
        Assert.InRange(Yaw(vehicle), 12f, 1.1f * vehicle.Definition.Tracks.PivotRate);
        Assert.True(vehicle.BeltSpeed(0) > 0.3f);
        if (about)
        {
            Assert.InRange(vehicle.BeltSpeed(1), -0.05f, 0.05f); // About the braked belt.
        }
        else
        {
            Assert.InRange(vehicle.BeltSpeed(1), -1.05f * vehicle.BeltSpeed(0), -0.95f * vehicle.BeltSpeed(0));
            Assert.True(Flat(vehicle.Body.Position).Length() < 0.5f, $"{vehicle.Body.Position}");
        }

        vehicle.Controls = VehicleControls.None;
        world.Run(vehicle, 4f);
        Assert.InRange(vehicle.Body.LinearVelocity.Length(), 0f, 0.02f);
        Assert.InRange(MathF.Abs(Yaw(vehicle)), 0f, 0.2f);
    }

    [Theory]
    [InlineData("tracked_transport", 55f, 70f)]
    [InlineData("excavator_medium", 5f, 6f)]
    [InlineData("crawler_carrier", 12f, 14f)]
    [InlineData("crawler_carrier_bogie", 10f, 12f)]
    [InlineData("bulldozer", 10f, 12f)]
    [InlineData("crawler_fast_bogie", 42f, 50f)]
    public void FullThrottle_ReachesItsSpeed_Straight_ThenBrakesAndBacksUp(string id, float least, float most)
    {
        using var world = new TestWorld();
        var vehicle = Start(world, id);
        vehicle.Controls = new VehicleControls { Drive = 1f };
        world.Run(vehicle, 35f);
        Assert.InRange(vehicle.ForwardSpeed * 3.6f, least, most);
        Assert.InRange(MathF.Abs(vehicle.Body.Position.X), 0f, 0.5f);
        Assert.Equal(0f, vehicle.TotalDamageTaken);

        vehicle.Controls = new VehicleControls { Drive = -1f };
        world.Run(vehicle, 12f);
        Assert.True(vehicle.ForwardSpeed < -1f, $"{vehicle.ForwardSpeed}");
    }

    [Theory]
    [MemberData(nameof(Tracked))]
    public void Turning_AtSpeed_StaysUpright_AndBackingUp_TurnsAsACarDoes(string id)
    {
        using var world = new TestWorld();
        var vehicle = Start(world, id);
        vehicle.Controls = new VehicleControls { Drive = 1f };
        world.Run(vehicle, 15f);
        vehicle.Controls = new VehicleControls { Drive = 1f, Steer = 1f };
        world.Run(vehicle, 3f);
        vehicle.Attitude(out _, out var roll);
        Assert.True(Yaw(vehicle) > 5f, $"{Yaw(vehicle)}°/s");
        Assert.InRange(MathF.Abs(roll), 0f, 0.09f);

        vehicle.Controls = VehicleControls.None;
        world.Run(vehicle, 1f);
        vehicle.Controls = new VehicleControls { Drive = -1f };
        world.Run(vehicle, 12f);
        vehicle.Controls = new VehicleControls { Drive = -0.6f, Steer = 1f };
        world.Run(vehicle, 2f);
        Assert.True(vehicle.ForwardSpeed < 0f);
        Assert.True(Yaw(vehicle) < -3f, $"{Yaw(vehicle)}°/s");
    }

    [Theory]
    [MemberData(nameof(Tracked))]
    public void Slope_IsClimbed_AndHeld(string id)
    {
        using var world = new TestWorld(25f);
        var vehicle = world.Spawn(TestWorld.Load(id));
        world.Run(vehicle, 4f);
        Assert.InRange(MathF.Abs(TestWorld.Progress(vehicle)), 0f, 0.1f);
        Drive(vehicle);
        vehicle.ToggleLowRange();
        vehicle.Controls = new VehicleControls { Drive = 1f };
        world.Run(vehicle, 10f);
        output.WriteLine($"{TestWorld.Progress(vehicle)} m, {vehicle.ForwardSpeed} m/s");
        Assert.True(TestWorld.Progress(vehicle) > 5f, $"{TestWorld.Progress(vehicle)} m");

        vehicle.Controls = VehicleControls.None;
        world.Run(vehicle, 5f);
        var held = TestWorld.Progress(vehicle);
        world.Run(vehicle, 5f);
        Assert.InRange(TestWorld.Progress(vehicle) - held, -0.1f, 0.1f);
    }

    /// <summary>The wheels at the front of the belts climb what the road wheels would only run into.</summary>
    [Theory]
    [MemberData(nameof(Tracked))]
    public void Step_LowerThanTheFrontWheel_IsClimbed(string id)
    {
        using var world = new TestWorld();
        var height = MathF.Min(TestWorld.Load(id).Tracks!.Front.Height - 0.1f, 0.45f);
        const float At = -6f;
        Vector3[] corners = [new(-6f, 0f, At), new(6f, 0f, At), new(-6f, height, At), new(6f, height, At), new(-6f, height, At - 40f), new(6f, height, At - 40f)];
        world.World.AddStaticMesh(corners, [0, 1, 2, 2, 1, 3, 2, 3, 4, 4, 3, 5]);
        var vehicle = Start(world, id);
        vehicle.Controls = new VehicleControls { Drive = 0.6f };
        var (highest, steepest) = (0f, 0f);
        for (var i = 0; i < 300 && vehicle.Body.Position.Z > At - 7f; i++)
        {
            world.Run(vehicle, 0.1f);
            highest = MathF.Max(highest, vehicle.Body.Position.Y);
            vehicle.Attitude(out var pitch, out _);
            steepest = MathF.Max(steepest, MathF.Abs(pitch));
        }

        output.WriteLine($"z {vehicle.Body.Position.Z}, highest {highest}, pitch {steepest * 57.3f}, damage {vehicle.TotalDamageTaken}");
        Assert.True(vehicle.Body.Position.Z < At - 6f, $"z {vehicle.Body.Position.Z}, highest {highest}");
        Assert.InRange(highest, height - 0.05f, height + 0.5f);
        Assert.InRange(steepest, 0f, 0.5f);
    }

    /// <summary>As drawn, the belts pass over a rock they roll on, not through it.</summary>
    [Theory]
    [InlineData("crawler_carrier_bogie")]
    [InlineData("tracked_transport")]
    [InlineData("excavator_medium")]
    public void Rock_StaysUnderTheBelts(string id)
    {
        const float Height = 0.18f;
        const float Half = 0.2f;
        const float At = -5f;
        using var world = new TestWorld();
        Vector3[] corners = [new(-3f, 0f, At + Half), new(3f, 0f, At + Half), new(-3f, Height, At), new(3f, Height, At), new(-3f, 0f, At - Half), new(3f, 0f, At - Half)];
        world.World.AddStaticMesh(corners, [0, 1, 2, 2, 1, 3, 2, 3, 4, 4, 3, 5]);
        var definition = TestWorld.Load(id);
        var vehicle = Start(world, id);
        vehicle.Controls = new VehicleControls { Drive = 0.4f };
        var wheels = new WheelPose[definition.WheelCount];
        var circles = new TrackCircle[TrackPath.MostCircles];
        var contacts = new Vector2[TrackPath.MostContacts];
        var points = new Vector2[TrackPath.MostPoints];
        var (deepest, over) = (0f, 0);
        for (var i = 0; i < 1200 && vehicle.Body.Position.Z > At - 4f; i++)
        {
            world.Run(vehicle, 1f / 60f);
            vehicle.Interpolate(1f, out _, out _, wheels);
            var count = TrackPath.Circles(definition, 0, wheels, 0f, circles);
            count = TrackPath.AddContacts(definition, circles, count, contacts.AsSpan(0, vehicle.BeltContacts(0, 1f, contacts)));
            var line = points.AsSpan(0, TrackPath.Build(circles.AsSpan(0, count), definition.Tracks!.BeltThickness, points));
            var top = vehicle.ToLocal(new Vector3(0f, Height, At));
            for (var k = 0; k < line.Length; k++)
            {
                var (a, b) = (line[k], line[(k + 1) % line.Length]);
                if (a.X > -top.Z && b.X <= -top.Z && MathF.Abs(top.Z) < definition.Axles[0].Forward) // Backwards: the run on the ground.
                {
                    deepest = MathF.Max(deepest, top.Y - float.Lerp(a.Y, b.Y, (a.X + top.Z) / (a.X - b.X)));
                    over++;
                }
            }
        }

        output.WriteLine($"{deepest} m, {over} frames");
        Assert.True(over > 30, $"{over}");
        Assert.InRange(deepest, 0f, 0.05f);
    }

    /// <summary>A post stops the belts, however hard they push, and neither gets into the other.</summary>
    [Theory]
    [MemberData(nameof(Tracked))]
    public void Post_StopsTheBelts(string id)
    {
        const float Radius = 0.25f;
        const int Sides = 16;
        foreach (var way in (ReadOnlySpan<float>)[1f, -1f])
        {
            using var world = new TestWorld();
            var definition = TestWorld.Load(id);
            var tracks = definition.Tracks!;
            var end = way > 0f ? tracks.Front : tracks.Rear;
            var foot = new Vector3(definition.Axles[0].Track * 0.5f, 0f, -way * 6f);
            var corners = new Vector3[Sides * 2];
            var indices = new List<int>();
            for (var i = 0; i < Sides; i++)
            {
                corners[i * 2] = Round(MathF.Tau * i / Sides, 0f);
                corners[(i * 2) + 1] = corners[i * 2] + Vector3.UnitY;
                var (a, b) = (i * 2, (i + 1) % Sides * 2);
                indices.AddRange([a, a + 1, b, b, a + 1, b + 1]);
            }

            world.World.AddStaticMesh(corners, indices.ToArray());
            var vehicle = Start(world, id);
            vehicle.Controls = new VehicleControls { Drive = way };
            var deepest = 0f;
            for (var i = 0; i < 160; i++)
            {
                world.Run(vehicle, 0.05f);
                for (var k = 0; k < 64; k++)
                {
                    var at = vehicle.ToLocal(Round(MathF.Tau * k / 64f, end.Height));
                    if (MathF.Abs(at.X - foot.X) < (tracks.BeltWidth * 0.5f) - 0.03f)
                    {
                        deepest = MathF.Max(deepest, (way * (at.Z + end.Forward)) + end.Radius + tracks.BeltThickness);
                    }
                }
            }

            output.WriteLine($"{way}: {deepest} m");
            Assert.InRange(deepest, 0f, 0.05f);
            Assert.True(MathF.Abs(vehicle.Body.Position.Z) > 1.5f);

            Vector3 Round(float angle, float height) => foot + new Vector3(MathF.Cos(angle) * Radius, height, MathF.Sin(angle) * Radius);
        }
    }

    [Theory]
    [InlineData("tracked_transport", 9f)]
    [InlineData("crawler_fast_bogie", 8f)]
    [InlineData("crawler_carrier", 2f)]
    [InlineData("crawler_carrier_bogie", 2f)]
    [InlineData("excavator_medium", 2f)]
    [InlineData("bulldozer", 2.5f)]
    public void OffThePedals_StopsSoon(string id, float most)
    {
        using var world = new TestWorld();
        var vehicle = Start(world, id);
        vehicle.Controls = new VehicleControls { Drive = 1f };
        world.Run(vehicle, 20f);
        vehicle.Controls = VehicleControls.None;
        world.Run(vehicle, most);
        Assert.InRange(vehicle.ForwardSpeed, -0.1f, 0.3f);
    }

    /// <summary>A ditch without a bottom, a quarter as wide as the belt on the ground is long.</summary>
    [Theory]
    [MemberData(nameof(Tracked))]
    public void Ditch_IsCrossed(string id)
    {
        var definition = TestWorld.Load(id);
        var width = definition.Wheelbase / 4f;
        var from = -definition.Wheelbase - 1f;
        using var world = new TestWorld(0f, [new GroundHole(-5f, 5f, from - width, from)]);
        var vehicle = Start(world, id);
        vehicle.Controls = new VehicleControls { Drive = 0.5f };
        var lowest = 0f;
        for (var i = 0; i < 200 && vehicle.Body.Position.Z > from - width - 5f; i++)
        {
            world.Run(vehicle, 0.1f);
            lowest = MathF.Min(lowest, vehicle.Body.Position.Y);
        }

        output.WriteLine($"z {vehicle.Body.Position.Z}, lowest {lowest}");
        Assert.True(vehicle.Body.Position.Z < from - width - 4f, $"{vehicle.Body.Position.Z}");
        Assert.InRange(lowest, -0.25f, 0.01f);
    }

    /// <summary>A plank under the front of the left belt: frames that rock share the load better than fixed ones.</summary>
    [Fact]
    public void TrackFrames_Rock_OneAgainstTheOther()
    {
        using var world = new TestWorld();
        var definition = TestWorld.Load("bulldozer");
        var rocking = OnPlank(world, definition, 0f);
        var stiff = OnPlank(world, definition with { Tracks = definition.Tracks! with { Frames = null } }, 40f);
        rocking.Attitude(out _, out var roll);
        stiff.Attitude(out _, out var stiffRoll);
        output.WriteLine($"swing {rocking.InterpolateFrames(1f)}, roll {roll} against {stiffRoll}");
        Assert.True(rocking.InterpolateFrames(1f) > 0.005f, $"{rocking.InterpolateFrames(1f)}");
        Assert.True(MathF.Abs(roll) < 0.8f * MathF.Abs(stiffRoll), $"{roll} {stiffRoll}");

        static Vehicle OnPlank(TestWorld world, VehicleDefinition d, float x)
        {
            const float Height = 0.06f;
            Vector3[] corners = [new(x - 2f, Height, -2.4f), new(x - 0.3f, Height, -2.4f), new(x - 2f, Height, -0.3f), new(x - 0.3f, Height, -0.3f)];
            world.World.AddStaticMesh(corners, [0, 2, 1, 1, 2, 3]);
            var vehicle = new Vehicle(d, world.World, new Vector3(x, 0.15f, 0f), Quaternion.Identity);
            world.Run(vehicle, 5f);
            return vehicle;
        }
    }

    /// <summary>The two road wheels of a beam carry the same, whatever is under one of them.</summary>
    [Fact]
    public void TrackBogie_SharesItsLoad()
    {
        using var world = new TestWorld();
        var definition = TestWorld.Load("crawler_carrier_bogie");
        var middle = -definition.Axles[2].Forward;
        Vector3[] corners = [new(-3f, 0.03f, middle - 0.15f), new(3f, 0.03f, middle - 0.15f), new(-3f, 0.03f, middle + 0.15f), new(3f, 0.03f, middle + 0.15f)];
        world.World.AddStaticMesh(corners, [0, 2, 1, 1, 2, 3]);
        var vehicle = world.Spawn(definition);
        world.Run(vehicle, 5f);
        var (lifted, other) = (vehicle.Wheels[4], vehicle.Wheels[6]);
        output.WriteLine($"{lifted.Compression} {lifted.Load} / {other.Compression} {other.Load}");
        Assert.True(lifted.Compression > other.Compression + 0.02f);
        Assert.InRange(lifted.Load / other.Load, 0.8f, 1.25f);
    }

    /// <summary>The frames settle: both belts carry the same, step after step, on the flat and after a jolt.</summary>
    [Fact]
    public void TrackFrames_DoNotFlutter()
    {
        using var world = new TestWorld();
        Vector3[] corners = [new(-4f, 0.08f, -5f), new(0f, 0.08f, -5f), new(-4f, 0.08f, -4.6f), new(0f, 0.08f, -4.6f)];
        world.World.AddStaticMesh(corners, [0, 2, 1, 1, 2, 3]);
        var vehicle = Start(world, "bulldozer");
        vehicle.Controls = new VehicleControls { Drive = 1f };
        world.Run(vehicle, 7f); // Well past the plank.
        Assert.True(vehicle.Body.Position.Z < -9f);
        for (var i = 0; i < 120; i++)
        {
            world.Run(vehicle, TestWorld.Step);
            var (left, right) = (0f, 0f);
            for (var w = 0; w < vehicle.Wheels.Length; w += 2)
            {
                left += vehicle.Wheels[w].Load;
                right += vehicle.Wheels[w + 1].Load;
            }

            Assert.InRange(left / right, 0.95f, 1.05f);
            Assert.InRange(vehicle.InterpolateFrames(1f), -0.001f, 0.001f);
        }
    }

    [Fact]
    public void LowRange_IsSlower_AndPullsHarder()
    {
        using var world = new TestWorld();
        var vehicle = Start(world, "excavator_medium");
        vehicle.ToggleLowRange();
        vehicle.Controls = new VehicleControls { Drive = 1f };
        world.Run(vehicle, 10f);
        Assert.True(vehicle.LowRange);
        Assert.InRange(vehicle.ForwardSpeed * 3.6f, 2.9f, 3.6f);
    }

    [Fact]
    public void Handbrake_HoldsAgainstTheThrottleAndTheSteering()
    {
        using var world = new TestWorld();
        foreach (var row in Tracked)
        {
            var vehicle = world.Spawn(TestWorld.Load(row.Data), 20f * _spawned++);
            vehicle.Unfreeze();
            vehicle.ToggleEngine();
            var from = vehicle.Body.Position;
            vehicle.Controls = new VehicleControls { Drive = 1f, Steer = 1f };
            world.Run(vehicle, 3f);
            Assert.InRange(Vector3.Distance(Flat(vehicle.Body.Position), Flat(from)), 0f, 0.05f);
        }
    }

    [Fact]
    public void Driving_AllocatesNothing()
    {
        using var world = new TestWorld();
        foreach (var row in Tracked)
        {
            var vehicle = Start(world, row.Data, 20f * _spawned++);
            vehicle.Controls = new VehicleControls { Drive = 1f, Steer = 0.5f };
            world.Run(vehicle, 1f);
            Allocations.AssertNone(() => world.Run(vehicle, 0.5f));
        }
    }

    [Theory]
    [InlineData("\"steering\": \"CounterRotation\"", "\"steering\": \"Differential\"")]
    [InlineData("\"sprocket\": \"Rear\"", "\"sprocket\": \"Top\"")]
    [InlineData("\"hullBottom\": 0.42", "\"hullBottom\": 1.45")]
    [InlineData("\"driftAngle\": 0", "\"driftAngle\": 20")]
    [InlineData("\"kind\": \"Rigid\"", "\"kind\": \"SolidAxle\", \"springTrack\": 1")]
    [InlineData("\"tracks\"", "\"ignored\"")]
    public void Parse_WrongTracks_Throws(string right, string wrong)
    {
        var json = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Vehicles", "excavator_medium.json"));
        Assert.Contains(right, json, StringComparison.Ordinal);
        Assert.Throws<InvalidDataException>(() => VehicleDefinitionLoader.Parse(System.Text.Encoding.UTF8.GetBytes(json.Replace(right, wrong, StringComparison.Ordinal))));
    }

    /// <summary>Off the pedal, stopping included, it goes on turning the way it did: it does not swing back.</summary>
    [Theory]
    [MemberData(nameof(Tracked))]
    public void ReversingTurn_OffThePedal_KeepsItsWay(string id)
    {
        using var world = new TestWorld();
        var vehicle = Start(world, id);
        vehicle.Controls = new VehicleControls { Drive = -1f, Steer = 1f };
        world.Run(vehicle, 5f);
        Assert.True(Yaw(vehicle) < -3f, $"{Yaw(vehicle)}°/s");
        vehicle.Controls = new VehicleControls { Steer = 1f };
        for (var i = 0; i < 25; i++)
        {
            world.Run(vehicle, 0.2f);
            Assert.True(Yaw(vehicle) < 0f, $"{Yaw(vehicle)}°/s after {i * 0.2f} s");
        }

        vehicle.Controls = VehicleControls.None; // Stopped, it steers as it last went...
        world.Run(vehicle, 3f);
        vehicle.Controls = new VehicleControls { Steer = 1f };
        world.Run(vehicle, 3f);
        Assert.True(Yaw(vehicle) < -3f, $"{Yaw(vehicle)}°/s");

        vehicle.Controls = new VehicleControls { Drive = 1f }; // ...so the other way once it has gone forward...
        world.Run(vehicle, 3f);
        vehicle.Controls = VehicleControls.None;
        world.Run(vehicle, 5f);
        vehicle.Controls = new VehicleControls { Steer = 1f };
        world.Run(vehicle, 3f);
        Assert.True(Yaw(vehicle) > 3f, $"{Yaw(vehicle)}°/s");

        vehicle.Controls = new VehicleControls { Drive = -1f }; // ...or once its engine has stopped.
        world.Run(vehicle, 4f);
        vehicle.Controls = VehicleControls.None;
        vehicle.ToggleEngine();
        world.Run(vehicle, 5f);
        vehicle.ToggleEngine();
        vehicle.Controls = new VehicleControls { Steer = 1f };
        world.Run(vehicle, 3f);
        Assert.True(Yaw(vehicle) > 3f, $"{Yaw(vehicle)}°/s");
    }

    [Theory]
    [MemberData(nameof(Tracked))]
    public void Braking_HardlyRocksTheBody(string id)
    {
        using var world = new TestWorld();
        var vehicle = Start(world, id);
        vehicle.Attitude(out var rest, out _);
        vehicle.Controls = new VehicleControls { Drive = 1f };
        world.Run(vehicle, 8f);
        var (most, last, way, extreme, swings) = (0f, rest, 0, rest, 0);
        for (var i = 0; i < 800; i++)
        {
            vehicle.Controls = new VehicleControls { Drive = vehicle.ForwardSpeed > 0.3f ? -1f : 0f };
            world.Run(vehicle, TestWorld.Step);
            vehicle.Attitude(out var pitch, out _);
            most = MathF.Max(most, MathF.Abs(pitch - rest));
            var turn = MathF.Sign(pitch - last);
            if (turn != 0 && way != 0 && turn != way && MathF.Abs(last - extreme) > 0.3f * MathF.PI / 180f) // Seen.
            {
                swings++;
                extreme = last;
            }

            way = turn != 0 ? turn : way;
            last = pitch;
        }

        output.WriteLine($"{most * 180f / MathF.PI}°, {swings} swings");
        Assert.InRange(most * 180f / MathF.PI, 0f, 3f);
        Assert.InRange(swings, 0, 3);
    }

    /// <summary>L/min: at work up a slope they drink several times what they do on the flat, and that far more than idling.</summary>
    [Theory]
    [MemberData(nameof(Tracked))]
    public void Fuel_GoesWithTheWork(string id)
    {
        using var world = new TestWorld();
        var vehicle = Start(world, id);
        world.Run(vehicle, 2f);
        var idle = vehicle.FuelRate;
        vehicle.Controls = new VehicleControls { Drive = 1f };
        world.Run(vehicle, 25f);
        var flat = vehicle.FuelRate;

        using var hill = new TestWorld(20f);
        vehicle = Start(hill, id);
        vehicle.ToggleLowRange();
        vehicle.Controls = new VehicleControls { Drive = 1f };
        hill.Run(vehicle, 6f);
        output.WriteLine($"idle {idle}, flat {flat}, slope {vehicle.FuelRate} L/min");
        Assert.InRange(flat, 4f * idle, 6f);
        Assert.InRange(vehicle.FuelRate, 2f, 6f);
        Assert.InRange(vehicle.Definition.Fuel.Capacity / flat, 60f, 400f); // Minutes.
    }

    [Theory]
    [MemberData(nameof(Tracked))]
    public void TowPoints_OnEverySide_OnTheMiddleAtBothEnds(string id)
    {
        var points = TestWorld.Load(id).TowPoints;
        Assert.Equal(Enum.GetValues<VehicleSide>(), points.Select(p => p.Side).Order());
        Assert.All(points, p => Assert.True(p.Side is VehicleSide.Left or VehicleSide.Right || p.Offset == 0f));
    }

    /// <summary>On foot, one gets out clear of the belts, and runs into them.</summary>
    [Theory]
    [MemberData(nameof(Tracked))]
    public void OnFoot_BeltsAreInTheWay_AndTheExitClearOfThem(string id)
    {
        const float Clearance = 0.5f;
        using var world = new TestWorld();
        var vehicle = Start(world, id);
        var turns = vehicle.Definition.Turret is { CarriesBody: true } ? 12 : 1;
        for (var i = 0; i < turns; i++)
        {
            if (turns > 1)
            {
                vehicle.Turret!.Toggle();
                vehicle.Controls = new VehicleControls { Swing = 1f };
                world.Run(vehicle, 0.8f);
                vehicle.Controls = VehicleControls.None;
                world.Run(vehicle, 1.5f);
                vehicle.Turret.Toggle();
            }

            var exit = vehicle.DriverExitPoint(Clearance) + (0.9f * Vector3.UnitY);
            Assert.True(new Vector2(exit.X, exit.Z).Length() < 4f);
            foreach (var box in vehicle.WalkColliders)
            {
                var at = Vector3.Transform(exit - box.Center, Quaternion.Conjugate(box.Rotation));
                Assert.True(Vector3.Distance(at, Vector3.Clamp(at, -box.HalfExtents, box.HalfExtents)) > 0.35f, $"turned {vehicle.Turret?.Angle}: {exit} in {box}");
            }
        }

        var beltX = vehicle.Definition.Axles[0].Track * 0.5f;
        foreach (var side in (float[])[-1f, 1f])
        {
            Assert.Contains(vehicle.WalkColliders.ToArray(), b => MathF.Abs(b.Center.X - (side * beltX)) < 0.01f && b.Center.Y - b.HalfExtents.Y < 0.01f);
        }
    }

    /// <summary>On flat ground nothing bends a belt between its road wheels: its links would tip and jerk as each wheel goes over them.</summary>
    [Theory]
    [MemberData(nameof(Tracked))]
    public void Belt_RollingOnTheFlat_LiesFlat(string id)
    {
        using var world = new TestWorld();
        var vehicle = Start(world, id);
        var d = vehicle.Definition;
        var wheels = new WheelPose[d.WheelCount];
        var circles = new TrackCircle[TrackPath.MostCircles];
        var contacts = new Vector2[TrackPath.MostContacts];
        vehicle.Controls = new VehicleControls { Drive = 0.6f };
        world.Run(vehicle, 4f);
        for (var i = 0; i < 100; i++)
        {
            world.Run(vehicle, 2f * TestWorld.Step);
            vehicle.Interpolate(0.4f, out _, out _, wheels);
            for (var side = 0; side < 2; side++)
            {
                var count = TrackPath.Circles(d, side, wheels, vehicle.InterpolateFrames(0.4f), circles);
                Assert.Equal(count, TrackPath.AddContacts(d, circles, count, contacts.AsSpan(0, vehicle.BeltContacts(side, 0.4f, contacts))));
            }
        }
    }

    /// <summary>What drives them is inside the body or the hull, clear of the belts and of each other.</summary>
    [Theory]
    [MemberData(nameof(Tracked))]
    public void Mechanics_FitInTheBody_ClearOfTheBelts(string id)
    {
        var d = TestWorld.Load(id);
        var layout = new DrivetrainLayout(d);
        var tracks = d.Tracks!;
        Assert.Null(layout.Sump); // The engine is one block.
        var seat = d.Driver.Hip;
        var stand = d.Driver.SeatBase ?? d.Driver.FloorHeight;
        List<(string Name, PartBox Box)> parts = [("seat", new(new Vector3(seat.X, (stand + seat.Y) * 0.5f, seat.Z), new Vector3(0.2f, (seat.Y - stand) * 0.5f, 0.2f))), ("engine", layout.Engine), ("gearbox", layout.Gearbox), ("battery", new(d.Engine.Battery.Position, d.Engine.Battery.HalfExtents))];
        parts.AddRange(d.Fuel.Tanks.Select(t => ("fuel tank", new PartBox(t.Position, t.HalfExtents))));
        if (layout.Tracks!.OilTank is { } oil)
        {
            parts.Add(("oil tank", oil));
        }

        if (layout.Tracks.SteeringUnit is { } unit)
        {
            parts.Add(("steering unit", unit));
        }

        var wrong = new List<string>();
        for (var i = 0; i < parts.Count; i++)
        {
            for (var j = i + 1; j < parts.Count; j++)
            {
                if (Meet(parts[i].Box, parts[j].Box))
                {
                    wrong.Add($"{parts[i].Name} in {parts[j].Name}");
                }
            }
        }

        parts.Add(("bay", new(d.Engine.Bay.Position, d.Engine.Bay.HalfExtents)));
        foreach (var hose in layout.Tracks.Hoses)
        {
            for (var i = 0; hose != null && i + 1 < hose.Length; i++)
            {
                var way = Vector3.Abs(hose[i + 1] - hose[i]);
                if (way.X + way.Y + way.Z - MathF.Max(way.X, MathF.Max(way.Y, way.Z)) > 1e-4f || way.Length() < 0.03f)
                {
                    wrong.Add($"hose run aslant or tiny: {hose[i]} {hose[i + 1]}");
                }

                parts.Add(("hose", new((hose[i] + hose[i + 1]) * 0.5f, (way * 0.5f) + new Vector3(TrackDrivetrain.HoseRadius))));
            }
        }

        var c = d.Chassis;
        List<PartBox> shells =
        [
            Around(0f, c.Width, c.CollisionBottom, c.BeltHeight, c.BodyForward, c.Length),
            Around(c.CabOffset, 2f * d.CabHalfWidth, c.BeltHeight, c.Height, c.BodyForward + c.CabForward, c.CabLength),
            Around(0f, d.Hull!.Width, d.Hull.Bottom, c.CollisionBottom, d.Hull.Forward, d.Hull.Length),
            .. c.Boxes.Select(b => Around(b.Offset, b.Width, b.Bottom, b.Top, b.Forward, b.Length)),
        ];
        foreach (var (name, box) in parts)
        {
            foreach (var way in (float[])[-1f, 1f])
            {
                var belt = Around(way * d.Axles[0].Track * 0.5f, tracks.BeltWidth, 0f, tracks.Highest, d.MiddleForward, 20f);
                if (Meet(box, belt))
                {
                    wrong.Add($"{name} in a belt: {box.Min}..{box.Max}");
                }
            }

            for (var corner = 0; corner < 8; corner++)
            {
                var at = box.Center + (box.HalfExtents * 0.98f * new Vector3((corner & 1) - 0.5f, ((corner >> 1) & 1) - 0.5f, (corner >> 2) - 0.5f) * 2f);
                if (!shells.Exists(s => Vector3.Clamp(at, s.Min, s.Max) == at))
                {
                    wrong.Add($"{name} out of the body at {at}");
                }
            }
        }

        Assert.True(wrong.Count == 0, string.Join('\n', wrong));

        static bool Meet(PartBox a, PartBox b)
        {
            var deep = Vector3.Min(a.Max, b.Max) - Vector3.Max(a.Min, b.Min);
            return MathF.Min(deep.X, MathF.Min(deep.Y, deep.Z)) > 1e-3f;
        }

        static PartBox Around(float offset, float width, float bottom, float top, float forward, float length) =>
            new(new Vector3(offset, (bottom + top) * 0.5f, -forward), new Vector3(width, top - bottom, length) * 0.5f);
    }

    private const float Gravity = 9.81f;

    private int _spawned;

    private static Vehicle Start(TestWorld world, string id, float x = 0f)
    {
        var vehicle = world.Spawn(TestWorld.Load(id), x);
        Drive(vehicle);
        world.Run(vehicle, 1f);
        return vehicle;
    }

    private static Vector3 Flat(Vector3 at) => at with { Y = 0f };

    private static void Drive(Vehicle v)
    {
        v.Unfreeze();
        v.ToggleEngine();
        v.HandbrakeEngaged = false;
    }

    private static float Loads(Vehicle v)
    {
        var sum = 0f;
        foreach (ref readonly var w in v.Wheels)
        {
            sum += w.Load;
        }

        return sum;
    }

    /// <summary>Degrees per second, positive to the right.</summary>
    private static float Yaw(Vehicle v) => -v.Body.AngularVelocity.Y * 180f / MathF.PI;
}

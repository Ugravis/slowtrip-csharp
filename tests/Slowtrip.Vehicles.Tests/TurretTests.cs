using System.Numerics;
using Slowtrip.Vehicles.Definitions;
using Slowtrip.Vehicles.Display;
using Slowtrip.Vehicles.Simulation;
using Xunit;

namespace Slowtrip.Vehicles.Tests;

public class TurretTests
{
    private const float Degrees = MathF.PI / 180f;
    private static readonly Turret.Clear Free = _ => true;

    private static Turret Create(TurretMode mode) => new(new TurretDefinition { Mode = mode });

    private static void Run(Turret turret, float? view, float swing, float seconds, Turret.Clear? clear = null)
    {
        for (var i = 0; i < seconds / TestWorld.Step; i++)
        {
            turret.Step(view, swing, clear ?? Free, TestWorld.Step);
        }
    }

    [Fact]
    public void View_IsFollowed_WithALag_ThenReached()
    {
        var turret = Create(TurretMode.View);
        Run(turret, 90f * Degrees, 0f, 0.5f);
        Assert.InRange(turret.Angle, 5f * Degrees, 25f * Degrees); // Still getting up to speed.
        Run(turret, 90f * Degrees, 0f, 4f);
        Assert.Equal(90f * Degrees, turret.Angle, 0.01f);
        Assert.False(turret.Moving);
    }

    [Fact]
    public void View_PastStraightBehind_TakesTheShortWay_WithoutAJump()
    {
        var turret = Create(TurretMode.View);
        Run(turret, 170f * Degrees, 0f, 6f);
        for (var i = 0; i < 240; i++)
        {
            turret.Step(-170f * Degrees, 0f, Free, TestWorld.Step);
            Assert.True(MathF.Abs(turret.Angle) > 165f * Degrees, $"{turret.Angle / Degrees}°");
            Assert.InRange(MathF.Abs(turret.Interpolate(0f) - turret.Interpolate(1f)), 0f, 0.02f);
        }

        Assert.Equal(-170f * Degrees, turret.Angle, 0.01f);
    }

    [Fact]
    public void Locked_HoldsWhereItIs_UntilUnlocked()
    {
        var turret = Create(TurretMode.View);
        Run(turret, 40f * Degrees, 0f, 4f);
        turret.Toggle();
        Assert.True(turret.Locked);
        Run(turret, -90f * Degrees, 1f, 4f);
        Assert.Equal(40f * Degrees, turret.Angle, 0.01f);
        turret.Toggle();
        Run(turret, -90f * Degrees, 0f, 5f);
        Assert.Equal(-90f * Degrees, turret.Angle, 0.01f);
    }

    [Fact]
    public void Keys_TurnIt_InWorkModeOnly()
    {
        var turret = Create(TurretMode.Work);
        Run(turret, 1f, 1f, 2f);
        Assert.Equal(0f, turret.Angle);
        turret.Toggle();
        Assert.True(turret.Working);
        Run(turret, 1f, 1f, 1.5f);
        Assert.InRange(turret.Angle, 50f * Degrees, 80f * Degrees);
        turret.Leave();
        Assert.False(turret.Working || turret.Moving);
    }

    [Fact]
    public void Obstacle_StopsIt()
    {
        var turret = Create(TurretMode.View);
        Run(turret, 90f * Degrees, 0f, 4f, angle => angle < 30f * Degrees);
        Assert.InRange(turret.Angle, 25f * Degrees, 30f * Degrees);
    }

    [Fact]
    public void Transport_TurretFollowsTheHeading_WhileTheHullTurns()
    {
        using var world = new TestWorld();
        var vehicle = Start(world, "tracked_transport");
        vehicle.ToggleEngine(); // It takes the engine, and does not start it.
        vehicle.Controls = new VehicleControls { Aims = true, Aim = 1f };
        world.Run(vehicle, 3f);
        Assert.False(vehicle.EngineRunning);
        Assert.Equal(0f, vehicle.Turret!.Angle);
        vehicle.ToggleEngine();
        vehicle.Controls = new VehicleControls { Steer = 0.4f, Aims = true, Aim = 0f };
        world.Run(vehicle, 4f);
        var heading = Heading(vehicle);
        Assert.True(MathF.Abs(heading) > 20f * Degrees);
        Assert.InRange(MathF.Abs(MathF.IEEERemainder(heading + vehicle.Turret!.Angle, MathF.Tau)), 0f, 12f * Degrees); // To the north, a little late.
    }

    [Fact]
    public void Excavator_SwingsItsBody_WithItsEngineOnly_AndStopsAgainstATruck()
    {
        using var world = new TestWorld();
        var truck = world.Spawn(TestWorld.Load("truck_6x6"), 3.1f);
        world.Run(truck, 2f);
        var vehicle = Start(world, "excavator_medium");
        var turret = vehicle.Turret!;
        turret.Toggle();
        vehicle.Controls = new VehicleControls { Swing = -1f };
        world.Run(vehicle, 6f);
        Assert.InRange(turret.Angle, -60f * Degrees, -5f * Degrees); // Its front goes to the left, its counterweight to the right: against the truck.

        turret.Reset();
        vehicle.ToggleEngine();
        world.Run(vehicle, 1f);
        vehicle.Controls = new VehicleControls { Swing = 1f };
        world.Run(vehicle, 1f);
        Assert.Equal(0f, turret.Angle);
    }

    /// <summary>As the player finds it: parked between two others, engine off.</summary>
    [Fact]
    public void Excavator_Parked_TurnsAllTheWayRound_TheKeysStartingItsEngine()
    {
        using var world = new TestWorld();
        var definition = TestWorld.Load("excavator_medium");
        var slot = definition.Footprint.X;
        foreach (var x in (float[])[-slot, slot])
        {
            var other = world.Spawn(TestWorld.Load("tracked_transport"), x);
            world.Run(other, 4f);
            Assert.False(other.Body.IsActive); // Asleep: it stays there without its steps.
        }

        var vehicle = world.Spawn(definition);
        vehicle.Unfreeze();
        vehicle.Turret!.Toggle();
        vehicle.Controls = new VehicleControls { Swing = 1f };
        var (turned, last) = (0f, 0f);
        for (var i = 0; i < 1200; i++)
        {
            world.Run(vehicle, TestWorld.Step);
            turned += MathF.IEEERemainder(vehicle.Turret.Angle - last, MathF.Tau);
            last = vehicle.Turret.Angle;
        }

        Assert.True(vehicle.EngineRunning);
        Assert.True(turned > MathF.Tau, $"{turned / Degrees}°");
    }

    [Fact]
    public void Excavator_BodyTurned_ShiftsItsWeight_AndItsBoxes()
    {
        using var world = new TestWorld();
        var vehicle = Start(world, "excavator_medium");
        var (front, rear) = Ends(vehicle);
        Assert.True(rear > front);
        vehicle.Turret!.Toggle();
        vehicle.Controls = new VehicleControls { Swing = 1f };
        for (var i = 0; i < 600 && MathF.Abs(vehicle.Turret.Angle) < 170f * Degrees; i++)
        {
            world.Run(vehicle, TestWorld.Step);
        }

        vehicle.Controls = VehicleControls.None;
        world.Run(vehicle, 3f);
        (front, rear) = Ends(vehicle);
        Assert.True(front > rear, $"{front} N, {rear} N");

        // The counterweight now stands ahead: 2.6 m from the axis, where nothing was.
        var probe = world.World.CreateBoxProbe(new Vector3(0.1f));
        var ground = world.Spawn(TestWorld.Load("suv_compact"), 40f); // Nothing to leave out of the test but a vehicle far away.
        var hits = world.World.Overlaps(probe, vehicle.Body.Position + Vector3.Transform(new Vector3(0f, 1.7f, -2.5f), vehicle.Body.Rotation), vehicle.Body.Rotation, ground.Body);
        Assert.True(hits);
        vehicle.InterpolateBodywork(1f, out _, out var rotation);
        Assert.True(Vector3.Dot(Vector3.Transform(Vector3.UnitZ, rotation), Vector3.Transform(Vector3.UnitZ, vehicle.Body.Rotation)) < -0.9f);
    }

    [Theory]
    [InlineData("tracked_transport")]
    [InlineData("excavator_medium")]
    public void Turning_AllocatesNothing(string id)
    {
        using var world = new TestWorld();
        var vehicle = Start(world, id);
        if (vehicle.Turret!.Definition.Mode == TurretMode.Work)
        {
            vehicle.Turret.Toggle();
        }

        var aim = 0f;
        world.Run(vehicle, 1f);
        Allocations.AssertNone(() =>
        {
            for (var i = 0; i < 60; i++)
            {
                aim += 0.01f;
                vehicle.Controls = new VehicleControls { Aims = true, Aim = aim + 1f, Swing = 1f };
                world.Run(vehicle, TestWorld.Step);
            }

            Assert.True(vehicle.Turret.Moving);
        });
    }

    [Theory]
    [InlineData("tracked_transport", "\"rate\": 70", "\"rate\": 0")]
    [InlineData("tracked_transport", "\"mode\": \"View\"", "\"mode\": \"View\", \"carriesBody\": true")]
    [InlineData("excavator_medium", "\"carriesBody\": true", "\"carriesBody\": false")]
    public void Parse_WrongTurret_Throws(string id, string right, string wrong)
    {
        var json = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Vehicles", id + ".json"));
        Assert.Contains(right, json, StringComparison.Ordinal);
        Assert.Throws<InvalidDataException>(() => VehicleDefinitionLoader.Parse(System.Text.Encoding.UTF8.GetBytes(json.Replace(right, wrong, StringComparison.Ordinal))));
    }

    [Fact]
    public void Blueprint_ShowsATurretOfItsOwnBoxes_AndItsHeight()
    {
        var transport = new VehicleBlueprint(TestWorld.Load("tracked_transport"));
        Assert.Equal(1, transport.CountOf(BlueprintPartKind.Turret));
        Assert.Equal(transport.Definition.Turret!.Top, transport.Size.Y);
        Assert.Equal(0, new VehicleBlueprint(TestWorld.Load("excavator_medium")).CountOf(BlueprintPartKind.Turret));
    }

    private static Vehicle Start(TestWorld world, string id)
    {
        var vehicle = world.Spawn(TestWorld.Load(id));
        vehicle.Unfreeze();
        vehicle.ToggleEngine();
        vehicle.HandbrakeEngaged = false;
        world.Run(vehicle, 1.5f);
        return vehicle;
    }

    /// <summary>Clockwise from -Z.</summary>
    private static float Heading(Vehicle vehicle)
    {
        var ahead = Vector3.Transform(-Vector3.UnitZ, vehicle.Body.Rotation);
        return MathF.Atan2(ahead.X, -ahead.Z);
    }

    private static (float Front, float Rear) Ends(Vehicle vehicle)
    {
        var wheels = vehicle.Wheels;
        return (wheels[0].Load + wheels[1].Load, wheels[^1].Load + wheels[^2].Load);
    }
}

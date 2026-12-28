using System.Numerics;
using Slowtrip.Physics;
using Slowtrip.Sim.Cargo;
using Slowtrip.Sim.Terrain;
using Slowtrip.Vehicles.Definitions;
using Slowtrip.Vehicles.Display;
using Slowtrip.Vehicles.Parking;
using Slowtrip.Vehicles.Simulation;
using Slowtrip.Vehicles.Towing;
using Xunit;

namespace Slowtrip.Vehicles.Tests;

/// <summary>Forestry machines: frames that also roll one from the other, wheel bogies, tracks over them, hydrostatic wheels, a cab that turns and stays level.</summary>
public class ForestryTests
{
    private const string Harvester = "harvester_8w";
    private const string Forwarder = "forwarder_8w";
    private const float Degrees = MathF.PI / 180f;

    private static Vehicle Start(TestWorld world, string id)
    {
        var vehicle = world.Spawn(TestWorld.Load(id));
        world.Run(vehicle, 1.5f);
        vehicle.Unfreeze();
        vehicle.ToggleEngine();
        vehicle.HandbrakeEngaged = false;
        return vehicle;
    }

    private static void Drive(TestWorld world, Vehicle vehicle, float drive, float steer, float seconds)
    {
        vehicle.Controls = new VehicleControls { Drive = drive, Steer = steer };
        world.Run(vehicle, seconds);
    }

    /// <summary>A plateau with a ramp at each end, along the way.</summary>
    private static void AddPlateau(TestWorld world, float left, float right, float near, float far, float height)
    {
        const float Ramp = 1.5f;
        const float Under = -0.05f;
        Vector3[] vertices =
        [
            new(left, height, -far), new(right, height, -far), new(left, height, -near), new(right, height, -near),
            new(left, Under, Ramp - near), new(right, Under, Ramp - near), new(left, Under, -far - Ramp), new(right, Under, -far - Ramp),
        ];
        world.World.AddStaticMesh(vertices, [0, 2, 1, 1, 2, 3, 2, 4, 3, 3, 4, 5, 6, 0, 7, 7, 0, 1]);
    }

    [Theory]
    [InlineData(Harvester)]
    [InlineData(Forwarder)]
    public void Parked_CarriesItsWeight_EvenlyOnEachBogie_AndFallsAsleep(string id)
    {
        using var world = new TestWorld();
        var vehicle = world.Spawn(TestWorld.Load(id));
        world.Run(vehicle, 8f);
        var load = 0f;
        for (var a = 0; a < 4; a += 2)
        {
            for (var side = 0; side < 2; side++)
            {
                var (front, rear) = (vehicle.Wheels[(a * 2) + side].Load, vehicle.Wheels[(a * 2) + side + 2].Load);
                Assert.Equal(front, rear, 0.02f * front);
                load += front + rear;
            }
        }

        Assert.InRange(load / (vehicle.Mass * 9.81f), 0.99f, 1.01f);
        Assert.InRange(MathF.Abs(vehicle.Body.Position.Y), 0f, 0.01f);
        Assert.True(vehicle.AtRest);
    }

    [Theory]
    [InlineData(Harvester, 21f, 7f)]
    [InlineData(Forwarder, 23f, 7.5f)]
    public void Ranges_GiveTheSpeedsOfTheRealOnes(string id, float high, float low)
    {
        using var world = new TestWorld();
        var vehicle = Start(world, id);
        Drive(world, vehicle, 1f, 0f, 12f);
        Assert.Equal(high, vehicle.ForwardSpeed * 3.6f, 0.05f * high);
        Assert.Equal(0f, vehicle.Articulation!.Angle, 0.2f * Degrees); // No snaking.
        Drive(world, vehicle, 0f, 0f, 5f);
        Assert.Equal(0f, vehicle.ForwardSpeed, 0.05f); // It stops by itself.
        vehicle.ToggleLowRange();
        Drive(world, vehicle, 1f, 0f, 8f);
        Assert.Equal(low, vehicle.ForwardSpeed * 3.6f, 0.05f * low);
        Drive(world, vehicle, -1f, 0f, 9f);
        Assert.Equal(-low, vehicle.ForwardSpeed * 3.6f, 0.05f * low);
    }

    [Theory]
    [InlineData(Harvester)]
    [InlineData(Forwarder)]
    public void Slope_IsClimbed_ThenHeldOffThePedals(string id)
    {
        using var world = new TestWorld(20f);
        var vehicle = Start(world, id);
        Drive(world, vehicle, 1f, 0f, 6f);
        Assert.True(vehicle.ForwardSpeed > 0.3f);
        Drive(world, vehicle, 0f, 0f, 3f);
        var held = vehicle.Body.Position;
        world.Run(vehicle, 2f);
        Assert.InRange(Vector3.Distance(held, vehicle.Body.Position), 0f, 0.05f);
    }

    [Theory]
    [InlineData(Harvester, 1f)]
    [InlineData(Forwarder, -1f)]
    public void Steering_FoldsUpTo44_ThenStraightens(string id, float side)
    {
        using var world = new TestWorld();
        var vehicle = Start(world, id);
        Drive(world, vehicle, 0f, side, 3f);
        Assert.Equal(44f * Degrees, vehicle.Articulation!.Angle * side, 0.5f * Degrees);
        Drive(world, vehicle, 0.4f, side, 4f);
        Assert.True(-vehicle.Body.AngularVelocity.Y * side > 0f);
        Drive(world, vehicle, 0.4f, 0f, 5f);
        Assert.Equal(0f, vehicle.Articulation.Angle, 0.3f * Degrees);
    }

    [Theory]
    [InlineData(Harvester)]
    [InlineData(Forwarder)]
    public void Frames_RollOneFromTheOther_WithOneSideOnAPlateau(string id)
    {
        using var world = new TestWorld();
        AddPlateau(world, -1.9f, -0.2f, 8f, 30f, 0.35f);
        var vehicle = Start(world, id);
        vehicle.Controls = new VehicleControls { Drive = 0.35f };
        var (least, most) = (0f, 0f);
        for (var i = 0; i < 120 * 18; i++)
        {
            world.Run(vehicle, TestWorld.Step);
            (least, most) = (MathF.Min(least, vehicle.Articulation!.Roll), MathF.Max(most, vehicle.Articulation.Roll));
        }

        // The front frame leans first, then the rear one, then the other way round as each comes down.
        Assert.InRange(most, 6f * Degrees, 17.5f * Degrees);
        Assert.InRange(least, -17.5f * Degrees, -6f * Degrees);
        Assert.Equal(0f, vehicle.Articulation!.Roll, 1.5f * Degrees);
    }

    [Fact]
    public void Roll_ShowsWhereThePhysicsPutsTheFrame()
    {
        using var world = new TestWorld();
        AddPlateau(world, -1.9f, -0.2f, 5f, 40f, 0.35f);
        var vehicle = Start(world, Forwarder);
        vehicle.Controls = new VehicleControls { Drive = 0.35f, Steer = 0.2f };
        for (var i = 0; i < 1200 && MathF.Abs(vehicle.Articulation!.Roll) < 6f * Degrees; i++)
        {
            world.Run(vehicle, TestWorld.Step);
        }

        Assert.True(MathF.Abs(vehicle.Articulation!.Roll) > 5.9f * Degrees);
        vehicle.InterpolateCargo(1f, out _, out var rotation);
        var hinged = vehicle.HingedBody!;
        Assert.InRange(MathF.Abs(Quaternion.Dot(Quaternion.Normalize(hinged.Rotation), rotation)), 0.9999f, 1.0001f);
        var wheel = vehicle.Definition.Cargo.Center;
        var shown = vehicle.InterpolatePoint(wheel, VehicleSide.Rear, 1f);
        Assert.InRange(Vector3.Distance(shown, hinged.Position + Vector3.Transform(wheel, hinged.Rotation)), 0f, 0.02f);
    }

    [Fact]
    public void Bogie_KeepsItsFourWheelsOnTheGround_OverAStep()
    {
        using var world = new TestWorld();
        AddPlateau(world, -3f, 3f, 4.9f, 30f, 0.25f); // Under the first axle only, once there.
        var vehicle = Start(world, Harvester);
        vehicle.Controls = new VehicleControls { Drive = 0.15f };
        for (var i = 0; i < 1200 && vehicle.Wheels[0].Compression - vehicle.Wheels[2].Compression < 0.15f; i++)
        {
            world.Run(vehicle, TestWorld.Step);
        }

        Assert.True(vehicle.Wheels[0].Compression - vehicle.Wheels[2].Compression >= 0.15f);
        foreach (var wheel in vehicle.Wheels)
        {
            Assert.True(wheel.InContact);
        }

        Assert.Equal(vehicle.Wheels[0].Load, vehicle.Wheels[2].Load, 0.1f * vehicle.Wheels[0].Load);
    }

    [Fact]
    public void Tracks_AreLaidStanding_WeighOnBothFrames_AndLiftTheVehicle()
    {
        using var world = new TestWorld();
        var vehicle = Start(world, Harvester);
        world.Run(vehicle, 0.5f);
        var (empty, rear) = (vehicle.Mass, vehicle.HingedBody!.Mass);
        Assert.True(vehicle.ToggleBogieTracks());
        Drive(world, vehicle, 1f, 0f, 1f);
        Assert.Equal(1f, vehicle.BogieTracks!.Lifted(vehicle.BogieTracks.Laid)); // Up first, then they grow.
        Assert.InRange(vehicle.BogieTracks.Grown(vehicle.BogieTracks.Laid), 0.01f, 0.3f);
        Drive(world, vehicle, 1f, 0f, 1.5f);
        Assert.InRange(vehicle.BogieTracks.Grown(vehicle.BogieTracks.Laid), 0.7f, 0.95f);
        Assert.Equal(0f, vehicle.ForwardSpeed, 0.05f); // The pedal waits.
        Assert.Equal(empty, vehicle.Mass);
        Drive(world, vehicle, 0f, 0f, 4f);
        Assert.True(vehicle.BogieTracks.On);
        Assert.Equal(empty + 3400f, vehicle.Mass);
        Assert.Equal(rear + 1700f, vehicle.HingedBody!.Mass);
        Assert.InRange(vehicle.Body.Position.Y, 0.05f, 0.07f); // As much as they are thick, but for what the tires give.
        Drive(world, vehicle, 1f, 0f, 3f);
        Assert.False(vehicle.ToggleBogieTracks()); // It rolls.
        Drive(world, vehicle, 0f, 0f, 4f);
        Assert.True(vehicle.ToggleBogieTracks());
        world.Run(vehicle, 6f);
        Assert.Equal(0f, vehicle.BogieTracks.Laid);
        Assert.Equal(empty, vehicle.Mass);
    }

    [Fact]
    public void Tracks_CapTheSpeed_AndBurnMoreOverTheSameWay()
    {
        var bare = FuelPerMetre(tracks: false);
        var tracked = FuelPerMetre(tracks: true);
        Assert.InRange(tracked / bare, 1.2f, 3f);

        static float FuelPerMetre(bool tracks)
        {
            using var world = new TestWorld();
            var vehicle = Start(world, Forwarder);
            vehicle.FitTracks(tracks);
            Drive(world, vehicle, tracks ? 1f : 0.45f, 0f, 6f); // About as fast.
            Assert.InRange(vehicle.ForwardSpeed * 3.6f, 8f, 10.6f);
            var (fuel, from) = (vehicle.Fuel, TestWorld.Progress(vehicle));
            world.Run(vehicle, 5f);
            return (fuel - vehicle.Fuel) / (TestWorld.Progress(vehicle) - from);
        }
    }

    [Fact]
    public void Cargo_WeighsOnTheHingedFrame()
    {
        using var world = new TestWorld();
        var vehicle = Start(world, Forwarder);
        var main = vehicle.Body.Mass;
        vehicle.Cargo.Contents[CargoKind.RockSamples] = 15000 / CargoCatalog.Of(CargoKind.RockSamples).Weight;
        Drive(world, vehicle, 0f, 0f, 3f);
        Assert.Equal(main, vehicle.Body.Mass);
        Assert.Equal(5700f + vehicle.Cargo.Contents.Weight, vehicle.HingedBody!.Mass, 1f);
        Assert.True(vehicle.Wheels[4].Load > 1.4f * vehicle.Wheels[0].Load);
        Drive(world, vehicle, 1f, 0f, 14f);
        Assert.InRange(vehicle.ForwardSpeed * 3.6f, 17f, 24f);
        Assert.Equal(0f, vehicle.Articulation!.Angle, 0.3f * Degrees);
    }

    [Theory]
    [InlineData(Harvester, 80f)]
    [InlineData(Forwarder, 145f)]
    public void Cab_StaysLevelOnABank_WhereverItPoints_AndTurnsAfterTheViewOnceUnlocked(string id, float most)
    {
        using var world = new TestWorld(9f);
        var across = Quaternion.CreateFromAxisAngle(Vector3.UnitX, world.Slope) * Quaternion.CreateFromAxisAngle(Vector3.UnitY, MathF.PI * 0.5f);
        var vehicle = new Vehicle(TestWorld.Load(id), world.World, new Vector3(0f, 0.05f, 0f), across);
        world.Run(vehicle, 1.5f);
        vehicle.Unfreeze();
        vehicle.ToggleEngine();
        world.Run(vehicle, 3f);
        Assert.InRange(CabUp(), 0.9998f, 1.0001f);
        Assert.InRange(Vector3.Transform(Vector3.UnitY, vehicle.Body.Rotation).Y, 0.98f, 0.992f); // Its frame leans.

        var ahead = Vector3.Transform(-Vector3.UnitZ, vehicle.Body.Rotation);
        vehicle.Controls = new VehicleControls { Aims = true, Aim = MathF.Atan2(ahead.X, -ahead.Z) + 3f };
        world.Run(vehicle, 1f);
        Assert.True(vehicle.Turret!.Locked);
        Assert.Equal(0f, vehicle.Turret.Angle);
        vehicle.Turret.Toggle();
        world.Run(vehicle, 6f);
        Assert.Equal(most * Degrees, vehicle.Turret.Angle, 0.5f * Degrees);
        Assert.InRange(CabUp(), 0.9998f, 1.0001f); // The ring is on the level plate.

        float CabUp()
        {
            vehicle.InterpolateBodywork(1f, out _, out var rotation);
            return Vector3.Transform(Vector3.UnitY, rotation).Y;
        }
    }

    [Theory]
    [InlineData(Harvester)]
    [InlineData(Forwarder)]
    public void AllWheelDrive_IsOnAtFirst_AndLeavesTheRearBogieAlone_OnceOff(string id)
    {
        using var world = new TestWorld();
        var vehicle = Start(world, id);
        Assert.True(vehicle.FourWheelDrive);
        vehicle.ToggleFourWheelDrive();
        Drive(world, vehicle, 1f, 0f, 1f);
        Assert.InRange(MathF.Abs(vehicle.Wheels[0].SlipVelocity), 0f, 0.02f); // Rolls along.
        Assert.True(vehicle.Wheels[4].SlipVelocity > 0.02f);
        Drive(world, vehicle, 1f, 0f, 11f);
        Assert.InRange(vehicle.ForwardSpeed * 3.6f, 19f, 25f);
    }

    [Fact]
    public void Track_CarriesTheVehicle_OnWhatStandsBetweenItsWheels()
    {
        var bare = Highest(tracks: false, out var none);
        var tracked = Highest(tracks: true, out var load);
        Assert.Equal(0f, none);
        Assert.InRange(load, 15000f, 200000f);
        Assert.True(tracked > bare + 0.1f, $"{bare} m bare, {tracked} m on tracks");

        // A block under the middle of the left front beam, clear of both of its tires.
        static float Highest(bool tracks, out float load)
        {
            using var world = new TestWorld();
            var definition = TestWorld.Load(Harvester);
            var middle = definition.SupportForward(0);
            AddBlock(world, -1.4f, -0.85f, middle + 0.03f, middle - 0.03f, 0.3f);
            var vehicle = new Vehicle(definition, world.World, new Vector3(0f, tracks ? 0.35f : 0.05f, 0f), Quaternion.Identity);
            vehicle.FitTracks(tracks);
            world.Run(vehicle, 5f);
            load = vehicle.SpanLoad(0);
            Assert.InRange(vehicle.Body.LinearVelocity.Length(), 0f, 0.02f); // Still.
            return vehicle.Body.Position.Y + Vector3.Transform(new Vector3(-1.1f, 0f, -middle), vehicle.Body.Rotation).Y;
        }
    }

    private static void AddBlock(TestWorld world, float left, float right, float ahead, float behind, float height)
    {
        Vector3[] v = [new(left, height, -ahead), new(right, height, -ahead), new(left, height, -behind), new(right, height, -behind),
            new(left, 0f, -ahead), new(right, 0f, -ahead), new(left, 0f, -behind), new(right, 0f, -behind)];
        world.World.AddStaticMesh(v, [0, 2, 1, 1, 2, 3, 2, 6, 3, 3, 6, 7, 1, 5, 0, 0, 5, 4, 0, 4, 2, 2, 4, 6, 3, 7, 1, 1, 7, 5]);
    }

    [Fact]
    public void RearWinch_PullsOnTheHingedFrame()
    {
        using var world = new TestWorld();
        var vehicle = Start(world, Harvester);
        Assert.Equal(2, vehicle.Winches.Length);
        Assert.Single(TestWorld.Load(Forwarder).Winches);
        Drive(world, vehicle, 0f, 1f, 3f);
        var rear = vehicle.Winches[1];
        Assert.InRange(Vector3.Distance(rear.Position(), vehicle.InterpolatePoint(rear.Definition.Position, VehicleSide.Rear, 1f)), 0f, 0.02f);
        Assert.True(Vector3.Distance(rear.Position(), vehicle.InterpolatePoint(rear.Definition.Position, 1f)) > 1f);
    }

    [Fact]
    public void Stepping_AllocatesNothing()
    {
        using var world = new TestWorld();
        var vehicle = Start(world, Harvester);
        vehicle.FitTracks(true);
        Drive(world, vehicle, 0.5f, 0.3f, 2f);
        var before = GC.GetAllocatedBytesForCurrentThread();
        for (var i = 0; i < 240; i++)
        {
            vehicle.Step(world.World, TestWorld.Step);
            world.World.Step(TestWorld.Step);
            vehicle.EndStep();
        }

        Assert.Equal(0, GC.GetAllocatedBytesForCurrentThread() - before);
    }

    [Theory]
    [InlineData(Harvester, true)]
    [InlineData(Forwarder, false)]
    public void Drivetrain_ReachesBothBogies_ThroughTheHinge(string id, bool engineBehind)
    {
        var definition = TestWorld.Load(id);
        var blueprint = new VehicleBlueprint(definition);
        var layout = blueprint.Layout;
        Assert.Equal(engineBehind, definition.EngineHinged);
        Assert.NotNull(layout.TransferCase);
        foreach (var shaft in (ReadOnlySpan<int>)[0, 2, layout.HingeShaft])
        {
            Assert.True(blueprint.Shafts[shaft].Radius > 0f);
        }

        var joint = blueprint.Shafts[layout.HingeShaft].End;
        Assert.InRange(Vector3.Distance(joint, definition.Articulation!.RollPivot), 0f, 1e-4f);
        Assert.InRange(Vector3.Distance(joint, blueprint.Shafts[engineBehind ? 0 : 2].Start), 0f, 1e-4f);
        Assert.Equal(engineBehind, layout.IsHinged(layout.HingeShaft));
    }

    [Theory]
    [InlineData(Harvester, 7.93f, 4.43f, 2.96f)]
    [InlineData(Forwarder, 9.82f, 4.9f, 2.956f)]
    public void Sizes_AreThoseOfTheRealOnes(string id, float length, float wheelbase, float width)
    {
        var definition = TestWorld.Load(id);
        Assert.Equal(length, definition.OverallLength, 0.02f);
        Assert.Equal(wheelbase, definition.AxleBase, 0.005f);
        Assert.Equal(width, definition.OverallWidth, 0.01f);
    }

    [Fact]
    public void TracksAtFirst_AreBackOnAReset_AndStandStill()
    {
        using var world = new TestWorld();
        var vehicle = Start(world, Forwarder);
        var empty = vehicle.Mass;
        vehicle.TracksAtFirst = true;
        vehicle.ResetState(new Vector3(0f, 0.05f, 0f), Quaternion.Identity);
        Assert.True(vehicle.BogieTracks!.On);
        Assert.False(vehicle.BogieTracks.Moving);
        world.Run(vehicle, 6f);
        Assert.Equal(empty + 3400f, vehicle.Mass);
        Assert.False(vehicle.Body.IsActive);
        Assert.Equal(0f, vehicle.Damage);
    }

    /// <summary>One strap over each side of each bogie, folded and on tracks or not: clear of every tire, both frames held.</summary>
    [Theory]
    [InlineData(Harvester, 0f, false)]
    [InlineData(Harvester, 0.3f, true)]
    [InlineData(Forwarder, -0.2f, false)]
    public void Straps_GoOverEachBogie(string id, float fold, bool tracks)
    {
        using var world = new TestWorld();
        VehicleDefinition[] vehicles = [TestWorld.Load("tractor_6x4"), TestWorld.Load(id)];
        var fleet = new VehicleFleet(world.World, vehicles, ParkingLayout.Create([new(3f, 14f), new(3f, 14f)], new Vector2(60f, 0f), 0.5f), (_, _) => 0f, [TestWorld.LoadTrailer("semi_lowbed")], ParkingLayout.Create([new(3f, 14f)], new Vector2(100f, 0f), 0.5f));
        var (load, deck) = (fleet.Vehicles[1], fleet.Trailers[0]);
        deck.Teleport(new Vector3(0f, 0.05f, 0f), Quaternion.Identity);
        Run(3f);
        var c = deck.Definition.Chassis;
        load.FitTracks(tracks);
        load.Teleport(new Vector3(0f, c.BeltHeight + 0.15f, -c.LowerForward + 0.3f), Quaternion.Identity);
        load.Fold(fold);
        Run(5f);
        Assert.Equal(StrapVerdict.Ready, fleet.ToggleStraps(deck));
        Assert.Equal(8, deck.Straps.Count);
        Span<WheelPose> wheels = stackalloc WheelPose[8];
        load.Interpolate(1f, out _, out _, wheels);
        for (var i = 0; i < 8; i += 2)
        {
            Vector3[] way = [deck.Straps[i].Floor, .. deck.Straps[i].Over!, deck.Straps[i + 1].Floor];
            var held = 0;
            for (var w = 0; w < 8; w++)
            {
                var least = float.MaxValue;
                for (var k = 0; k + 1 < way.Length; k++)
                {
                    for (var share = 0f; share <= 1f; share += 0.1f)
                    {
                        var at = load.ToLocal(deck.Body.Position + Vector3.Transform(Vector3.Lerp(way[k], way[k + 1], share), deck.Body.Rotation)) - wheels[w].Center;
                        least = MathF.Min(least, at.Length());
                    }
                }

                Assert.True(least > load.Definition.Axles[0].Wheel.Radius, $"strap {i / 2} is {least} m from the hub of wheel {w}");
                held += least < load.Definition.Axles[0].Wheel.Radius + 0.15f ? 1 : 0;
            }

            Assert.Equal(2, held);
        }

        void Run(float seconds)
        {
            for (var i = 0; i < (int)MathF.Round(seconds / TestWorld.Step); i++)
            {
                fleet.Tick(TestWorld.Step);
            }
        }
    }
}

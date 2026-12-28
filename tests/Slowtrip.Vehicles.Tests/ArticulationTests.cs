using System.Numerics;
using Slowtrip.Physics;
using Slowtrip.Sim;
using Slowtrip.Sim.Courses;
using Slowtrip.Sim.Terrain;
using Slowtrip.Vehicles.Definitions;
using Slowtrip.Vehicles.Display;
using Slowtrip.Vehicles.Parking;
using Slowtrip.Vehicles.Simulation;
using Slowtrip.Vehicles.Towing;
using Slowtrip.Vehicles.Winching;
using Xunit;

namespace Slowtrip.Vehicles.Tests;

/// <summary>Vehicles in two frames, steered by folding, and the axles that go with them: fixed and oscillating.</summary>
public class ArticulationTests
{
    private const string Loader = "loader_articulated";
    private const float Degrees = MathF.PI / 180f;

    private static Vehicle Start(TestWorld world, bool handbrake = false)
    {
        var vehicle = world.Spawn(TestWorld.Load(Loader));
        world.Run(vehicle, 2f);
        vehicle.Unfreeze();
        vehicle.ToggleEngine();
        vehicle.HandbrakeEngaged = handbrake;
        return vehicle;
    }

    private static void Drive(TestWorld world, Vehicle vehicle, float drive, float steer, float seconds)
    {
        vehicle.Controls = new VehicleControls { Drive = drive, Steer = steer };
        world.Run(vehicle, seconds);
    }

    [Fact]
    public void Parked_CarriesItsWholeWeight_AndFallsAsleep()
    {
        using var world = new TestWorld();
        var vehicle = world.Spawn(TestWorld.Load(Loader));
        world.Run(vehicle, 6f);
        var load = 0f;
        foreach (var wheel in vehicle.Wheels)
        {
            load += wheel.Load;
        }

        Assert.InRange(load / (vehicle.Mass * 9.81f), 0.99f, 1.01f);
        Assert.False(vehicle.Body.IsActive);
        Assert.True(vehicle.AtRest);
        Assert.InRange(MathF.Abs(vehicle.Articulation!.Angle), 0f, 0.1f * Degrees);
        Assert.InRange(MathF.Abs(vehicle.Body.Position.Y), 0f, 0.01f); // The ride height of the definition.
    }

    [Theory]
    [InlineData(1f)]
    [InlineData(-1f)]
    public void Steering_Standing_FoldsUpToTheLimit_AndStaysThereOnceReleased(float side)
    {
        using var world = new TestWorld();
        var vehicle = Start(world);
        Drive(world, vehicle, 0f, side, 0.8f);
        Drive(world, vehicle, 0f, 0f, 0.5f);
        var held = vehicle.Articulation!.Angle * side;
        Assert.InRange(held, 12f * Degrees, 25f * Degrees);
        Drive(world, vehicle, 0f, 0f, 5f);
        Assert.Equal(held, vehicle.Articulation.Angle * side, 0.2f * Degrees);
        Drive(world, vehicle, 0f, side, 3f);
        Assert.Equal(40f * Degrees, vehicle.Articulation.Angle * side, 0.5f * Degrees);
    }

    [Theory]
    [InlineData(1f, 0.4f)]
    [InlineData(-1f, 0.4f)]
    [InlineData(1f, 1f)]
    [InlineData(1f, -0.4f)] // Backing up too.
    public void Steering_Rolling_StraightensOnceReleased(float side, float drive)
    {
        using var world = new TestWorld();
        var vehicle = Start(world);
        Drive(world, vehicle, drive, side, 4f);
        Assert.True(vehicle.Articulation!.Angle * side > 15f * Degrees);
        vehicle.Controls = new VehicleControls { Drive = drive };
        var least = float.MaxValue;
        for (var i = 0; i < 300; i++)
        {
            world.Run(vehicle, TestWorld.Step);
            least = MathF.Min(least, vehicle.Articulation.Angle * side);
        }

        Assert.InRange(least, -0.5f * Degrees, 0.1f * Degrees); // It does not swing past.
        Assert.Equal(0f, vehicle.Articulation.Angle, 0.1f * Degrees);
    }

    [Fact]
    public void Steering_NeedsTheEngine_AndHoldsWhenItStops()
    {
        using var world = new TestWorld();
        var vehicle = Start(world);
        vehicle.ToggleEngine();
        Drive(world, vehicle, 0f, 1f, 2f);
        Assert.InRange(MathF.Abs(vehicle.Articulation!.Angle), 0f, 0.1f * Degrees);
        vehicle.ToggleEngine();
        Drive(world, vehicle, 0f, 1f, 0.8f);
        vehicle.ToggleEngine(); // The key still held.
        world.Run(vehicle, 0.3f);
        var held = vehicle.Articulation.Angle;
        Assert.True(held > 10f * Degrees);
        world.Run(vehicle, 3f);
        Assert.Equal(held, vehicle.Articulation.Angle, 0.2f * Degrees);
        vehicle.Freeze();
        world.Run(vehicle, 6f);
        Assert.Equal(held, vehicle.Articulation.Angle, 0.2f * Degrees);
        Assert.True(vehicle.AtRest);
    }

    [Theory]
    [InlineData(1f)]
    [InlineData(-1f)]
    public void Folded_TurnsThatWay_InTheRadiusOfItsGeometry(float side)
    {
        using var world = new TestWorld();
        var vehicle = Start(world);
        Drive(world, vehicle, 0f, side, 3f);
        Drive(world, vehicle, 0.25f, side, 4f);
        var turning = -vehicle.Body.AngularVelocity.Y * side;
        var radius = MathF.Abs(vehicle.ForwardSpeed) / turning;
        Assert.True(turning > 0f);
        Assert.InRange(radius, 3.4f, 4.8f); // Half the wheelbase over tan 20°: 4 m.
    }

    [Fact]
    public void FullThrottle_ReachesAbout38Kmh_Straight()
    {
        using var world = new TestWorld();
        var vehicle = Start(world);
        Drive(world, vehicle, 1f, 0f, 35f);
        Assert.InRange(vehicle.ForwardSpeed * 3.6f, 33f, 40f);
        Assert.InRange(MathF.Abs(vehicle.Body.Position.X), 0f, 1f);
    }

    [Fact]
    public void FullThrottleAndLock_NeverTipsItOver()
    {
        using var world = new TestWorld();
        var vehicle = Start(world);
        Drive(world, vehicle, 1f, 0f, 20f);
        for (var i = 0; i < 12; i++)
        {
            Drive(world, vehicle, 1f, i % 4 < 2 ? 1f : -1f, 1f);
            Assert.True(Vector3.Transform(Vector3.UnitY, vehicle.Body.Rotation).Y > 0.97f, $"{i} s");
        }

        Assert.Equal(0f, vehicle.Damage);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void BrakesAtTopSpeed_StopItStraight(bool handbrake)
    {
        using var world = new TestWorld();
        var vehicle = Start(world);
        Drive(world, vehicle, 1f, 0f, 20f);
        var (from, speed) = (vehicle.Body.Position, vehicle.ForwardSpeed);
        Assert.True(speed > 8f);
        vehicle.HandbrakeEngaged = handbrake;
        vehicle.Controls = new VehicleControls { Drive = handbrake ? 0f : -1f };
        for (var i = 0; i < 600 && vehicle.ForwardSpeed > 0.3f; i++)
        {
            world.Run(vehicle, TestWorld.Step);
        }

        Assert.InRange(Vector3.Distance(from, vehicle.Body.Position), 5f, 18f);
        Assert.InRange(MathF.Abs(vehicle.Body.Position.X), 0f, 1f);
        Assert.InRange(MathF.Abs(vehicle.Articulation!.Angle), 0f, 1f * Degrees);
    }

    [Theory]
    [InlineData(20f)]
    [InlineData(-20f)]
    public void Handbrake_HoldsItOnASlope(float slope)
    {
        using var world = new TestWorld(slope);
        var vehicle = world.Spawn(TestWorld.Load(Loader));
        world.Run(vehicle, 2f);
        var at = vehicle.Body.Position;
        world.Run(vehicle, 8f);
        Assert.InRange(Vector3.Distance(at, vehicle.Body.Position), 0f, 0.02f);
    }

    [Fact]
    public void FourWheelDrive_IsOnToStartWith_AndAfterAReset()
    {
        using var world = new TestWorld();
        var vehicle = world.Spawn(TestWorld.Load(Loader));
        Assert.True(vehicle.FourWheelDrive);
        vehicle.ToggleFourWheelDrive();
        Assert.False(vehicle.FourWheelDrive);
        vehicle.ResetState(Vector3.Zero, Quaternion.Identity);
        Assert.True(vehicle.FourWheelDrive);
    }

    [Fact]
    public void Wheels_AreShownWhereTheFrontFrameIs()
    {
        using var world = new TestWorld();
        var vehicle = Start(world);
        Drive(world, vehicle, 0f, 1f, 4f);
        vehicle.ToggleEngine(); // It stays so.
        Drive(world, vehicle, 0f, 0f, 1f);
        Span<WheelPose> wheels = stackalloc WheelPose[4];
        vehicle.Interpolate(1f, out _, out _, wheels);
        var middle = (wheels[0].Center + wheels[1].Center) * 0.5f;
        Assert.Equal(1.45f * MathF.Sin(40f * Degrees), middle.X, 0.02f);
        Assert.Equal(-1.45f * MathF.Cos(40f * Degrees), middle.Z, 0.02f);
        Assert.Equal(40f * Degrees, wheels[0].Steer, 0.5f * Degrees);
        Assert.Equal(0f, wheels[2].Steer);
        var front = vehicle.WalkColliders[^1]; // So are the boxes people meet.
        Assert.True(front.Center.X > 0.8f);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    public void OscillatingAxle_KeepsAllWheelsDown_OverABump(int side)
    {
        using var world = new TestWorld(0f, []);
        var d = TestWorld.Load(Loader);
        var z = -d.Axles[1].Forward;
        var x = (side == 0 ? -0.5f : 0.5f) * d.Axles[1].Track;
        AddBlock(world, x, z, 0.2f);
        var vehicle = world.Spawn(d);
        vehicle.Teleport(new Vector3(0f, 0.25f, 0f), Quaternion.Identity);
        world.Run(vehicle, 5f);
        var up = Vector3.Transform(Vector3.UnitY, vehicle.Body.Rotation);
        Assert.InRange(MathF.Abs(up.X), 0f, 0.012f); // The axle rocks, not the frames.
        var wheels = vehicle.Wheels;
        Assert.Equal(1f, wheels[2].Load / wheels[3].Load, 0.05f);
        Assert.True(MathF.Abs(wheels[2].Compression - wheels[3].Compression) > 0.15f);
        foreach (var wheel in wheels)
        {
            Assert.True(wheel.Load > 10_000f);
        }
    }

    [Fact]
    public void OscillatingAxle_OnItsStop_TiltsTheVehicle()
    {
        using var world = new TestWorld(0f, []);
        var d = TestWorld.Load(Loader);
        AddBlock(world, -0.5f * d.Axles[1].Track, -d.Axles[1].Forward, 0.55f); // More than the axle rocks: 0.38 m.
        var vehicle = world.Spawn(d);
        vehicle.Teleport(new Vector3(0f, 0.6f, 0f), Quaternion.Identity);
        world.Run(vehicle, 5f);
        var up = Vector3.Transform(Vector3.UnitY, vehicle.Body.Rotation);
        Assert.InRange(up.X, 0.03f, 0.3f);
        Assert.True(up.Y > 0.9f);
        Assert.InRange(vehicle.Wheels[2].Compression - vehicle.Wheels[3].Compression, 0.3f, 0.45f);
    }

    private static void AddBlock(TestWorld world, float x, float z, float height)
    {
        const float Half = 0.45f;
        Vector3[] top = [new(x - Half, height, z - Half), new(x + Half, height, z - Half), new(x - Half, height, z + Half), new(x + Half, height, z + Half)];
        world.World.AddStaticMesh(top, [0, 2, 1, 1, 2, 3]);
    }

    /// <summary>No spring nor damper but the tires: whatever a wheel stands on, it comes to rest, engine idling.</summary>
    [Theory]
    [InlineData(0f)]
    [InlineData(0.5f)]
    [InlineData(-1f)]
    public void StandingOnHumps_ItComesToRest(float fold)
    {
        var map = new MapInstance(TerrainSettings.Lab);
        var course = LabCourse.Build(map.Spawn, TerrainSettings.LabGroundHeight);
        using var world = new PhysicsWorld(2048);
        TerrainCollider.Build(world, map.Terrain);
        CourseCollider.Build(world, course.Solids, i => LabCourse.SurfaceOf((StationId)i));
        var station = course.Stations[(int)StationId.CrossAxle];
        var definition = TestWorld.Load(Loader);
        definition.Articulation!.MaxAngle *= fold != 0f ? MathF.Abs(fold) : 1f;
        var vehicle = new Vehicle(definition, world, station.Entry, Quaternion.Identity);
        vehicle.Controls = new VehicleControls { Steer = MathF.Sign(fold) }; // Held there.
        vehicle.Unfreeze();
        vehicle.ToggleEngine();
        vehicle.HandbrakeEngaged = false;
        for (var along = 14f; along < 21f; along += 0.4f)
        {
            vehicle.Fold(MathF.Sign(fold));
            vehicle.Teleport(
                station.Entry + new Vector3(station.Heading.X * along, 0.35f, station.Heading.Y * along),
                Quaternion.CreateFromAxisAngle(Vector3.UnitY, MathF.Atan2(-station.Heading.X, -station.Heading.Y) + (along * 0.1f)));
            Run(5f);
            var most = 0f;
            for (var i = 0; i < 60; i++)
            {
                Run(TestWorld.Step);
                most = MathF.Max(most, MathF.Max(MathF.Abs(vehicle.Body.LinearVelocity.Y), vehicle.Body.AngularVelocity.Length()));
            }

            Assert.True(most < 0.025f, $"{along:F1} m: still moving, {most:F3}.");
        }

        void Run(float seconds)
        {
            for (var i = 0; i < (int)MathF.Round(seconds / TestWorld.Step); i++)
            {
                vehicle.Step(world, TestWorld.Step);
                world.Step(TestWorld.Step);
                vehicle.EndStep();
            }
        }
    }

    [Fact]
    public void FrontTowPoint_GoesWithTheFrontFrame()
    {
        using var world = new TestWorld();
        var vehicle = world.Spawn(TestWorld.Load(Loader));
        vehicle.Fold(1f);
        var points = vehicle.Definition.TowPoints;
        var front = Array.FindIndex(points, p => p.Side == VehicleSide.Front);
        var at = WinchTarget.On(vehicle, front).Position() - vehicle.Body.Position;
        var reach = -points[front].Hook.Z;
        Assert.Equal(reach * MathF.Sin(40f * Degrees), at.X, 0.01f);
        Assert.Equal(-reach * MathF.Cos(40f * Degrees), at.Z, 0.01f);
        Assert.InRange(Vector3.Distance(WinchTarget.On(vehicle, front).Position(1f), WinchTarget.On(vehicle, front).Position()), 0f, 0.05f);
        var rear = Array.FindIndex(points, p => p.Side == VehicleSide.Rear);
        Assert.Equal(points[rear].Hook.Z, WinchTarget.On(vehicle, rear).Position().Z - vehicle.Body.Position.Z, 0.01f);
    }

    [Theory]
    [InlineData(VehicleSide.Front)]
    [InlineData(VehicleSide.Rear)]
    public void TowBar_PullsItByEitherEnd(VehicleSide end)
    {
        using var world = new TestWorld();
        VehicleDefinition[] vehicles = [TestWorld.Load("truck_6x6"), TestWorld.Load(Loader)];
        var fleet = new VehicleFleet(world.World, vehicles, ParkingLayout.Create([new(3f, 14f), new(3f, 14f)], new Vector2(60f, 0f), 0.5f), (_, _) => 0f);
        var (truck, loader) = (fleet.Vehicles[0], fleet.Vehicles[1]);
        truck.Teleport(new Vector3(0f, 0.05f, 0f), Quaternion.Identity);
        var tip = Array.FindIndex(truck.Definition.TowPoints, p => p.Side == VehicleSide.Rear);
        var hook = Array.Find(loader.Definition.TowPoints, p => p.Side == end)!.Hook;
        var turned = end == VehicleSide.Front ? Quaternion.Identity : Quaternion.CreateFromAxisAngle(Vector3.UnitY, MathF.PI);
        loader.Teleport(new Vector3(0f, 0.05f, truck.Definition.TowPoints[tip].Hook.Z + 1.8f + MathF.Abs(hook.Z)), turned);
        fleet.Enter();
        Run(2f);
        Assert.True(TowBarFit.TryFit(truck, tip, loader, end, out var fit));
        fleet.AttachTowBar(fit);
        loader.HandbrakeEngaged = false;
        truck.ToggleEngine();
        truck.HandbrakeEngaged = false;
        truck.Controls = new VehicleControls { Drive = 0.4f };
        Run(8f);
        Assert.True(-truck.Body.Position.Z > 8f);
        Assert.Equal(fit.Length, Vector3.Distance(loader.TowBar!.Tip(1f), (loader.TowBar.Foot(-1, 1f) + loader.TowBar.Foot(1, 1f)) * 0.5f), 0.05f);
        Assert.InRange(MathF.Abs(loader.Articulation!.Angle), 0f, 3f * Degrees);
        Assert.True(Vector3.Transform(Vector3.UnitY, loader.Body.Rotation).Y > 0.99f);
        fleet.DetachTowBar(loader);
        Run(1f);
        Assert.Null(loader.TowBar);

        void Run(float seconds)
        {
            for (var i = 0; i < seconds / TestWorld.Step; i++)
            {
                fleet.Tick(TestWorld.Step);
            }
        }
    }

    [Fact]
    public void Stepping_AllocatesNothing_WhileFolding()
    {
        using var world = new TestWorld();
        var vehicle = Start(world);
        Drive(world, vehicle, 0.5f, 1f, 1f);
        Allocations.AssertNone(() =>
        {
            Drive(world, vehicle, 0.5f, -1f, 0.5f);
            Drive(world, vehicle, 0.5f, 1f, 0.5f);
        });
    }

    [Fact]
    public void Reset_StraightensIt_ButARecoveryDoesNot()
    {
        using var world = new TestWorld();
        var vehicle = Start(world);
        Drive(world, vehicle, 0f, 1f, 4f);
        vehicle.ToggleEngine(); // It stays so.
        Drive(world, vehicle, 0f, 0f, 1f);
        vehicle.Drop(new Vector3(0f, 1.5f, 0f), Quaternion.Identity);
        Assert.Equal(40f * Degrees, vehicle.Articulation!.Angle, 1f * Degrees);
        world.Run(vehicle, 3f);
        Assert.Equal(40f * Degrees, vehicle.Articulation.Angle, 1f * Degrees);
        Assert.True(Vector3.Transform(Vector3.UnitY, vehicle.Body.Rotation).Y > 0.99f);
        vehicle.ResetState(Vector3.Zero, Quaternion.Identity);
        Assert.Equal(0f, vehicle.Articulation.Angle);
        world.Run(vehicle, 1f);
        Assert.Equal(0f, vehicle.Articulation.Angle, 0.1f * Degrees);
    }

    [Fact]
    public void DifferentialsLocked_PullsUpASteepSlope()
    {
        using var world = new TestWorld(25f);
        var vehicle = Start(world, handbrake: true);
        vehicle.ToggleLowRange();
        vehicle.ToggleDiffLock();
        vehicle.HandbrakeEngaged = false;
        Drive(world, vehicle, 1f, 0f, 6f);
        Assert.True(TestWorld.Progress(vehicle) > 3f);
    }

    [Fact]
    public void Drivetrain_GoesThroughTheHinge_WhateverTheAngle()
    {
        var d = TestWorld.Load(Loader);
        var layout = new DrivetrainLayout(d);
        var shafts = new ShaftPose[layout.ShaftCount];
        foreach (var angle in (float[])[0f, 40f * Degrees, -40f * Degrees])
        {
            var wheels = new WheelPose[4];
            for (var i = 0; i < 4; i++)
            {
                var center = new Vector3((i % 2 == 0 ? -0.5f : 0.5f) * d.Axles[i / 2].Track, d.Axles[i / 2].Wheel.Radius, -d.Axles[i / 2].Forward);
                wheels[i].Center = i < 2 ? Vector3.Transform(center, d.Articulation!.Turn(angle)) : center;
            }

            layout.Place(wheels, shafts);
            var (toHinge, toAxle) = (shafts[layout.HingeShaft], shafts[0]);
            Assert.Equal(0, layout.AxleOf(layout.HingeShaft));
            Assert.Equal(toHinge.End, toAxle.Start);
            Assert.Equal(0f, toHinge.End.X);
            Assert.Equal(-d.Articulation!.Forward, toHinge.End.Z);
            Assert.InRange(toHinge.End.Y, d.Articulation.LowerPlate, d.Articulation.UpperPlate);
        }
    }

    [Theory]
    [InlineData(1f)]
    [InlineData(-1f)]
    public void SteeringRams_WorkAgainstEachOther(float side)
    {
        var hinge = TestWorld.Load(Loader).Articulation!;
        var (left, right) = (hinge.LengthAt(hinge.Rams[0], side * hinge.Most) - hinge.LengthAt(hinge.Rams[0], 0f), hinge.LengthAt(hinge.Rams[1], side * hinge.Most) - hinge.LengthAt(hinge.Rams[1], 0f));
        Assert.True(left * side > 0.1f); // To the right, the left one pushes...
        Assert.True(right * side < -0.1f); // ...and the right one pulls.
    }

    [Fact]
    public void Blueprint_FoldsTheHingedFrameWithItsAxle_AndNothingElse()
    {
        var blueprint = new VehicleBlueprint(TestWorld.Load(Loader));
        Assert.Equal(1, blueprint.CountOf(BlueprintPartKind.HingedFrame));
        Assert.Equal(1, blueprint.CountOf(BlueprintPartKind.HingedBody));
        Assert.Equal(BlueprintLayer.Body, BlueprintPart.LayerOf(BlueprintPartKind.HingedBody));
        Assert.Equal(1, blueprint.CountOf(BlueprintPartKind.Suspension)); // The front axle is bolted.
        Assert.Equal(4, blueprint.CountOf(BlueprintPartKind.Ram));
        Assert.Equal(3, blueprint.CountOf(BlueprintPartKind.Propshaft)); // One to the hinge, one on to the front axle, one to the rear.
        Assert.True(blueprint.Unfolds);
        var folded = blueprint.Unfolded(default, 1f);
        foreach (var part in blueprint.Parts)
        {
            var moves = !blueprint.Move(part, folded).IsIdentity;
            var ahead = part.Kind is not (BlueprintPartKind.Cab or BlueprintPartKind.Body or BlueprintPartKind.Headlamps or BlueprintPartKind.Seat or BlueprintPartKind.SteeringWheel or BlueprintPartKind.CenterOfMass)
                && part.Center.Z < -0.1f;
            Assert.True(part.Kind == BlueprintPartKind.Ram || moves == ahead, $"{part.Kind} {part.Index}");
        }
    }

    [Fact]
    public void Fleet_ParksStrapsAndReleasesIt_Folded()
    {
        using var world = new TestWorld();
        VehicleDefinition[] vehicles = [TestWorld.Load("tractor_6x4"), TestWorld.Load(Loader)];
        VehicleDefinition[] trailers = [TestWorld.LoadTrailer("semi_lowbed")];
        var fleet = new VehicleFleet(world.World, vehicles, ParkingLayout.Create([new(3f, 14f), new(3f, 14f)], new Vector2(60f, 0f), 0.5f), (_, _) => 0f, trailers, ParkingLayout.Create([new(3f, 14f)], new Vector2(100f, 0f), 0.5f));
        var (loader, deck) = (fleet.Vehicles[1], fleet.Trailers[0]);
        deck.Teleport(new Vector3(0f, 0.05f, 0f), Quaternion.Identity);
        Run(3f);
        var c = deck.Definition.Chassis;
        loader.Teleport(new Vector3(0f, c.BeltHeight + 0.05f, -c.LowerForward), Quaternion.Identity);
        loader.Fold(0.3f);
        Run(5f);
        Assert.Equal(StrapVerdict.Ready, fleet.ToggleStraps(deck));
        Assert.Same(deck, loader.StrappedTo);
        Assert.Equal(4, deck.Straps.Count);
        var axle = deck.Body.Position.Z + deck.Straps[0].Load.Z; // Two on the folded front frame, ahead of the hinge, two behind.
        Assert.InRange(axle, loader.Body.Position.Z - 2f, loader.Body.Position.Z - 1f);
        Assert.True(deck.Body.Position.Z + deck.Straps[2].Load.Z > loader.Body.Position.Z + 2f);
        Run(1f);
        Assert.Equal(12f * Degrees, loader.Articulation!.Angle, 0.5f * Degrees);
        fleet.ToggleStraps(deck);
        Run(3f);
        Assert.Null(loader.StrappedTo);
        Assert.Equal(12f * Degrees, loader.Articulation.Angle, 0.5f * Degrees);
        Assert.True(loader.Body.Position.Y > c.BeltHeight - 0.1f);
        fleet.ResetToParking();
        Run(4f);
        Assert.Equal(0f, loader.Articulation.Angle, 0.1f * Degrees);
        Assert.False(loader.Body.IsActive);

        void Run(float seconds)
        {
            for (var i = 0; i < seconds / TestWorld.Step; i++)
            {
                fleet.Tick(TestWorld.Step);
            }
        }
    }

    [Theory]
    [InlineData("\"maxAngle\": 40", "\"maxAngle\": 70")]
    [InlineData("\"mass\": 3600", "\"mass\": 12000")]
    [InlineData("\"swing\": 11", "\"swing\": 25")]
    [InlineData("\"kind\": \"FixedAxle\"", "\"kind\": \"SolidAxle\", \"swing\": 5")]
    [InlineData("\"track\": 1.95, \"driven\": false", "\"track\": 1.95, \"maxSteer\": 20, \"driven\": false")]
    [InlineData("\"torque\": 150000", "\"torque\": 0")]
    public void Parse_WrongArticulation_Throws(string right, string wrong)
    {
        var json = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Vehicles", Loader + ".json"));
        Assert.Contains(right, json);
        Assert.Throws<InvalidDataException>(() => VehicleDefinitionLoader.Parse(System.Text.Encoding.UTF8.GetBytes(json.Replace(right, wrong))));
    }
}

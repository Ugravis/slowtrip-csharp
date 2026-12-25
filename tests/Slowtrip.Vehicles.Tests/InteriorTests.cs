using System.Numerics;
using Slowtrip.Gameplay.Characters;
using Slowtrip.Gameplay.Geometry;
using Slowtrip.Gameplay.Interaction;
using Slowtrip.Physics;
using Slowtrip.Vehicles.Definitions;
using Slowtrip.Vehicles.Display;
using Slowtrip.Vehicles.Interiors;
using Slowtrip.Vehicles.Simulation;
using Xunit;

namespace Slowtrip.Vehicles.Tests;

public class InteriorTests
{
    private const string Camper = "van_camper_4x4";

    /// <summary>A parked van at the origin, facing -Z, and somebody on foot about it.</summary>
    internal sealed class Scene : IDisposable
    {
        private readonly TestWorld _world;
        private readonly OrientedBox[] _boxes;

        public Scene(string id, float slope = 0f, bool trailer = false)
        {
            _world = new TestWorld(slope);
            Van = _world.Spawn(trailer ? TestWorld.LoadTrailer(id) : TestWorld.Load(id));
            _world.Run(Van, 2f);
            _boxes = new OrientedBox[Van.WalkColliders.Length];
        }

        public Vehicle Van { get; }

        public VehicleInterior Interior => Van.Interior!;

        public InteriorDefinition Room => Van.Definition.Interior!;

        public Pedestrian Person { get; } = new(new PedestrianSettings());

        public Vector3 Local => Vector3.Transform(Person.Position - Van.Body.Position, Quaternion.Conjugate(Van.Body.Rotation));

        public Vector3 ToWorld(float x, float y, float forward) => Van.Body.Position + Vector3.Transform(new Vector3(x, y, -forward), Van.Body.Rotation);

        /// <summary>Walks towards a point of the vehicle, straight.</summary>
        public void WalkTo(float x, float forward, float seconds = 3f, bool run = false)
        {
            var target = ToWorld(x, 0f, forward);
            for (var t = 0f; t < seconds; t += TestWorld.Step)
            {
                var to = target - Person.Position;
                var far = new Vector2(to.X, to.Z).Length() > 0.05f;
                Person.Input = new PedestrianInput(far ? Vector2.UnitY : Vector2.Zero, MathF.Atan2(-to.X, -to.Z), run, false);
                Step();
            }

            Person.Input = default;
        }

        public void Wait(float seconds)
        {
            for (var t = 0f; t < seconds; t += TestWorld.Step)
            {
                Step();
            }
        }

        public void Step()
        {
            Van.StepInterior(TestWorld.Step, Person.Position);
            for (var i = 0; i < _boxes.Length; i++)
            {
                var box = Van.WalkColliders[i];
                _boxes[i] = OrientedBox.FromBody(Van.Body.Position, Van.Body.Rotation, box.Center, box.HalfExtents) with { Rotation = Van.Body.Rotation * box.Rotation, Stairs = box.Stairs };
            }

            Person.KeepLow = Van.Holds(Person.Position) && Room.IsInAlcove(Local);
            Person.Step(TestWorld.Step, (_, z) => _world.GroundHeight(z), _boxes);
        }

        public void Dispose() => _world.Dispose();
    }

    private static InteriorUse Door(int index) => new(InteriorUseKind.Door, index);

    [Fact]
    public void ClosedDoors_KeepPeopleOut()
    {
        using var scene = new Scene(Camper);
        scene.Person.Place(scene.ToWorld(2.5f, 0f, -0.2f));
        scene.WalkTo(0f, -0.2f, run: true);
        Assert.True(scene.Local.X > 1.2f, $"{scene.Local}");
        scene.Person.Place(scene.ToWorld(0f, 0f, -5.5f));
        scene.WalkTo(0f, -0.2f, run: true);
        Assert.True(-scene.Local.Z < -4f, $"{scene.Local}");
    }

    [Theory]
    [InlineData(0f)]
    [InlineData(8f)]
    public void SideDoor_WalkInAndOut(float slope)
    {
        using var scene = new Scene(Camper, slope);
        scene.Person.Place(scene.ToWorld(2.8f, 0.1f, -0.2f));
        Assert.True(scene.Interior.Toggle(Door(0)));
        scene.WalkTo(0.2f, -0.1f);
        Assert.True(scene.Van.Holds(scene.Person.Position), $"{scene.Local}");
        Assert.True(scene.Person.Grounded);
        Assert.InRange(scene.Local.Y, scene.Room.Floor - 0.06f, scene.Room.Floor + 0.02f);

        scene.Interior.Toggle(Door(0)); // Shut in.
        scene.Wait(1.5f);
        scene.WalkTo(3f, -0.2f);
        Assert.True(scene.Van.Holds(scene.Person.Position), $"{scene.Local}");

        scene.Interior.Toggle(Door(0));
        scene.Wait(1.5f);
        scene.WalkTo(3f, -0.2f);
        Assert.False(scene.Van.Holds(scene.Person.Position));
        Assert.True(scene.Local.Y < 0.2f, $"{scene.Local}");
    }

    [Fact]
    public void StandingPoint_IsClear()
    {
        using var scene = new Scene(Camper);
        var at = scene.Room.Standing;
        scene.Person.Place(scene.ToWorld(at.Offset, scene.Room.Floor + 0.01f, at.Forward));
        scene.Wait(1f);
        Assert.InRange(Vector2.Distance(new Vector2(scene.Local.X, -scene.Local.Z), new Vector2(at.Offset, at.Forward)), 0f, 0.02f);
        Assert.InRange(scene.Local.Y, scene.Room.Floor - 0.02f, scene.Room.Floor + 0.02f);
    }

    [Fact]
    public void ADoor_WaitsForWhoeverStandsInIt()
    {
        using var scene = new Scene(Camper);
        scene.Interior.Toggle(Door(0));
        scene.Wait(1.2f);
        scene.Person.Place(scene.ToWorld(0.9f, scene.Room.Floor + 0.01f, -0.2f));
        scene.Wait(0.2f);
        scene.Interior.Toggle(Door(0));
        scene.Wait(3f);
        Assert.True(scene.Interior.Open(0, 0, 1f) > 0.2f);
        Assert.InRange(-scene.Local.Z, -0.3f, -0.1f);
        scene.Person.Place(scene.ToWorld(0f, scene.Room.Floor + 0.01f, 0.3f));
        scene.Wait(1.5f);
        Assert.Equal(0f, scene.Interior.Open(0, 0, 1f));
        Assert.False(scene.Interior.Moving);
    }

    [Theory]
    [InlineData(0f)]
    [InlineData(8f)]
    public void StoppingOnTheSlope_StaysPut(float ground)
    {
        using var scene = new Scene(Camper, ground);
        scene.Interior.Toggle(Door(0));
        scene.Person.Place(scene.ToWorld(2.8f, 0.1f, -0.2f));
        scene.Wait(1.5f);
        scene.WalkTo(1.35f, -0.2f, 1.5f);
        scene.Wait(1f);
        var at = scene.Local;
        Assert.InRange(at.Y, 0.2f, scene.Room.Floor - 0.1f); // Part of the way up.
        scene.Wait(3f);
        Assert.True(Vector3.Distance(at, scene.Local) < 0.002f, $"from {at} to {scene.Local}");
        Assert.True(scene.Person.Grounded);
    }

    [Fact]
    public void TheSlope_LiftsWhoeverStandsThere_WithoutThrowingThem()
    {
        using var scene = new Scene(Camper);
        scene.Person.Place(scene.ToWorld(1.45f, 0f, -0.2f));
        scene.Wait(0.2f);
        scene.Interior.Toggle(Door(0));
        for (var t = 0f; t < 2f; t += TestWorld.Step)
        {
            var before = scene.Person.Position;
            scene.Step();
            Assert.True(Vector3.Distance(before, scene.Person.Position) < 0.06f, $"at {t} s: {scene.Local}");
        }
    }

    [Fact]
    public void DrivingOff_ClosesTheOuterDoorsOnly()
    {
        var interior = new VehicleInterior(TestWorld.Load(Camper));
        interior.Toggle(Door(0));
        interior.Toggle(Door(2));
        Run(0f);
        Assert.Equal(1f, interior.Open(0, 0, 1f));
        Run(5f);
        Assert.Equal(0f, interior.Open(0, 0, 1f));
        Assert.Equal(1f, interior.Open(2, 0, 1f));

        void Run(float speed)
        {
            for (var i = 0; i < 240; i++)
            {
                interior.Step(TestWorld.Step, speed, null);
            }
        }
    }

    [Fact]
    public void OnlySwitchedFurniture_Toggles_AndResetPutsAllBack()
    {
        var d = TestWorld.Load(Camper);
        var interior = new VehicleInterior(d);
        for (var i = 0; i < d.Interior!.Furniture.Length; i++)
        {
            var piece = d.Interior.Furniture[i];
            var revision = interior.Revision;
            Assert.Equal(piece.IsSwitched, interior.Toggle(new InteriorUse(InteriorUseKind.Furniture, i)));
            Assert.Equal(piece.IsSwitched, interior.IsOn(i));
            Assert.Equal(piece.IsSwitched, revision != interior.Revision);
        }

        interior.Toggle(Door(1));
        interior.Reset();
        Assert.False(interior.IsOpen(1));
        Assert.All(Enumerable.Range(0, d.Interior.Furniture.Length), i => Assert.False(interior.IsOn(i)));
    }

    [Fact]
    public void Furniture_NeverHasTooManyPieces()
    {
        Span<FurniturePiece> pieces = stackalloc FurniturePiece[FurnitureShape.MaxPieces];
        foreach (var piece in TestWorld.Load(Camper).Interior!.Furniture)
        {
            Assert.InRange(FurnitureShape.Build(piece, on: true, pieces), 1, FurnitureShape.MaxPieces);
        }
    }

    [Fact]
    public void Stepping_AllocatesNothing()
    {
        var interior = new VehicleInterior(TestWorld.Load(Camper));
        var boxes = new ColliderBox[interior.MostTargets];
        var owners = new int[interior.MostTargets];
        Allocations.AssertNone(() =>
        {
            interior.Toggle(Door(0));
            for (var i = 0; i < 100; i++)
            {
                interior.Step(TestWorld.Step, 0f, Vector3.Zero);
                interior.Targets(new Vector3(0f, 2.5f, 0f), boxes, owners, out _);
            }
        });
    }

    [Fact]
    public void Shower_IsEnteredByItsDoor_WhichGoesThroughWhoeverStandsInItsWay()
    {
        using var scene = new Scene(Camper);
        scene.Person.Place(scene.ToWorld(scene.Room.Standing.Offset, scene.Room.Floor + 0.01f, scene.Room.Standing.Forward));
        scene.WalkTo(0.12f, -1.45f);
        Assert.InRange(-scene.Local.Z, -1.55f, -1.35f);
        scene.WalkTo(-0.6f, -1.45f);
        Assert.True(scene.Local.X > 0f, $"through the closed door: {scene.Local}");
        var before = scene.Local;
        scene.Interior.Toggle(Door(2));
        scene.Wait(1.2f);
        Assert.Equal(1f, scene.Interior.Open(2, 0, 1f));
        Assert.True(Vector3.Distance(before, scene.Local) < 0.05f, $"pushed to {scene.Local}");
        scene.WalkTo(-0.6f, -1.45f);
        Assert.True(scene.Local.X < -0.5f, $"{scene.Local}");
        scene.Interior.Toggle(Door(2));
        scene.Wait(1.2f);
        Assert.Equal(0f, scene.Interior.Open(2, 0, 1f));
        scene.WalkTo(0.3f, -1.45f);
        Assert.True(scene.Local.X < -0.45f, $"out through the closed door: {scene.Local}");
    }

    [Fact]
    public void ShowerDoor_OpensAQuarterTurn_AgainstTheBed()
    {
        var d = TestWorld.Load(Camper);
        var leaf = DoorShape.Leaf(d, d.Interior!.Doors[2], 0, 1f);
        var along = Vector3.Transform(Vector3.UnitZ, leaf.Rotation);
        Assert.Equal(1f, MathF.Abs(along.X), precision: 4);
        var bed = Array.Find(d.Interior.Furniture, f => f.Kind == FurnitureKind.Bed)!;
        Assert.InRange(-leaf.Center.Z - (bed.Forward + (bed.Length * 0.5f)), 0.012f, 0.1f);
        var kitchen = Array.Find(d.Interior.Furniture, f => f.Kind == FurnitureKind.Hob)!;
        Assert.True(leaf.Center.X + leaf.HalfExtents.Z < kitchen.Offset - (kitchen.Width * 0.5f));
    }

    private static InteriorUse Pick(VehicleInterior interior, Vector3? inside, Vector3 eye, Vector3 at)
    {
        var boxes = new ColliderBox[interior.MostTargets];
        var owners = new int[interior.MostTargets];
        var count = interior.Targets(inside, boxes, owners, out var background);
        var world = boxes[..count].Select(b => new OrientedBox(b.Center, b.HalfExtents, b.Rotation)).ToArray();
        var picker = new InteractionPicker { Reach = 2.2f, ConeHalfAngle = 14f * MathF.PI / 180f };
        return interior.UseOf(picker.Update(eye, Vector3.Normalize(at - eye), world, owners.AsSpan(0, count), background));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void InTheShower_ItsDoorAndItsWater_AreToldApart(bool open)
    {
        var d = TestWorld.Load(Camper);
        var interior = new VehicleInterior(d);
        if (open)
        {
            interior.Toggle(Door(2));
        }

        var shower = Array.FindIndex(d.Interior!.Furniture, f => f.Kind == FurnitureKind.Shower);
        foreach (var x in (float[])[-0.62f, -0.55f])
        {
            var eye = new Vector3(x, 2.53f, 1.45f);
            Assert.Equal(Door(2), Pick(interior, eye, eye, new Vector3(-0.22f, 1.9f, 1.48f)));
            Assert.Equal(Door(2), Pick(interior, eye, eye, new Vector3(-0.22f, 2.5f, 1.3f)));
            Assert.Equal(new InteriorUse(InteriorUseKind.Furniture, shower), Pick(interior, eye, eye, new Vector3(-0.85f, 2.2f, 1.42f)));
        }
    }

    [Fact]
    public void FromTheAisle_TheWaterIsReached_OnlyThroughTheOpenDoor()
    {
        var d = TestWorld.Load(Camper);
        var interior = new VehicleInterior(d);
        var shower = Array.FindIndex(d.Interior!.Furniture, f => f.Kind == FurnitureKind.Shower);
        var eye = new Vector3(0.12f, 2.53f, 1.42f);
        var tap = new Vector3(-0.8f, 2.3f, 1.42f);
        Assert.Equal(Door(2), Pick(interior, eye, eye, tap));
        interior.Toggle(Door(2));
        for (var i = 0; i < 240; i++)
        {
            interior.Step(TestWorld.Step, 0f, null);
        }

        Assert.Equal(new InteriorUse(InteriorUseKind.Furniture, shower), Pick(interior, eye, eye, tap));
        Assert.Equal(Door(2), Pick(interior, eye, eye, new Vector3(-0.22f, 1.5f, 1.48f)));
    }

    [Fact]
    public void FromOutside_OnlyTheOuterDoors()
    {
        var interior = new VehicleInterior(TestWorld.Load(Camper));
        var boxes = new ColliderBox[interior.MostTargets];
        var owners = new int[interior.MostTargets];
        var count = interior.Targets(null, boxes, owners, out _);
        Assert.Equal([0, 1], owners[..count].Distinct());
    }

    [Fact]
    public void AnOpeningDoor_StopsAgainstAnotherVehicle_AndGoesOnOnceClear()
    {
        using var world = new TestWorld();
        var van = world.Spawn(TestWorld.Load(Camper));
        var other = world.Spawn(TestWorld.Load("van_cargo"), 0f);
        other.Teleport(new Vector3(0f, 0.05f, 7.4f), Quaternion.Identity); // 0.43 m behind.
        Run(1f);
        van.Interior!.Toggle(Door(1));
        Run(2f);
        Assert.InRange(van.Interior.Open(1, 0, 1f), 0.05f, 0.6f);
        other.Teleport(new Vector3(0f, 0.05f, 12f), Quaternion.Identity);
        Run(2f);
        Assert.Equal(1f, van.Interior.Open(1, 0, 1f));
        Assert.False(van.Interior.Moving);

        void Run(float seconds) => Together(world, seconds, van, other);
    }

    /// <summary>Another van, brought up slowly behind the open rear doors: they fold out of its way, one side or the other, and are never in it.</summary>
    [Fact]
    public void OpenRearDoors_GiveWayToAVehicle_AndComeBack()
    {
        using var world = new TestWorld();
        var van = world.Spawn(TestWorld.Load(Camper));
        var other = world.Spawn(TestWorld.Load("van_cargo"));
        other.Teleport(new Vector3(0f, 0.05f, 9f), Quaternion.Identity);
        van.Interior!.Toggle(Door(1));
        Together(world, 2f, van, other);
        Assert.Equal(1f, van.Interior.Open(1, 0, 1f));
        for (var z = 9f; z > 7.2f; z -= 0.01f)
        {
            other.Teleport(new Vector3(0f, other.Body.Position.Y, z), Quaternion.Identity);
            Together(world, TestWorld.Step, van, other);
        }

        Together(world, 1f, van, other);
        for (var leaf = 0; leaf < 2; leaf++)
        {
            var open = van.Interior.Open(1, leaf, 1f);
            Assert.True(MathF.Abs(open - 1f) > 0.1f, $"leaf {leaf} at {open}");
            var box = DoorShape.Leaf(van.Definition, van.Definition.Interior!.Doors[1], leaf, open);
            for (var k = -10; k <= 10; k++)
            {
                var point = box.Center + Vector3.Transform(new Vector3(box.HalfExtents.X * k / 10f, 0f, 0f), box.Rotation);
                Assert.False(MathF.Abs(point.X) < 1f && point.Z > other.Body.Position.Z - 3.165f, $"leaf {leaf} at {open} is in the other van: {point}");
            }
        }

        Assert.False(van.Interior.Moving);
        other.Teleport(new Vector3(0f, 0.05f, 12f), Quaternion.Identity);
        Together(world, 2f, van, other);
        Assert.Equal(1f, van.Interior.Open(1, 0, 1f));
        Assert.Equal(1f, van.Interior.Open(1, 1, 1f));
    }

    [Fact]
    public void AJolt_ShakesTheOpenRearDoors_ThatSettleAgain()
    {
        var interior = new VehicleInterior(TestWorld.Load(Camper));
        interior.Toggle(Door(1));
        Run(240, Vector3.Zero);
        Run(12, new Vector3(40f, 0f, 0f));
        var shaken = interior.Open(1, 0, 1f);
        Assert.InRange(MathF.Abs(shaken - 1f), 0.01f, 0.7f);
        Run(360, Vector3.Zero);
        Assert.Equal(1f, interior.Open(1, 0, 1f));
        Assert.False(interior.Moving);

        void Run(int steps, Vector3 pull)
        {
            for (var i = 0; i < steps; i++)
            {
                interior.Step(TestWorld.Step, 0f, null, null, pull);
            }
        }
    }

    [Fact]
    public void VanOutline_FitsItsBudget_AndTheBody()
    {
        Span<(Vector3 A, Vector3 B)> lines = stackalloc (Vector3, Vector3)[VanOutline.MostSegments];
        foreach (var id in (string[])["van_cargo", Camper])
        {
            var d = TestWorld.Load(id);
            foreach (var (a, b) in lines[..VanOutline.Build(d, lines)])
            {
                Assert.InRange(MathF.Max(MathF.Abs(a.X), MathF.Abs(b.X)), 0f, (d.Chassis.Width * 0.5f) + 1e-3f);
                Assert.InRange(a.Y, d.Chassis.CollisionBottom - 1e-3f, d.Chassis.Height + 1e-3f);
            }
        }
    }

    private static void Together(TestWorld world, float seconds, params ReadOnlySpan<Vehicle> vehicles)
    {
        for (var i = 0; i < (int)MathF.Round(seconds / TestWorld.Step); i++)
        {
            foreach (var vehicle in vehicles)
            {
                vehicle.Step(world.World, TestWorld.Step);
            }

            world.World.Step(TestWorld.Step);
            foreach (var vehicle in vehicles)
            {
                vehicle.EndStep();
                vehicle.StepInterior(TestWorld.Step, null);
            }
        }
    }
}

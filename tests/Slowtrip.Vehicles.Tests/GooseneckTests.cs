using System.Numerics;
using System.Text;
using Slowtrip.Gameplay.Characters;
using Slowtrip.Physics;
using Slowtrip.Sim.Cargo;
using Slowtrip.Vehicles.Definitions;
using Slowtrip.Vehicles.Display;
using Slowtrip.Vehicles.Interiors;
using Slowtrip.Vehicles.Simulation;
using Xunit;

namespace Slowtrip.Vehicles.Tests;

/// <summary>The hitch in a pickup's bed, the caravan that goes on it, and the room inside.</summary>
public class GooseneckTests
{
    private const string Pickup = "pickup_hd_ifs_leaf";
    private const string Caravan = "trailer_gooseneck_camper";

    [Fact]
    public void Pickup_KeepsItsRearHitch() =>
        Assert.Equal([HitchKind.Hook, HitchKind.Gooseneck], TestWorld.Load(Pickup).Hitches.Select(h => h.Kind));

    [Fact]
    public void GoodsInTheBed_KeepTheTrailerOff_UntilUnloaded()
    {
        using var world = new TestWorld();
        var fleet = TrailerTests.Create(world, Pickup, Caravan, gap: 0.3f, side: 0f);
        fleet.Active.Cargo.Contents[CargoKind.WaterCan] = 1;
        TrailerTests.Run(world, fleet, 1f);
        Assert.Null(fleet.TrailerInReach);
        Assert.Null(fleet.TrailerIncompatible);
        Assert.Same(fleet.Trailers[0], fleet.TrailerBlocked);
        Assert.False(fleet.ToggleTrailer());

        fleet.Active.Cargo.Contents.Clear();
        Assert.Null(fleet.TrailerBlocked);
        Assert.True(fleet.ToggleTrailer());
    }

    [Fact]
    public void TheBedTakesNoGoods_FromAttachingToDetaching()
    {
        using var world = new TestWorld();
        var fleet = TrailerTests.Create(world, Pickup, Caravan, gap: 0.3f, side: 0f);
        TrailerTests.Run(world, fleet, 2f);
        Assert.True(fleet.Active.TakesGoods);
        Assert.True(fleet.ToggleTrailer());
        Assert.False(fleet.Active.TakesGoods); // On its way already.
        TrailerTests.Run(world, fleet, 3f);
        Assert.NotNull(fleet.Active.Trailer);
        Assert.False(fleet.Active.TakesGoods);
        Assert.True(fleet.ToggleTrailer());
        TrailerTests.Run(world, fleet, 3f);
        Assert.Null(fleet.Active.Trailer);
        Assert.True(fleet.Active.TakesGoods);
    }

    [Fact]
    public void RearHitch_LeavesTheBedToGoods()
    {
        using var world = new TestWorld();
        var fleet = TrailerTests.Create(world, Pickup, "trailer_utility", gap: 0.3f, side: 0f);
        fleet.Active.Cargo.FillTo(0.5f);
        TrailerTests.Run(world, fleet, 2f);
        Assert.True(fleet.ToggleTrailer());
        TrailerTests.Run(world, fleet, 3f);
        Assert.Equal(HitchKind.Hook, fleet.Active.HitchInUse!.Kind);
        Assert.True(fleet.Active.TakesGoods);
    }

    [Fact]
    public void Post_ClearsTheTailgate_ThenComesDownOnTheBall()
    {
        using var world = new TestWorld();
        var fleet = TrailerTests.Create(world, Pickup, Caravan, gap: 0.3f, side: 0f);
        var trailer = fleet.Trailers[0];
        TrailerTests.Run(world, fleet, 2f);
        Assert.True(trailer.PostFoot > fleet.Active.Definition.Chassis.BeltHeight + 0.1f);
        Assert.True(fleet.ToggleTrailer());
        TrailerTests.Run(world, fleet, 3f);
        Assert.Equal(trailer.Coupler.Y, trailer.PostFoot, 1e-4f);
        Assert.True(fleet.ToggleTrailer());
        TrailerTests.Run(world, fleet, 4f);
        Assert.True(trailer.PostFoot > fleet.Active.Definition.Chassis.BeltHeight + 0.1f);
    }

    [Fact]
    public void ReversingUnderTheNeck_ReachesTheBallWithoutTouching()
    {
        using var world = new TestWorld();
        var fleet = TrailerTests.Create(world, Pickup, Caravan, gap: 4f, side: 0f);
        TrailerTests.Run(world, fleet, 3f);
        var stood = fleet.Trailers[0].Body.Position;
        var tow = fleet.Active;
        tow.ToggleEngine();
        tow.HandbrakeEngaged = false;
        for (var t = 0f; t < 20f && fleet.TrailerNearby == null; t += TestWorld.Step)
        {
            tow.Controls = new VehicleControls { Drive = tow.ForwardSpeed > -1f ? -0.4f : 0f };
            fleet.Tick(TestWorld.Step);
        }

        Assert.NotNull(fleet.TrailerNearby);
        Assert.InRange(Vector3.Distance(stood, fleet.Trailers[0].Body.Position), 0f, 0.05f);
        Assert.Equal(0f, tow.Damage);
    }

    /// <summary>Seen from above, turned any way about the ball: its nose clears the cab, and its body the tail.</summary>
    [Fact]
    public void Turning_ClearsTheCabAndTheTail()
    {
        const float Clearance = 0.08f;
        var tow = TestWorld.Load(Pickup).Chassis;
        var ball = Array.Find(TestWorld.Load(Pickup).Hitches, h => h.Kind == HitchKind.Gooseneck)!.Forward;
        var trailer = TestWorld.LoadTrailer(Caravan);
        var c = trailer.Chassis;
        var nose = c.BodyForward + (c.Length * 0.5f) - trailer.Trailer!.CouplerForward;
        var cab = tow.BodyForward + tow.CabForward - (tow.CabLength * 0.5f) - ball;
        Assert.True(new Vector2(nose, c.Width * 0.5f).Length() + Clearance < cab);

        var body = trailer.Trailer.CouplerForward - c.Neck!.RearForward(c);
        var tail = ball - (tow.BodyForward - (tow.Length * 0.5f));
        Assert.True(new Vector2(tail, tow.Width * 0.5f).Length() + Clearance < body);
    }

    [Fact]
    public void Parse_GooseneckHitchWithoutABed_Throws()
    {
        var json = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Vehicles", Pickup + ".json")).Replace("\"height\": 1.12, \"forward\": -2.2", "\"height\": 1.12, \"forward\": 1.5", StringComparison.Ordinal);
        Assert.Throws<InvalidDataException>(() => VehicleDefinitionLoader.Parse(Encoding.UTF8.GetBytes(json)));
    }

    [Theory]
    [InlineData(0f)]
    [InlineData(6f)]
    public void SideDoor_WalkInAndOut(float slope)
    {
        using var scene = new InteriorTests.Scene(Caravan, slope, trailer: true);
        scene.Person.Place(scene.ToWorld(3f, 0.1f, 2.1f));
        scene.WalkTo(0.2f, 2.1f);
        Assert.False(scene.Van.Holds(scene.Person.Position)); // Closed.
        scene.Person.Place(scene.ToWorld(3f, 0.1f, 2.1f));
        Assert.True(scene.Interior.Toggle(new InteriorUse(InteriorUseKind.Door, 0)));
        scene.Wait(1.5f);
        scene.WalkTo(0.2f, 2.1f);
        Assert.True(scene.Van.Holds(scene.Person.Position), $"{scene.Local}");
        Assert.InRange(scene.Local.Y, scene.Room.Floor - 0.06f, scene.Room.Floor + 0.02f);
        scene.WalkTo(3f, 2.1f);
        Assert.False(scene.Van.Holds(scene.Person.Position));
        Assert.True(scene.Local.Y < 0.3f, $"{scene.Local}");
    }

    [Fact]
    public void SideDoor_OpensOutwards_FromItsFrontEnd()
    {
        var d = TestWorld.LoadTrailer(Caravan);
        var door = d.Interior!.Doors[0];
        var closed = DoorShape.Leaf(d, door, 0, 0f);
        var open = DoorShape.Leaf(d, door, 0, 1f);
        Assert.True(open.Center.X > closed.Center.X + 0.3f);
        Assert.True(-open.Center.Z > -closed.Center.Z + 0.3f);
        Assert.True(DoorShape.SwingPull(door, 0, 0.1f, Vector3.UnitX) > 0f);
        Assert.True(DoorShape.SwingPull(door, 0, 0.8f, Vector3.UnitZ) < 0f); // The wind of the drive shuts it.
    }

    [Fact]
    public void Bed_IsClimbedInto_CrouchedWithoutAKey_AndLeftOnFoot()
    {
        using var scene = new InteriorTests.Scene(Caravan, trailer: true);
        var index = Array.FindIndex(scene.Room.Furniture, f => f.Kind == FurnitureKind.Bed);
        var bed = scene.Room.Furniture[index];
        var use = new InteriorUse(InteriorUseKind.Furniture, index);
        Assert.True(bed.Width >= 1.4f && bed.Length >= 1.9f); // For two.
        Assert.False(scene.Interior.Toggle(use));
        Assert.True(Offered(new Vector3(0.3f, scene.Room.Floor + 1.65f, -2.4f)));
        Assert.False(Offered(new Vector3(0f, bed.Top + 1.05f, bed.Center.Z))); // In it already.

        var at = scene.Interior.ClimbTo(use)!.Value;
        scene.Person.Place(scene.ToWorld(at.X, at.Y, -at.Z), low: true);
        scene.Wait(1f);
        Assert.InRange(scene.Local.Y, bed.Top - 0.03f, bed.Top + 0.03f);
        Assert.True(scene.Room.IsInAlcove(scene.Local));
        Assert.Equal(scene.Person.Settings.CrouchHeight, scene.Person.Height);

        scene.WalkTo(0.4f, 2f, seconds: 4f);
        Assert.InRange(scene.Local.Y, scene.Room.Floor - 0.03f, scene.Room.Floor + 0.03f);
        Assert.Equal(scene.Person.Settings.Height, scene.Person.Height);

        bool Offered(Vector3 eye)
        {
            var boxes = new ColliderBox[scene.Interior.MostTargets];
            var owners = new int[boxes.Length];
            var count = scene.Interior.Targets(eye, boxes, owners, out _);
            return owners[..count].Any(o => scene.Interior.UseOf(o) == use);
        }
    }

    [Fact]
    public void Shower_IsInTheFarRightCorner_SeenFromTheDoor()
    {
        var room = TestWorld.LoadTrailer(Caravan).Interior!;
        var shower = Array.Find(room.Furniture, f => f.Kind == FurnitureKind.Shower)!;
        Assert.Equal(-room.HalfWidth, shower.Offset - shower.HalfExtents.X, 1e-3f);
        Assert.Equal(room.Front, shower.Forward + shower.HalfExtents.Z, 1e-3f);
    }

    /// <summary>Walls up to the ceiling all round, but for the door; what is in it is used from inside, or with the door open.</summary>
    [Fact]
    public void Bathroom_IsClosed_WalkedIntoByItsDoor()
    {
        using var scene = new InteriorTests.Scene(Caravan, trailer: true);
        var room = scene.Room;
        var shower = Array.FindIndex(room.Furniture, f => f.Kind == FurnitureKind.Shower);
        var basin = Array.FindIndex(room.Furniture, f => f.Kind == FurnitureKind.Sink && !f.Inset);
        Assert.Contains(room.Furniture, f => f.Kind == FurnitureKind.Toilet);
        Assert.Equal(room.Ceiling, room.Furniture[shower].Top, 1e-3f);
        for (var forward = 1.4f; forward < 3.3f; forward += 0.05f)
        {
            foreach (var up in (float[])[1f, 2f, 2.8f, 3f, 3.3f])
            {
                var point = new Vector3(-0.285f, up, -forward);
                Assert.True(scene.Interior.Boxes.ToArray().Any(b => Vector3.Transform(point - b.Center, Quaternion.Conjugate(b.Rotation)) is var q
                    && MathF.Abs(q.X) <= b.HalfExtents.X + 0.02f && MathF.Abs(q.Y) <= b.HalfExtents.Y + 0.02f && MathF.Abs(q.Z) <= b.HalfExtents.Z + 0.02f), $"open at {forward}, {up}");
            }
        }

        var aisle = new Vector3(0.2f, room.Floor + 1.65f, -1.9f);
        Assert.DoesNotContain(basin, Used(aisle));
        scene.Person.Place(scene.ToWorld(0.25f, room.Floor + 0.01f, 2.1f));
        scene.WalkTo(-0.7f, 2.2f, 2f);
        Assert.True(scene.Local.X > -0.05f, $"{scene.Local}");

        scene.Person.Place(scene.ToWorld(0.25f, room.Floor + 0.01f, 1.5f));
        scene.Interior.Toggle(new InteriorUse(InteriorUseKind.Door, 1));
        scene.Wait(1.5f);
        Assert.Contains(basin, Used(aisle));
        scene.WalkTo(0.1f, 2.15f, 2f);
        scene.WalkTo(-0.7f, 2.2f, 2f);
        Assert.InRange(scene.Local.X, -0.8f, -0.6f);
        Assert.Contains(basin, Used(scene.Local + new Vector3(0f, 1.65f, 0f)));
        Assert.Contains(shower, Used(scene.Local + new Vector3(0f, 1.65f, 0f)));
        scene.WalkTo(-0.7f, 2.87f, 2f);
        Assert.InRange(-scene.Local.Z, 2.75f, 2.95f); // Under the shower.

        int[] Used(Vector3 eye)
        {
            var boxes = new ColliderBox[scene.Interior.MostTargets];
            var owners = new int[boxes.Length];
            var count = scene.Interior.Targets(eye, boxes, owners, out _);
            return [.. owners[..count].Select(scene.Interior.UseOf).Where(u => u.Kind == InteriorUseKind.Furniture).Select(u => u.Index)];
        }
    }

    /// <summary>With the bathroom door open, one still goes from the side door to the benches and to the bed.</summary>
    [Fact]
    public void BathroomDoor_Open_LeavesTheWayFree()
    {
        using var scene = new InteriorTests.Scene(Caravan, trailer: true);
        scene.Person.Place(scene.ToWorld(0.7f, scene.Room.Floor + 0.01f, 2.1f));
        scene.Interior.Toggle(new InteriorUse(InteriorUseKind.Door, 1));
        scene.Wait(1.5f);
        scene.WalkTo(0.15f, 1.9f, 2f);
        scene.WalkTo(0.15f, -0.4f, 2f);
        Assert.InRange(-scene.Local.Z, -0.5f, -0.3f);
        scene.WalkTo(0.15f, 1.9f, 2f);
        scene.WalkTo(0.75f, 2.1f, 2f);
        scene.WalkTo(0.75f, 2.9f, 2f);
        Assert.InRange(-scene.Local.Z, 2.8f, 3f);
    }

    [Fact]
    public void BenchBacks_FormOneU()
    {
        var room = TestWorld.LoadTrailer(Caravan).Interior!;
        var pieces = new FurniturePiece[FurnitureShape.MaxPieces];
        var backs = new List<FurniturePiece>();
        foreach (var bench in room.Furniture.Where(f => f.Kind == FurnitureKind.Bench))
        {
            var count = FurnitureShape.Build(bench, false, pieces);
            backs.AddRange(pieces[..count].Where(p => p.Center.Y + p.HalfExtents.Y > bench.Top - 1e-3f));
        }

        // Along the inside of the walls, from the front end of one side to that of the other.
        for (var t = -0.95f; t >= -2.45f; t -= 0.05f)
        {
            Assert.True(Covered(-1.075f, t) && Covered(1.075f, t), $"gap at {t}");
        }

        for (var x = -1.075f; x <= 1.075f; x += 0.05f)
        {
            Assert.True(Covered(x, -2.45f), $"gap at {x}");
        }

        bool Covered(float x, float forward) => backs.Any(p => MathF.Abs(x - p.Center.X) <= p.HalfExtents.X + 1e-3f && MathF.Abs(-forward - p.Center.Z) <= p.HalfExtents.Z + 1e-3f);
    }

    [Fact]
    public void Goods_GoUnderTheRearBench()
    {
        using var world = new TestWorld();
        var trailer = world.Spawn(TestWorld.LoadTrailer(Caravan));
        Assert.True(trailer.TakesGoods);
        var cargo = trailer.Definition.Cargo;
        var bench = Array.Find(trailer.Definition.Interior!.Furniture, f => f.Kind == FurnitureKind.Bench && f.Back == VehicleSide.Rear)!;
        Assert.True(cargo.Top <= bench.Bottom);
        var apart = Vector3.Abs(cargo.Center - bench.Center) + cargo.HalfExtents - bench.HalfExtents;
        Assert.True(apart.X <= 0f && apart.Z <= 0f);
    }

    [Fact]
    public void Floor_LiesOnTheFrame()
    {
        var d = TestWorld.LoadTrailer(Caravan);
        Assert.InRange(d.Interior!.Floor - InteriorDefinition.FloorThickness - d.FrameTop, 0f, 0.005f);
        Assert.Equal(d.Chassis.CollisionBottom, d.BodyBottom);
    }

    [Fact]
    public void StandingPoint_IsClear_AndThereIsNoWheelToTake()
    {
        using var scene = new InteriorTests.Scene(Caravan, trailer: true);
        var at = scene.Room.Standing;
        scene.Person.Place(scene.ToWorld(at.Offset, scene.Room.Floor + 0.01f, at.Forward));
        scene.Wait(1f);
        Assert.InRange(Vector2.Distance(new Vector2(scene.Local.X, -scene.Local.Z), new Vector2(at.Offset, at.Forward)), 0f, 0.02f);

        var boxes = new ColliderBox[scene.Interior.MostTargets];
        var owners = new int[boxes.Length];
        var count = scene.Interior.Targets(scene.Local + new Vector3(0f, 1.65f, 0f), boxes, owners, out _);
        Assert.True(count > 0);
        Assert.DoesNotContain(owners[..count], o => scene.Interior.UseOf(o).Kind == InteriorUseKind.Wheel);
    }

    [Fact]
    public void Outline_FitsItsBudget_AndTheBody()
    {
        Span<(Vector3 A, Vector3 B)> lines = stackalloc (Vector3, Vector3)[VanOutline.MostSegments];
        var d = TestWorld.LoadTrailer(Caravan);
        foreach (var (a, b) in lines[..VanOutline.Build(d, lines)])
        {
            Assert.InRange(MathF.Max(MathF.Abs(a.X), MathF.Abs(b.X)), 0f, (d.Chassis.Width * 0.5f) + 1e-3f);
            Assert.InRange(a.Y, d.Chassis.CollisionBottom - 1e-3f, d.Chassis.Height + 1e-3f);
        }
    }

    [Fact]
    public void Towing_AllocatesNothing()
    {
        using var world = new TestWorld();
        var fleet = TrailerTests.Attached(world, Pickup, Caravan);
        fleet.Active.ToggleEngine();
        fleet.Active.HandbrakeEngaged = false;
        fleet.Active.Controls = new VehicleControls { Drive = 1f, Steer = 0.2f };
        TrailerTests.Run(world, fleet, 1f);
        var before = GC.GetAllocatedBytesForCurrentThread();
        TrailerTests.Run(world, fleet, 1f);
        _ = fleet.TrailerBlocked;
        Assert.Equal(0, GC.GetAllocatedBytesForCurrentThread() - before);
    }

    [Fact]
    public void CamperVan_HasASolidFrontAxle_ThatDrives()
    {
        var d = TestWorld.Load("van_camper_4x4");
        Assert.True(d.Axles[0].Suspension is { Kind: SuspensionKind.SolidAxle, Spring: SpringKind.Coil });
        Assert.True(d.HasDifferential(0));
    }
}

using System.Numerics;
using Slowtrip.Physics;
using Slowtrip.Sim.Cargo;
using Slowtrip.Vehicles.Definitions;
using Slowtrip.Vehicles.Display;
using Slowtrip.Vehicles.Simulation;
using Xunit;

namespace Slowtrip.Vehicles.Tests;

public class TipperTests
{
    private const float Degrees = MathF.PI / 180f;
    private static readonly Vector3 Weight = new(0f, -9.81f, 0f);
    private static readonly Tipper.Clear Free = _ => true;

    public static TheoryData<string> Tipping => ["crawler_carrier", "crawler_carrier_bogie"];

    private static Tipper Create(string id) => new(TestWorld.Load(id).Tipper!);

    private static void Run(Tipper tipper, float tip, float seconds, Tipper.Clear? clear = null)
    {
        for (var i = 0; i < seconds / TestWorld.Step; i++)
        {
            tipper.Step(tip, Weight, clear ?? Free, TestWorld.Step);
        }
    }

    private static Vehicle Start(TestWorld world, string id)
    {
        var vehicle = world.Spawn(TestWorld.Load(id));
        vehicle.Unfreeze();
        vehicle.ToggleEngine();
        world.Run(vehicle, 1f);
        return vehicle;
    }

    [Theory]
    [MemberData(nameof(Tipping))]
    public void Linkage_GivesBackTheAngle(string id)
    {
        var tipper = TestWorld.Load(id).Tipper!;
        foreach (var ram in tipper.Rams)
        {
            var linkage = new RamLinkage(ram, tipper.Pivot);
            for (var angle = 0f; angle <= tipper.Highest; angle += 0.05f)
            {
                var pose = RamPose.Of(ram, tipper.Tilt(angle));
                Assert.Equal(Vector3.Distance(pose.Base, pose.Tip), linkage.LengthAt(angle), 1e-3f);
                Assert.Equal(angle, linkage.AngleAt(linkage.LengthAt(angle)), 1e-3f);
                Assert.True(Vector3.Distance(pose.Base, pose.Heel) < Vector3.Distance(pose.Base, pose.Mouth)); // The rod stays in its barrel.
            }
        }
    }

    [Theory]
    [MemberData(nameof(Tipping))]
    public void Bed_GoesUpAndDown_InAFewSeconds_ToItsStops(string id)
    {
        var tipper = Create(id);
        Run(tipper, 1f, 7f);
        Assert.InRange(tipper.Angle, 0.3f * tipper.Definition.Highest, 0.8f * tipper.Definition.Highest);
        Run(tipper, 1f, 11f);
        Assert.Equal(tipper.Definition.Highest, tipper.Angle, 1e-3f);
        Assert.False(tipper.BedMoving);
        Run(tipper, -1f, 5f);
        Assert.InRange(tipper.Angle, 0.2f * tipper.Definition.Highest, 0.8f * tipper.Definition.Highest);
        Run(tipper, -1f, 11f);
        Assert.True(tipper.Lowered);
        Assert.False(tipper.Moving);
    }

    [Fact]
    public void Released_ItStaysThere_WithoutAJerk()
    {
        var tipper = Create("crawler_carrier_bogie");
        Run(tipper, 1f, 5f);
        var last = tipper.Angle;
        Run(tipper, 0f, 1.5f);
        var held = tipper.Angle;
        Assert.InRange(held - last, 0.2f * Degrees, 2f * Degrees); // Eased to a stop.
        Run(tipper, 0f, 10f);
        Assert.Equal(held, tipper.Angle);
        Assert.False(tipper.Moving);
    }

    [Fact]
    public void Obstacle_StopsIt()
    {
        var tipper = Create("crawler_carrier");
        Run(tipper, 1f, 15f, angle => angle < 20f * Degrees);
        Assert.InRange(tipper.Angle, 18f * Degrees, 20f * Degrees);
    }

    [Theory]
    [MemberData(nameof(Tipping))]
    public void Tailgate_IsLockedDown_HangsPlumbUp_AndShutsAgain(string id)
    {
        var tipper = Create(id);
        var gate = tipper.Gate!;
        Run(tipper, 0f, 1f);
        Assert.True(gate.Locked);
        Assert.Equal(0f, gate.Angle);
        Run(tipper, 1f, 0.5f);
        Assert.False(gate.Locked);
        Run(tipper, 1f, 18f);
        Assert.Equal(tipper.Angle, gate.Angle, 1f * Degrees);
        Assert.False(gate.Moving);
        for (var i = 0; !tipper.Lowered && i < 3000; i++)
        {
            tipper.Step(-1f, Weight, Free, TestWorld.Step);
            Assert.InRange(gate.Angle, 0f, MathF.Max(4f * tipper.Angle, 0f) + 1e-4f);
        }

        Run(tipper, 0f, 0.1f);
        Assert.True(gate.Locked);
        Assert.Equal(0f, gate.Angle);
        Assert.False(tipper.Moving);
    }

    /// <summary>Heavy: thrown out of plumb, it sways past it once or twice, then hangs still.</summary>
    [Theory]
    [MemberData(nameof(Tipping))]
    public void Tailgate_Jolted_SwaysThenHangsStill(string id)
    {
        var gate = Create(id).Gate!;
        var bed = 50f * Degrees;
        var plumb = new Vector2(MathF.Sin(bed), -MathF.Cos(bed)) * 9.81f;
        var (most, least) = (0f, bed);
        for (var i = 0; i < 10f / TestWorld.Step; i++)
        {
            gate.Step(bed, plumb, TestWorld.Step); // It starts shut, under a bed that is up.
            most = MathF.Max(most, gate.Angle);
            least = i > 5f / TestWorld.Step ? MathF.Min(least, gate.Angle) : least;
        }

        Assert.InRange(most, 58f * Degrees, 75f * Degrees);
        Assert.InRange(least, 48f * Degrees, 50.1f * Degrees);
        Assert.False(gate.Moving);
        Assert.True(Tailgate.Felt(new Vector3(0f, 60f, 0f)).Length() < 9f);
    }

    /// <summary>At any angle, it stays clear of the cab, the engine cover and what is in them.</summary>
    [Theory]
    [MemberData(nameof(Tipping))]
    public void Bed_StaysClearOfWhatIsAhead(string id)
    {
        const float Gap = 0.2f;
        var d = TestWorld.Load(id);
        var c = d.Chassis;
        var ahead = c.BodyForward + c.CabForward - (c.CabLength * 0.5f);
        foreach (var box in c.Boxes)
        {
            ahead = MathF.Min(ahead, box.Forward - (box.Length * 0.5f));
        }

        ahead = MathF.Min(ahead, d.Engine.Battery.Forward - d.Engine.Battery.HalfExtents.Z);
        var bed = d.Tipper!.Bed;
        var front = -bed.Forward - (bed.Length * 0.5f);
        Vector3[] edge = [new(0f, bed.Bottom - (d.Tipper.Beams?.Height ?? 0f), front), new(0f, bed.Top, front)];
        for (var angle = 0f; angle <= d.Tipper.Highest; angle += 0.02f)
        {
            foreach (var at in edge)
            {
                var nose = -Vector3.Transform(at, d.Tipper.Tilt(angle)).Z;
                Assert.True(nose < ahead - Gap, $"{angle / Degrees:F0}°: {nose} m, {ahead} m");
            }
        }
    }

    /// <summary>Whatever the angle, the rams meet neither the bed nor what is in the frame.</summary>
    [Theory]
    [MemberData(nameof(Tipping))]
    public void Rams_GoThroughNothing(string id)
    {
        var d = TestWorld.Load(id);
        var tipper = d.Tipper!;
        var layout = new DrivetrainLayout(d);
        List<PartBox> parts = [layout.Engine, layout.Gearbox, .. d.Fuel.Tanks.Select(t => new PartBox(t.Position, t.HalfExtents))];
        parts.Add(layout.Tracks!.OilTank!.Value);
        foreach (var motor in layout.Tracks.Motors)
        {
            parts.Add(new((motor.Start + motor.End) * 0.5f, new Vector3(MathF.Abs(motor.End.X - motor.Start.X) * 0.5f, motor.Radius, motor.Radius)));
        }

        foreach (var hose in layout.Tracks.Hoses)
        {
            for (var i = 0; hose != null && i + 1 < hose.Length; i++)
            {
                parts.Add(new((hose[i] + hose[i + 1]) * 0.5f, (Vector3.Abs(hose[i + 1] - hose[i]) * 0.5f) + new Vector3(TrackDrivetrain.HoseRadius)));
            }
        }

        var bed = tipper.Bed;
        var box = new PartBox(new Vector3(bed.Offset, (bed.Bottom + bed.Top) * 0.5f, -bed.Forward), new Vector3(bed.Width, bed.Top - bed.Bottom, bed.Length) * 0.5f);
        for (var angle = 0f; angle <= tipper.Highest; angle += 0.05f)
        {
            Assert.True(Matrix4x4.Invert(tipper.Tilt(angle), out var lowered));
            foreach (var ram in tipper.Rams)
            {
                var pose = RamPose.Of(ram, tipper.Tilt(angle));
                for (var share = 0f; share <= 1f; share += 0.02f)
                {
                    var at = Vector3.Lerp(pose.Base, pose.Tip, share);
                    var radius = Vector3.Distance(pose.Base, at) < Vector3.Distance(pose.Base, pose.Mouth) ? ram.Radius : ram.RodRadius;
                    Assert.True(Gap(at, parts) > radius, $"{angle / Degrees:F0}° at {at}: {Gap(at, parts)}");
                    var inBed = Vector3.Transform(at, lowered);
                    Assert.True(Gap(inBed, [box]) > radius, $"{angle / Degrees:F0}° through the bed at {at}: {Gap(inBed, [box])}");
                }
            }
        }

        static float Gap(Vector3 at, List<PartBox> boxes) => boxes.Min(b => Vector3.Distance(at, Vector3.Clamp(at, b.Min, b.Max)));
    }

    [Theory]
    [MemberData(nameof(Tipping))]
    public void Engine_IsNeeded_UpAndDown(string id)
    {
        using var world = new TestWorld();
        var vehicle = world.Spawn(TestWorld.Load(id));
        vehicle.Unfreeze();
        vehicle.Controls = new VehicleControls { Tip = 1f };
        world.Run(vehicle, 3f);
        Assert.True(vehicle.Tipper!.Lowered);
        Assert.False(vehicle.EngineRunning || vehicle.Cranking);

        vehicle.ToggleEngine();
        world.Run(vehicle, 5f);
        Assert.True(vehicle.Tipper.Angle > 10f * Degrees);

        vehicle.ToggleEngine();
        world.Run(vehicle, 1.5f);
        var held = vehicle.Tipper.Angle;
        vehicle.Controls = new VehicleControls { Tip = -1f };
        world.Run(vehicle, 3f);
        Assert.Equal(held, vehicle.Tipper.Angle);
    }

    [Theory]
    [MemberData(nameof(Tipping))]
    public void Loaded_ItsWeightGoesBackAndUp_SmoothlyAndItStandsStill(string id)
    {
        using var world = new TestWorld();
        var vehicle = Start(world, id);
        var goods = CargoCatalog.Of(CargoKind.RockSamples);
        vehicle.Cargo.Contents[CargoKind.RockSamples] = Math.Min((int)(vehicle.Cargo.MaxWeight / goods.Weight), (int)(vehicle.Cargo.MaxVolume / goods.Volume));
        world.Run(vehicle, 4f);
        var (center, colliders) = (vehicle.CenterOfMass, vehicle.Colliders.ToArray());
        var start = vehicle.Body.Position;
        vehicle.Controls = new VehicleControls { Tip = 1f };
        var fastest = 0f;
        for (var i = 0; i < 200; i++)
        {
            world.Run(vehicle, 0.1f);
            fastest = MathF.Max(fastest, vehicle.Body.AngularVelocity.Length());
        }

        Assert.Equal(vehicle.Tipper!.Definition.Highest, vehicle.Tipper.Angle, 1e-3f);
        Assert.True(vehicle.CenterOfMass.Z > center.Z + 0.3f && vehicle.CenterOfMass.Y > center.Y + 0.2f, $"{center} to {vehicle.CenterOfMass}");
        Assert.Equal(0f, Vector3.Distance(vehicle.ToLocal(vehicle.Body.CenterOfMass), vehicle.CenterOfMass), 1e-3f); // The body has it.
        Assert.True(fastest < 0.15f, $"{fastest} rad/s");
        Assert.True(Vector3.Transform(Vector3.UnitY, vehicle.Body.Rotation).Y > 0.99f);
        Assert.True(Vector3.Distance(start, vehicle.Body.Position) < 0.3f);
        Assert.Single(colliders.Zip(vehicle.Colliders.ToArray()), pair => pair.First != pair.Second);

        vehicle.Controls = new VehicleControls { Tip = -1f };
        world.Run(vehicle, 16f);
        Assert.Equal(0f, Vector3.Distance(center, vehicle.CenterOfMass), 1e-3f);
        Assert.Equal(colliders, vehicle.Colliders.ToArray());
    }

    [Fact]
    public void Parked_WithItsBedUp_ItGoesToRest()
    {
        using var world = new TestWorld();
        var vehicle = Start(world, "crawler_carrier_bogie");
        vehicle.Controls = new VehicleControls { Tip = 1f };
        world.Run(vehicle, 6f);
        vehicle.Freeze();
        world.Run(vehicle, 8f);
        Assert.True(vehicle.Tipper!.Angle > 10f * Degrees);
        Assert.False(vehicle.Tipper.Moving);
        Assert.True(vehicle.AtRest);
        vehicle.ResetState(vehicle.Body.Position, Quaternion.Identity);
        Assert.True(vehicle.Tipper.Lowered);
    }

    [Fact]
    public void Tipping_AllocatesNothing()
    {
        using var world = new TestWorld();
        var vehicle = Start(world, "crawler_carrier");
        vehicle.Controls = new VehicleControls { Tip = 1f };
        world.Run(vehicle, 1f);
        Allocations.AssertNone(() => world.Run(vehicle, 1f));
    }

    [Theory]
    [MemberData(nameof(Tipping))]
    public void Blueprint_RamsReachTheBed_Unfolded(string id)
    {
        var blueprint = new VehicleBlueprint(TestWorld.Load(id));
        var tipper = blueprint.Definition.Tipper!;
        Assert.True(blueprint.Unfolds);
        var motion = blueprint.Unfolded(default, 1f);
        foreach (var part in blueprint.Parts.ToArray().Where(p => p.Kind == BlueprintPartKind.Ram))
        {
            var ram = tipper.Rams[part.Index / 2];
            var anchor = part.Index % 2 == 0 ? ram.Base.Position : ram.Tip.Position;
            var expected = part.Index % 2 == 0 ? anchor : Vector3.Transform(anchor, tipper.Tilt(tipper.Highest));
            Assert.Equal(0f, Vector3.Distance(expected, Vector3.Transform(anchor, blueprint.Move(part, motion))), 1e-3f);
            var (from, to) = (RamPose.Of(ram, Matrix4x4.Identity), RamPose.Of(ram, tipper.Tilt(tipper.Highest)));
            var (inner, moved) = part.Index % 2 == 0 ? (from.Mouth, to.Mouth) : (from.Heel, to.Heel);
            Assert.Equal(0f, Vector3.Distance(moved, Vector3.Transform(inner, blueprint.Move(part, motion))), 1e-3f);
        }
    }
}

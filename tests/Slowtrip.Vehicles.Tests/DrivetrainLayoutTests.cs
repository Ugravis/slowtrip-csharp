using System.Numerics;
using Slowtrip.Vehicles.Definitions;
using Slowtrip.Vehicles.Display;
using Slowtrip.Vehicles.Simulation;
using Xunit;

namespace Slowtrip.Vehicles.Tests;

public class DrivetrainLayoutTests
{
    private const float Rail = 0.11f; // Height of the frame's rails.

    public static TheoryData<string> Models =>
        ["pickup_ifs", "pickup_hd_ifs_leaf", "pickup_hd_coil_leaf", "loader_articulated", "harvester_8w", "forwarder_8w", "truck_6x6", "military_10x10", "tractor_4x2", "tractor_6x4", "tractor_low", "rigid_6x4", "suv_compact", "race_gt3", "van_cargo", "van_camper_4x4"];

    /// <summary>Wheels at ride height, as definitions give it.</summary>
    private static WheelPose[] AtRide(VehicleDefinition d)
    {
        var wheels = new WheelPose[d.WheelCount];
        for (var i = 0; i < wheels.Length; i++)
        {
            var axle = d.Axles[i / 2];
            wheels[i].Center = new Vector3((i % 2 == 0 ? -0.5f : 0.5f) * axle.Track, axle.Wheel.Radius, -axle.Forward);
        }

        return wheels;
    }

    private static ShaftPose[] Shafts(VehicleDefinition d, DrivetrainLayout layout)
    {
        var shafts = new ShaftPose[layout.ShaftCount];
        layout.Place(AtRide(d), shafts);
        return shafts;
    }

    private static PartBox Part(PartBoxDefinition part) => new(part.Position, part.HalfExtents);

    private static bool Overlap(PartBox a, PartBox b) =>
        a.Min.X < b.Max.X && b.Min.X < a.Max.X && a.Min.Y < b.Max.Y && b.Min.Y < a.Max.Y && a.Min.Z < b.Max.Z && b.Min.Z < a.Max.Z;

    private static List<(string Name, PartBox Box)> Parts(VehicleDefinition d, DrivetrainLayout layout)
    {
        List<(string, PartBox)> parts = [("engine", layout.Engine), ("gearbox", layout.Gearbox), ("radiator", Part(d.Engine.Radiator)), ("battery", Part(d.Engine.Battery))];
        if (layout.Sump is { } sump)
        {
            parts.Add(("sump", sump));
        }

        if (layout.TransferCase is { } transfer)
        {
            parts.Add(("transfer case", transfer));
        }

        return parts;
    }

    /// <summary>Does a pipe or shaft come within its radius of a box (sampled along it).</summary>
    private static bool Crosses(Vector3 a, Vector3 b, float radius, PartBox box)
    {
        for (var i = 0; i <= 200; i++)
        {
            var p = Vector3.Lerp(a, b, i / 200f);
            if (Vector3.Distance(p, Vector3.Clamp(p, box.Min, box.Max)) < radius)
            {
                return true;
            }
        }

        return false;
    }

    [Theory]
    [MemberData(nameof(Models))]
    public void Parts_AreApartFromEachOtherTheTanksAndTheGoods(string id)
    {
        var d = TestWorld.Load(id);
        var parts = Parts(d, new DrivetrainLayout(d));
        var others = new List<(string Name, PartBox Box)>(parts) { ("cargo", new PartBox(d.Cargo.Center, d.Cargo.HalfExtents)) };
        others.AddRange(d.Fuel.Tanks.Select(t => ("tank", new PartBox(t.Position, t.HalfExtents))));
        const float Touching = 1e-3f; // Bolted together: the faces meet.
        foreach (var (name, box) in parts)
        {
            var inside = box with { HalfExtents = box.HalfExtents - new Vector3(Touching) };
            foreach (var (other, otherBox) in others)
            {
                Assert.False(name != other && Overlap(inside, otherBox), $"{id}: the {name} meets the {other}");
            }
        }
    }

    [Theory]
    [MemberData(nameof(Models))]
    public void Engine_FitsInItsBayAboveTheAxles(string id)
    {
        var d = TestWorld.Load(id);
        var layout = new DrivetrainLayout(d);
        var bay = Part(d.Engine.Bay);
        var wheels = AtRide(d);
        foreach (var box in layout.Sump is { } s ? new[] { layout.Engine, s } : [layout.Engine])
        {
            Assert.Equal(box.Min, Vector3.Clamp(box.Min, bay.Min, bay.Max));
            Assert.Equal(box.Max, Vector3.Clamp(box.Max, bay.Min, bay.Max));
        }

        foreach (var (name, box) in Parts(d, layout))
        {
            for (var a = 0; a < d.Axles.Length; a++)
            {
                if (!d.HasDifferential(a) || (name == "gearbox" && d.Engine.Layout == EngineLayout.Transverse))
                {
                    continue; // A transverse gearbox holds the differential.
                }

                var center = layout.Differential(a, wheels);
                var gap = Vector3.Distance(center, Vector3.Clamp(center, box.Min, box.Max)) - layout.DifferentialRadius(a);
                Assert.True(gap > (d.Axles[a].Suspension.IsBeam ? 0.1f : 0.01f), $"{id}: {name} {gap} m from the differential of axle {a}"); // A beam rises.
            }
        }
    }

    [Theory]
    [MemberData(nameof(Models))]
    public void Propshafts_RunNearlyStraightClearOfTanksAndFrame(string id)
    {
        var d = TestWorld.Load(id);
        var layout = new DrivetrainLayout(d);
        var shafts = Shafts(d, layout);
        for (var a = 0; a < d.Axles.Length; a++)
        {
            var shaft = shafts[a];
            Assert.Equal(d.HasDifferential(a) && d.Engine.Layout is EngineLayout.Longitudinal or EngineLayout.Rear, shaft.Radius > 0f);
            if (shaft.Radius <= 0f)
            {
                continue;
            }

            var run = shaft.End - shaft.Start;
            Assert.True(MathF.Abs(run.Y) < MathF.Abs(run.Z) * MathF.Tan(12f * MathF.PI / 180f), $"{id}: propshaft {a} too steep");
            Assert.True(run.Length() > 0.25f, $"{id}: propshaft {a} is only {run.Length()} m");
            foreach (var tank in d.Fuel.Tanks)
            {
                Assert.False(Crosses(shaft.Start, shaft.End, shaft.Radius, new PartBox(tank.Position, tank.HalfExtents)), $"{id}: propshaft {a} through a tank");
            }

            Assert.True(MathF.Max(shaft.Start.Y, shaft.End.Y) + shaft.Radius < d.FrameTop - Rail, $"{id}: propshaft {a} through the crossmembers");
        }
    }

    /// <summary>Every shaft has its own way: none lies in another.</summary>
    [Theory]
    [MemberData(nameof(Models))]
    public void Shafts_NeverRunInOneAnother(string id)
    {
        var d = TestWorld.Load(id);
        var shafts = Array.FindAll(Shafts(d, new DrivetrainLayout(d)), s => s.Radius > 0f);
        for (var i = 0; i < shafts.Length; i++)
        {
            for (var j = i + 1; j < shafts.Length; j++)
            {
                for (var k = 1; k < 10; k++)
                {
                    var p = Vector3.Lerp(shafts[i].Start, shafts[i].End, k / 10f);
                    var along = shafts[j].End - shafts[j].Start;
                    var t = Math.Clamp(Vector3.Dot(p - shafts[j].Start, along) / along.LengthSquared(), 0f, 1f);
                    var gap = Vector3.Distance(p, shafts[j].Start + (along * t));
                    Assert.True(gap > shafts[j].Radius * 0.5f, $"{id}: shafts {i} and {j} are {gap} m apart");
                }
            }
        }
    }

    [Theory]
    [MemberData(nameof(Models))]
    public void Drivetrain_HangsNoLowerThanTheDifferentials(string id)
    {
        var d = TestWorld.Load(id);
        var layout = new DrivetrainLayout(d);
        var wheels = AtRide(d);
        var lowest = float.MaxValue;
        for (var a = 0; a < d.Axles.Length; a++)
        {
            if (d.HasDifferential(a))
            {
                lowest = MathF.Min(lowest, layout.Differential(a, wheels).Y - layout.DifferentialRadius(a));
            }
        }

        if (layout.TransferCase is { } transfer)
        {
            Assert.True(transfer.Min.Y > lowest, $"{id}: transfer case at {transfer.Min.Y}, differentials at {lowest}");
        }
    }

    [Theory]
    [MemberData(nameof(Models))]
    public void Exhaust_IsClearOfPartsTanksShaftsAndWheels(string id)
    {
        var d = TestWorld.Load(id);
        var layout = new DrivetrainLayout(d);
        var exhaust = d.Engine.Exhaust;
        var obstacles = Parts(d, layout).Where(p => p.Name is not ("engine" or "sump")).ToList();
        obstacles.AddRange(d.Fuel.Tanks.Select(t => ("tank", new PartBox(t.Position, t.HalfExtents))));
        obstacles.Add(("cargo", new PartBox(d.Cargo.Center, d.Cargo.HalfExtents)));
        obstacles.AddRange(AtRide(d).Select((w, i) =>
            ("wheel", new PartBox(w.Center, new Vector3(d.Axles[i / 2].Wheel.Width * 0.5f, d.Axles[i / 2].Wheel.Radius, d.Axles[i / 2].Wheel.Radius)))));
        var shafts = Shafts(d, layout);
        foreach (var side in exhaust.Mirrored ? new[] { 1f, -1f } : [1f])
        {
            for (var i = 0; i < exhaust.Path.Length - 1; i++)
            {
                var mirror = new Vector3(side, 1f, 1f);
                var a = exhaust.Path[i].Position * mirror;
                var b = exhaust.Path[i + 1].Position * mirror;
                foreach (var (name, box) in obstacles)
                {
                    Assert.False(Crosses(a, b, exhaust.Radius, box), $"{id}: exhaust stretch {i} meets the {name}");
                    if (i == exhaust.MufflerAfter)
                    {
                        var half = Vector3.Normalize(b - a) * exhaust.MufflerLength * 0.5f;
                        var middle = (a + b) * 0.5f;
                        Assert.False(Crosses(middle - half, middle + half, exhaust.MufflerRadius, box), $"{id}: the muffler meets the {name}");
                    }
                }

                foreach (var shaft in shafts.Where(s => s.Radius > 0f))
                {
                    for (var k = 0; k <= 50; k++)
                    {
                        var p = Vector3.Lerp(a, b, k / 50f);
                        var along = shaft.End - shaft.Start;
                        var t = Math.Clamp(Vector3.Dot(p - shaft.Start, along) / along.LengthSquared(), 0f, 1f);
                        Assert.True(Vector3.Distance(p, shaft.Start + (along * t)) > exhaust.Radius + shaft.Radius, $"{id}: exhaust stretch {i} through a shaft");
                    }
                }
            }
        }
    }

    [Fact]
    public void Tandems_AreDrivenThroughTheirFirstAxle()
    {
        var truck = new DrivetrainLayout(TestWorld.Load("truck_6x6"));
        Assert.Equal(-1, truck.SourceOf(0));
        Assert.Equal(-1, truck.SourceOf(1));
        Assert.Equal(1, truck.SourceOf(2));

        var military = new DrivetrainLayout(TestWorld.Load("military_10x10"));
        Assert.Equal([1, -1, -1, 2, 3], Enumerable.Range(0, 5).Select(military.SourceOf));
    }

    [Fact]
    public void Motion_TwoWheelDrive_LeavesTheFrontPropshaftStill()
    {
        using var world = new TestWorld();
        var d = TestWorld.Load("pickup_ifs");
        var vehicle = world.Spawn(d);
        var layout = new DrivetrainLayout(d);
        var motion = new DrivetrainMotion(layout, d.WheelCount);
        var wheels = AtRide(d);
        motion.Update(vehicle, wheels, 0f);
        Spin(0.1f);
        Assert.Equal(0f, motion.Angles[0]);
        Assert.Equal(0f, motion.Angles[layout.HalfShaft(0)]);
        Assert.Equal(0.1f * d.Powertrain.FinalDrive, motion.Angles[1], precision: 4);
        Assert.Equal(0.1f, motion.Angles[layout.HalfShaft(2)], precision: 4);

        vehicle.ToggleFourWheelDrive();
        Assert.True(vehicle.FourWheelDrive);
        Spin(0.1f);
        Assert.Equal(0.1f * d.Powertrain.FinalDrive, motion.Angles[0], precision: 4);

        void Spin(float by)
        {
            foreach (ref var wheel in wheels.AsSpan())
            {
                wheel.Spin += by;
            }

            motion.Update(vehicle, wheels, 0f);
        }
    }

    [Fact]
    public void Motion_WheelAngleWrapping_DoesNotJump()
    {
        using var world = new TestWorld();
        var d = TestWorld.Load("pickup_ifs");
        var vehicle = world.Spawn(d);
        var motion = new DrivetrainMotion(new DrivetrainLayout(d), d.WheelCount);
        var wheels = AtRide(d);
        wheels[2].Spin = Vehicle.SpinWrap - 0.05f; // One rear wheel wraps before the other.
        motion.Update(vehicle, wheels, 0f);
        wheels[2].Spin += 0.1f - Vehicle.SpinWrap;
        wheels[3].Spin += 0.1f;
        motion.Update(vehicle, wheels, 0f);
        Assert.Equal(0.1f * d.Powertrain.FinalDrive, motion.Angles[1], tolerance: 1e-3f);
    }

    [Fact]
    public void PlaceAndUpdate_AllocateNothing()
    {
        using var world = new TestWorld();
        var d = TestWorld.Load("military_10x10");
        var vehicle = world.Spawn(d);
        var layout = new DrivetrainLayout(d);
        var motion = new DrivetrainMotion(layout, d.WheelCount);
        var wheels = AtRide(d);
        var shafts = new ShaftPose[layout.ShaftCount];
        Allocations.AssertNone(() =>
        {
            for (var i = 0; i < 100; i++)
            {
                layout.Place(wheels, shafts);
                motion.Update(vehicle, wheels, 0.01f);
            }
        });
    }

    /// <summary>All-wheel drive off, a shaft that only passes the power on to a driven axle still carries it.</summary>
    [Theory]
    [MemberData(nameof(Models))]
    public void Power_GoesAllTheWayToTheDrivenAxles(string model)
    {
        var d = TestWorld.Load(model);
        if (d.Trailer != null || d.Tracks != null || d.Cycle != null)
        {
            return;
        }

        var layout = new DrivetrainLayout(d);
        for (var a = 0; a < d.Axles.Length; a++)
        {
            for (var from = a; d.Axles[a].Driven && from >= 0; from = layout.SourceOf(from))
            {
                Assert.True(layout.TurnsWith(from, fourWheel: false) >= 0, $"shaft {from}, on the way to axle {a}");
            }
        }
    }

    [Theory]
    [InlineData("loader_articulated", false)]
    [InlineData("harvester_8w", false)]
    [InlineData("forwarder_8w", true)]
    public void HingeShaft_WithoutAllWheelDrive_TurnsOnlyIfTheDrivenAxleIsPastIt(string model, bool turns) =>
        Assert.Equal(turns, new DrivetrainLayout(TestWorld.Load(model)) is var layout && layout.TurnsWith(layout.HingeShaft, fourWheel: false) >= 0);
}

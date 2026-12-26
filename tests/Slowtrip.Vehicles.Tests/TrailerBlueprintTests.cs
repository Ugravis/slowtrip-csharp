using System.Numerics;
using Slowtrip.Vehicles.Definitions;
using Slowtrip.Vehicles.Display;
using Slowtrip.Vehicles.Interiors;
using Xunit;

namespace Slowtrip.Vehicles.Tests;

/// <summary>Blueprints of trailers, of what moves on its own, and of a trailer on its hitch.</summary>
public class TrailerBlueprintTests
{
    private static readonly string[] Trailers =
    [
        "trailer_car", "trailer_compact", "trailer_utility", "trailer_central_axle", "trailer_gooseneck_camper",
        "semi_curtain", "semi_mega", "semi_flatbed", "semi_lowbed", "semi_tanker",
    ];

    public static TheoryData<string> TrailerModels => [.. Trailers];

    /// <summary>Every trailer with every vehicle that takes it.</summary>
    public static TheoryData<string, string> Pairs
    {
        get
        {
            var pairs = new TheoryData<string, string>();
            foreach (var tow in DrivetrainLayoutTests.Models)
            {
                foreach (var trailer in Trailers)
                {
                    if (BlueprintRig.HitchFor(TestWorld.Load(tow), TestWorld.LoadTrailer(trailer)) != null)
                    {
                        pairs.Add(tow, trailer);
                    }
                }
            }

            return pairs;
        }
    }

    public static BlueprintRig Rig(string tow, string trailer) =>
        BlueprintRig.Create(new VehicleBlueprint(TestWorld.Load(tow)), new VehicleBlueprint(TestWorld.LoadTrailer(trailer)))!;

    [Theory]
    [MemberData(nameof(TrailerModels))]
    public void ATrailerHasItsOwnPartsAndNoneOfAVehicle(string model)
    {
        var blueprint = new VehicleBlueprint(TestWorld.LoadTrailer(model));
        var trailer = blueprint.Definition.Trailer!;
        foreach (var part in blueprint.Parts)
        {
            Assert.True(part.Volume > 0f && float.IsFinite(part.Volume), $"{part.Kind} {part.Index}");
        }

        BlueprintPartKind[] missing = [BlueprintPartKind.Engine, BlueprintPartKind.Gearbox, BlueprintPartKind.Seat, BlueprintPartKind.Cab, BlueprintPartKind.Headlamps, BlueprintPartKind.Exhaust, BlueprintPartKind.Hitch];
        Assert.All(missing, kind => Assert.Equal(0, blueprint.CountOf(kind)));
        Assert.Equal(1, blueprint.CountOf(BlueprintPartKind.Coupler));
        Assert.Equal(trailer.Coupling.HasDrawbar() ? 1 : 0, blueprint.CountOf(BlueprintPartKind.Drawbar));
        Assert.Equal(trailer.Deck != null ? 1 : 0, blueprint.CountOf(BlueprintPartKind.Deck));
        Assert.Equal(trailer.Deck != null, blueprint.CountOf(BlueprintPartKind.Ramp) >= 2);
        Assert.InRange(blueprint.Parts.Length, 1, 93); // HologramRenderer.MaxParts, with the floor and the beams.
        Assert.Equal(trailer.OverallLength(blueprint.Definition.Chassis), blueprint.Size.Z);
        Assert.True(blueprint.Clearance > 0f);
    }

    [Theory]
    [MemberData(nameof(TrailerModels))]
    public void NothingMovesAtRestButAWaitingPostAndRaisedStands(string model)
    {
        var blueprint = new VehicleBlueprint(TestWorld.LoadTrailer(model));
        foreach (var part in blueprint.Parts)
        {
            var waits = part.Kind == BlueprintPartKind.Coupler && blueprint.Definition.Trailer!.Coupling == CouplingKind.Gooseneck;
            waits |= part is { Kind: BlueprintPartKind.LandingLegs, Index: VehicleBlueprint.Stands }; // Their shape is down.
            Assert.Equal(!waits, blueprint.Move(part, default).IsIdentity);
        }
    }

    [Theory]
    [InlineData("trailer_car")]
    [InlineData("semi_flatbed")]
    [InlineData("semi_lowbed")]
    public void RampsComeDownToTheGround(string model)
    {
        var d = TestWorld.LoadTrailer(model);
        var blueprint = new VehicleBlueprint(d);
        var deck = d.Trailer!.Deck!;
        var stowed = deck.Ramps.Stow == RampStow.Upright ? deck.Ramp(d.Chassis, 0, 1f, 1f, MathF.PI * 0.5f) : deck.Ramp(d.Chassis, 0, 0f, 0f, 0f);
        foreach (var part in blueprint.Parts)
        {
            if (part is not { Kind: BlueprintPartKind.Ramp, Index: 0 })
            {
                continue;
            }

            var end = stowed.Center + Vector3.Transform(new Vector3(0f, stowed.HalfExtents.Y, stowed.HalfExtents.Z), stowed.Rotation);
            Assert.Equal(0f, Vector3.Transform(end, blueprint.Move(part, new BlueprintMotion { Ramps = 1f })).Y, 0.01f);
        }
    }

    [Theory]
    [InlineData("trailer_car")]
    [InlineData("semi_flatbed")]
    [InlineData("semi_lowbed")]
    public void StandsComeDownToTheGroundOnlyOnceUnfolded(string model)
    {
        var blueprint = new VehicleBlueprint(TestWorld.LoadTrailer(model));
        Assert.True(blueprint.Unfolds);
        Assert.True(blueprint.RampReach > 1f);
        var stands = blueprint.Parts.ToArray().Single(p => p is { Kind: BlueprintPartKind.LandingLegs, Index: VehicleBlueprint.Stands });
        var foot = stands.Center - new Vector3(0f, stands.HalfExtents.Y, 0f);
        Assert.Equal(blueprint.Definition.Chassis.CollisionBottom - 0.15f, Vector3.Transform(foot, blueprint.Move(stands, default)).Y, 1e-3f);
        Assert.Equal(0f, Vector3.Transform(foot, blueprint.Move(stands, blueprint.Unfolded(default, 1f))).Y, 1e-3f);
    }

    [Fact]
    public void UnfoldingLeavesAHitchedFifthWheelWhereItIs()
    {
        var rig = Rig("tractor_4x2", "semi_curtain");
        Assert.Equal(rig.TowMotion.HitchLift, rig.Tow.Unfolded(rig.TowMotion, 1f).HitchLift);
        var hitch = rig.Tow.Definition.Hitches[0];
        Assert.Equal(hitch.RaisedHeight - hitch.Height, rig.Tow.Unfolded(default, 1f).HitchLift);
        Assert.False(new VehicleBlueprint(TestWorld.Load("suv_compact")).Unfolds);
    }

    [Fact]
    public void AStandingVehicleSmokesOnlyWhileItRuns()
    {
        var exhaust = TestWorld.Load("pickup_ifs").Engine.Exhaust;
        var smoke = new RideSmoke(exhaust);
        var puffs = new RidePuff[RideSmoke.MaxPuffs];
        Assert.Equal(0, smoke.PlaceStanding(5f, 6f, float.MaxValue, Vector3.Zero, puffs));
        var before = GC.GetAllocatedBytesForCurrentThread();
        var count = smoke.PlaceStanding(605f, 0f, float.MaxValue, Vector3.Zero, puffs);
        Assert.Equal(0, GC.GetAllocatedBytesForCurrentThread() - before);
        Assert.True(count > 10);
        foreach (var puff in puffs.AsSpan(0, count))
        {
            Assert.InRange(Vector3.Distance(puff.Center with { X = MathF.Abs(puff.Center.X) }, exhaust.Path[^1].Position with { X = MathF.Abs(exhaust.Path[^1].Position.X) }), 0f, 4f);
        }

        Assert.InRange(smoke.PlaceStanding(605f, 0f, 604f, Vector3.Zero, puffs), 1, count - 1); // It drifts away...
        Assert.Equal(0, smoke.PlaceStanding(610f, 0f, 604f, Vector3.Zero, puffs)); // ...and is gone.
    }

    [Fact]
    public void EveryLeafOfADoorOpensOutwards()
    {
        foreach (var d in new[] { TestWorld.Load("van_camper_4x4"), TestWorld.LoadTrailer("trailer_gooseneck_camper") })
        {
            var blueprint = new VehicleBlueprint(d);
            var leaves = 0;
            foreach (var part in blueprint.Parts)
            {
                if (part.Kind != BlueprintPartKind.Door)
                {
                    continue;
                }

                leaves++;
                var outwards = d.Interior!.Doors[part.Index / DoorShape.MaxLeaves].Side.Outward();
                var moved = Vector3.Transform(part.Center, blueprint.Move(part, new BlueprintMotion { Doors = 1f })) - part.Center;
                Assert.True(Vector3.Dot(moved, outwards) > 0.05f, $"{d.Id} {part.Index}");
            }

            Assert.Equal(d.Interior!.Doors.Where(door => door.IsExterior).Sum(door => door.LeafCount), leaves);
        }
    }

    [Theory]
    [MemberData(nameof(Pairs))]
    public void ARigMeetsAtTheHitchWithItsWheelsOnTheGround(string tow, string trailer)
    {
        var rig = Rig(tow, trailer);
        Assert.True(rig.Hitch.Kind.Accepts(rig.Trailer.Definition.Trailer!.Coupling));
        Assert.Equal(0f, Vector3.Distance(rig.HitchPoint, Vector3.Transform(rig.Coupler, rig.Placement)), 1e-3f);
        foreach (var wheel in rig.Trailer.Wheels)
        {
            Assert.InRange(Vector3.Transform(wheel.Center, rig.Placement).Y - wheel.Center.Y, -0.05f, 0.05f);
        }

        foreach (var part in rig.Trailer.Parts)
        {
            if (part is { Kind: BlueprintPartKind.LandingLegs, Index: 0 })
            {
                var foot = part.Center - new Vector3(0f, part.HalfExtents.Y, 0f);
                Assert.True(Vector3.Transform(foot, rig.Trailer.Move(part, rig.TrailerMotion)).Y > 0.1f);
            }
        }

        Assert.InRange(rig.Size.Z, MathF.Max(rig.Tow.Size.Z, rig.Trailer.Size.Z), rig.Tow.Size.Z + rig.Trailer.Size.Z + 0.3f); // A ball is a little behind the bumper.
    }

    [Fact]
    public void ATrailerGoesOnItsHitchWhicheverIsPickedFirst()
    {
        var car = new VehicleBlueprint(TestWorld.Load("suv_compact"));
        var trailer = new VehicleBlueprint(TestWorld.LoadTrailer("trailer_compact"));
        Assert.Same(car, BlueprintRig.Create(trailer, car)!.Tow);
        Assert.Same(trailer, BlueprintRig.Create(car, trailer)!.Trailer);
        Assert.Null(BlueprintRig.Create(car, new VehicleBlueprint(TestWorld.LoadTrailer("semi_mega"))));
        Assert.Null(BlueprintRig.Create(car, car));
    }

    [Fact]
    public void EveryTrailerGoesWithSomeVehicle()
    {
        foreach (var trailer in Trailers)
        {
            Assert.Contains(DrivetrainLayoutTests.Models, tow => BlueprintRig.HitchFor(TestWorld.Load(tow), TestWorld.LoadTrailer(trailer)) != null);
        }
    }
}

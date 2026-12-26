using System.Numerics;
using Slowtrip.Vehicles.Definitions;
using Slowtrip.Vehicles.Display;
using Xunit;

namespace Slowtrip.Vehicles.Tests;

/// <summary>The film of a trailer on its hitch, and of what is loaded on it.</summary>
public class TowedRideTests(ITestOutputHelper output)
{
    private const float Frame = 1f / 60f;

    public static TheoryData<string, string> Pairs => TrailerBlueprintTests.Pairs;

    private static BlueprintRide Ride(string tow, string trailer, string? load = null) =>
        new(TrailerBlueprintTests.Rig(tow, trailer), load != null ? new VehicleBlueprint(TestWorld.Load(load)) : null);

    [Theory]
    [MemberData(nameof(Pairs))]
    public void TheTrailerStaysOnItsHitchAndOnItsWheels(string tow, string trailer)
    {
        var ride = Ride(tow, trailer);
        var rig = ride.Rig!;
        var (_, mostPitch, mostRoll) = rig.Trailer.Definition.Trailer!.Coupling.Freedom();
        var (deepest, apart, pitched, rolled, highest) = (0f, 0f, 0f, 0f, 0f);
        while (ride.Laps < 2)
        {
            ride.Advance(Frame);
            ride.Arrange(1f);
            var body = ride.Towed!.Body;
            Assert.True(float.IsFinite(body.M11) && float.IsFinite(body.M42));
            if (ride.Time > ride.Departure)
            {
                apart = MathF.Max(apart, Vector3.Distance(Vector3.Transform(rig.HitchPoint, ride.Body), Vector3.Transform(rig.Coupler, body)));
                pitched = MathF.Max(pitched, MathF.Abs(MathF.Asin(body.M32) - MathF.Asin(ride.Body.M32)));
                rolled = MathF.Max(rolled, MathF.Abs(MathF.Asin(body.M12) - MathF.Asin(ride.Body.M12)));
            }

            for (var i = 0; i < rig.Trailer.Parts.Length; i++)
            {
                ref readonly var part = ref rig.Trailer.Parts[i];
                if (part.Kind == BlueprintPartKind.Tire)
                {
                    var low = Vector3.Transform(part.Center, ride.Towed.Parts[i]) - new Vector3(0f, part.HalfExtents.Y, 0f);
                    var over = low.Y - ride.GroundAt(low.X, low.Z);
                    (deepest, highest) = (MathF.Max(deepest, -over), MathF.Max(highest, over));
                }
            }
        }

        output.WriteLine($"{tow} + {trailer}: {ride.Duration:F0} s, {apart * 1000f:F0} mm apart, pitch {pitched * 57.3f:F0}/{mostPitch}, roll {rolled * 57.3f:F0}/{mostRoll}, {deepest * 100f:F0} cm under, {highest:F2} m over, tow flies {ride.TakeOff:F1} to {ride.Landing:F1}");
        Assert.InRange(apart, 0f, 0.01f);
        Assert.InRange(pitched * 57.3f, 0f, mostPitch + 2f);
        Assert.InRange(rolled * 57.3f, 0f, mostRoll + 1f);
        Assert.InRange(deepest, 0f, 0.15f);
        Assert.InRange(highest, 0f, 2.5f);
        Assert.InRange(ride.Landing - ride.TakeOff, 0.5f, 14f);
    }

    [Theory]
    [InlineData("suv_compact", "trailer_compact")]
    [InlineData("tractor_6x4", "semi_lowbed")]
    [InlineData("pickup_hd_ifs_leaf", "trailer_gooseneck_camper")]
    public void ItBacksUpToTheTrailerThenDrivesOff(string tow, string trailer)
    {
        var ride = Ride(tow, trailer);
        ride.Arrange(1f);
        var standing = ride.Towed!.Body;
        Assert.Equal(0f, standing.M42, 1e-3f); // On its own wheels and legs.
        Assert.True(standing.M43 > ride.Rig!.Placement.M43 + 3f);
        Assert.Equal(0f, ride.Towed.Motion.LegsUp);
        ride.Seek(BlueprintRide.Coupling);
        Assert.Equal(0f, ride.Distance, 0.01f);
        ride.Seek(ride.Departure);
        ride.Arrange(1f);
        Assert.Equal(1f, ride.Towed.Motion.LegsUp, 0.01f);
        Assert.Equal(ride.Rig.Placement.M42, ride.Towed.Body.M42, 0.03f);
        ride.Seek(ride.Departure + 4f);
        Assert.True(ride.Distance > 5f);
    }

    [Theory]
    [InlineData("pickup_ifs", "trailer_car")]
    [InlineData("tractor_6x4", "semi_lowbed")]
    [InlineData("tractor_6x4", "semi_flatbed")]
    public void ALoadDrivesUpTheRampsAndStaysOnTheFloor(string tow, string trailer)
    {
        var fleet = DrivetrainLayoutTests.Models.Select(m => TestWorld.Load((string)m)).ToArray();
        var d = TestWorld.LoadTrailer(trailer);
        var load = RideLoad.Pick(fleet, d, TestWorld.Load(tow));
        Assert.NotNull(load);
        Assert.NotEqual(VehicleCategory.Tractor, load.Category);
        var deck = d.Trailer!.Deck!;
        var (front, rear) = RideLoad.Room(d);
        output.WriteLine($"{trailer} carries {load.Id}, {load.Chassis.Length:F2} m on {rear - front:F2} m");
        if (deck.Ramps.Stow == RampStow.Upright || deck.NeckRampLength > 0f)
        {
            Assert.True(load.Chassis.Length < rear - front); // Through no ramp.
        }

        var ride = Ride(tow, trailer, load.Id);
        ride.Arrange(1f);
        Assert.Equal(0f, ride.Loaded!.Body.M42, 1e-3f); // On the ground, behind it.
        Assert.True(ride.Straps.IsEmpty);

        ride.Seek(ride.Departure - 0.05f);
        ride.Arrange(1f);
        Assert.InRange(ride.Towed!.Motion.Ramps, 0f, 0.01f);
        Assert.Equal(1f, ride.Strapped);
        Assert.Equal(4, ride.Straps.Length);

        Matrix4x4.Invert(ride.Towed.Body, out var back);
        var place = ride.Loaded.Body * back;
        Assert.Equal(d.Chassis.BeltHeight, place.M42, 0.02f);
        Assert.Equal((front + rear) * 0.5f, place.M43 - load.Chassis.BodyForward, 0.02f);
        ride.Seek(ride.Duration * 0.7f);
        ride.Arrange(1f);
        Matrix4x4.Invert(ride.Towed.Body, out back);
        Assert.Equal(0f, Vector3.Distance(place.Translation, (ride.Loaded.Body * back).Translation), 0.01f);
    }

    [Theory]
    [InlineData("suv_compact", "trailer_compact")]
    [InlineData("tractor_4x2", "semi_curtain")]
    public void AnyMomentIsTheSameAsWhenPlayed(string tow, string trailer)
    {
        var played = Ride(tow, trailer);
        var sought = Ride(tow, trailer);
        for (var frame = 1; played.Time < played.Duration - 0.1f; frame++)
        {
            played.Advance(Frame);
            if (frame % 97 != 0)
            {
                continue;
            }

            played.Arrange(1f);
            sought.Seek(played.Time);
            sought.Arrange(1f);
            Assert.Equal(played.Distance, sought.Distance, 0.08f);
            Assert.Equal(played.Towed!.Body.M42, sought.Towed!.Body.M42, 0.05f);
            Assert.Equal(played.Towed.Body.M32, sought.Towed.Body.M32, 0.02f);
        }
    }

    [Theory]
    [MemberData(nameof(Pairs))]
    public void ATrailerThatStarsHasItsOwnJump(string tow, string trailer)
    {
        var rig = TrailerBlueprintTests.Rig(tow, trailer);
        var (first, second) = (new BlueprintRide(rig), new BlueprintRide(rig, trailerStars: true));
        output.WriteLine($"{tow} + {trailer}: {first.TakeOff:F1} to {first.Landing:F1}, trailer {second.TakeOff:F1} to {second.Landing:F1}");
        Assert.True(second.TakeOff > first.TakeOff + 0.5f); // It comes to the ramp later.
        Assert.InRange(second.Landing - second.TakeOff, 2f, 12f);
        Assert.True(second.Landing < 94f);
        var slow = 0f;
        while (second.Laps < 2)
        {
            second.Advance(Frame);
            slow += second.Laps == 1 && second.Place > second.TakeOff && second.Place < second.Landing ? Frame : 0f;
        }

        output.WriteLine($"  {slow:F1} s in the air");
        Assert.InRange(slow, 2f, 6f);
    }

    [Fact]
    public void ACameraThatGoesAlongDoesNotFeelTheBumps()
    {
        var ride = new BlueprintRide(TrailerBlueprintTests.Rig("pickup_hd_ifs_leaf", "trailer_gooseneck_camper"), trailerStars: true);
        var (last, speed) = (ride.TowedRise, 0f);
        while (ride.Laps < 2)
        {
            ride.Advance(Frame);
            var now = (ride.TowedRise - last) / Frame;
            Assert.InRange(MathF.Abs(now - speed), 0f, 0.35f); // m/s, from one frame to the next.
            (last, speed) = (ride.TowedRise, now);
        }
    }

    [Fact]
    public void DoorsOpenOnTheLastLapThenShut()
    {
        var ride = new BlueprintRide(new VehicleBlueprint(TestWorld.Load("van_camper_4x4")));
        var widest = 0f;
        while (ride.Laps < 2)
        {
            ride.Advance(Frame);
            ride.Arrange(1f);
            Assert.True(ride.Laps == 1 || ride.Driven.Motion.Doors == 0f);
            widest = MathF.Max(widest, ride.Driven.Motion.Doors);
        }

        Assert.Equal(1f, widest);
        Assert.Equal(0f, ride.Driven.Motion.Doors);
    }

    [Fact]
    public void RearAxlesThatSteerTurnAgainstTheFrontOnes()
    {
        var blueprint = new VehicleBlueprint(TestWorld.Load("military_10x10"));
        var ride = new BlueprintRide(blueprint);
        var most = 0f;
        while (ride.Laps < 2)
        {
            ride.Advance(Frame);
            ride.Arrange(1f);
            var (front, rear) = (Turn(0), Turn(8));
            Assert.True(front * rear <= 1e-3f);
            most = MathF.Max(most, MathF.Abs(rear));
        }

        Assert.True(most > 0.1f);

        float Turn(int wheel)
        {
            for (var i = 0; i < blueprint.Parts.Length; i++)
            {
                if (blueprint.Parts[i].Kind == BlueprintPartKind.Wheel && blueprint.Parts[i].Index == wheel)
                {
                    return ride.Parts[i].M31;
                }
            }

            return 0f;
        }
    }

    [Fact]
    public void TowingDoesNotAllocate()
    {
        var ride = Ride("tractor_6x4", "semi_lowbed", "pickup_ifs");
        ride.Advance(Frame);
        ride.Arrange(0.5f);
        var before = GC.GetAllocatedBytesForCurrentThread();
        for (var i = 0; i < 200; i++)
        {
            ride.Advance(Frame * 4f);
            ride.Arrange(0.5f);
            ride.PlaceSmoke(0.5f);
        }

        ride.Seek(12f);
        Assert.Equal(0, GC.GetAllocatedBytesForCurrentThread() - before);
    }
}

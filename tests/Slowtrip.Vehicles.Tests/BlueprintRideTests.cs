using System.Numerics;
using Slowtrip.Vehicles.Display;
using Xunit;

namespace Slowtrip.Vehicles.Tests;

public class BlueprintRideTests(ITestOutputHelper output)
{
    private const float Frame = 1f / 60f;

    public static TheoryData<string> Models => DrivetrainLayoutTests.Models;

    private static BlueprintRide Ride(string model) => new(new VehicleBlueprint(TestWorld.Load(model)));

    [Theory]
    [MemberData(nameof(Models))]
    public void ItJumpsAndStaysOnItsWheels(string model)
    {
        var ride = Ride(model);
        Assert.InRange(ride.TakeOff, RideTrack.Lip - 4f, RideTrack.Lip + 1f);
        Assert.InRange(ride.Landing - ride.TakeOff, 1.5f, 14f);
        var time = 0f;
        var highest = 0f;
        var steepest = 0f;
        while (ride.Laps < 2)
        {
            ride.Advance(Frame);
            ride.Arrange(1f);
            time += Frame;
            var middle = Vector3.Transform(new Vector3(0f, 0.5f, 0f), ride.Body);
            var up = Vector3.TransformNormal(Vector3.UnitY, ride.Body);
            highest = MathF.Max(highest, middle.Y);
            steepest = MathF.Max(steepest, MathF.Acos(Math.Clamp(up.Y, -1f, 1f)));
            Assert.InRange(middle.Y / ride.Track.Scale, -0.5f, 8f);
        }

        output.WriteLine($"{model}: flies {ride.TakeOff:F1} to {ride.Landing:F1}, scale {ride.Track.Scale:F2}, two laps {time:F1} s, highest {highest:F2} m, steepest {steepest * 57.3f:F0} deg");
        Assert.InRange(steepest, 0f, 0.85f);
    }

    [Theory]
    [MemberData(nameof(Models))]
    public void WheelsFollowTheGround(string model)
    {
        var blueprint = new VehicleBlueprint(TestWorld.Load(model));
        var ride = new BlueprintRide(blueprint);
        while (ride.Laps < 1)
        {
            ride.Advance(Frame);
            ride.Arrange(1f);
            for (var i = 0; i < blueprint.Parts.Length; i++)
            {
                ref readonly var part = ref blueprint.Parts[i];
                if (part.Kind == BlueprintPartKind.Tire)
                {
                    var low = Vector3.Transform(part.Center, ride.Parts[i]) - new Vector3(0f, part.HalfExtents.Y, 0f);
                    Assert.True(low.Y > ride.GroundAt(low.X, low.Z) - 0.12f, $"wheel {part.Index} {ride.GroundAt(low.X, low.Z) - low.Y:F2} m under at {ride.Place:F1}");
                }
            }
        }
    }

    [Theory]
    [MemberData(nameof(Models))]
    public void AFrontWinchPullsItUpTheHill(string model)
    {
        var d = TestWorld.Load(model);
        var ride = Ride(model);
        Assert.Equal(d.Winches.Any(w => w.Side == Definitions.VehicleSide.Front), ride.Track.HasHill);
        var hooked = 0f;
        var length = float.MaxValue;
        while (ride.Laps < 1)
        {
            ride.Advance(Frame);
            ride.Arrange(1f);
            if (ride.CableReach < 1f)
            {
                continue;
            }

            var now = Vector3.Distance(ride.CableStart, ride.Anchor);
            Assert.True(now < length, $"The cable gets longer at {ride.Place:F1}");
            length = now;
            hooked += Frame;
        }

        output.WriteLine($"{model}: hooked {hooked:F1} s, {length:F1} m left");
        Assert.True(ride.Track.HasHill ? hooked > 6f : hooked == 0f);
        Assert.Equal(0f, ride.CableReach);
    }

    [Theory]
    [MemberData(nameof(Models))]
    public void AnyMomentIsTheSameAsWhenPlayed(string model)
    {
        var watch = System.Diagnostics.Stopwatch.StartNew();
        var played = Ride(model);
        output.WriteLine($"{model}: made in {watch.Elapsed.TotalMilliseconds:F0} ms, lasts {played.Duration:F1} s");
        var sought = Ride(model);
        sought.Seek(sought.Duration * 0.9f); // From ahead: it goes back.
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
            Assert.Equal(played.Time, sought.Time, 0.002f);
            Assert.Equal(played.Distance, sought.Distance, 0.08f); // A step, at most.
            Assert.Equal(played.Body.M42, sought.Body.M42, 0.05f);
        }

        sought.Seek(float.MaxValue);
        Assert.InRange(sought.Time, sought.Duration - 0.01f, sought.Duration + 0.01f);
        sought.Seek(-1f);
        Assert.Equal(0f, sought.Distance);
    }

    [Fact]
    public void ScatteredThenWhole()
    {
        var blueprint = new VehicleBlueprint(TestWorld.Load("pickup_ifs"));
        var ride = new BlueprintRide(blueprint);
        ride.Arrange(0f);
        Assert.All(Enumerable.Range(0, blueprint.Parts.Length), i => Assert.True(Away(i) > 1f));
        var before = Enumerable.Range(0, blueprint.Parts.Length).Select(Away).ToArray();
        ride.Arrange(0.02f);
        Assert.All(Enumerable.Range(0, blueprint.Parts.Length), i => Assert.True(Away(i) < before[i] - 0.05f)); // All on their way at once: none hangs in the air.
        ride.Arrange(1f);
        Assert.All(Enumerable.Range(0, blueprint.Parts.Length), i => Assert.True(Away(i) < 0.5f));

        float Away(int i) => Vector3.Distance(blueprint.Parts[i].Center, Vector3.Transform(blueprint.Parts[i].Center, ride.Parts[i]));
    }

    [Theory]
    [MemberData(nameof(Models))]
    public void TheSteeringWheelTurnsWithTheFrontWheels(string model)
    {
        var blueprint = new VehicleBlueprint(TestWorld.Load(model));
        var ride = new BlueprintRide(blueprint);
        var parts = blueprint.Parts.ToArray();
        var steering = Array.FindIndex(parts, p => p.Kind == BlueprintPartKind.SteeringWheel);
        var hinge = blueprint.Definition.Articulation;
        var behind = hinge is { HingedAhead: false }; // It is the rear frame that turns under the other one, and the other way.
        var front = behind ? Array.FindLastIndex(parts, p => p.Kind == BlueprintPartKind.Wheel) : Array.FindIndex(parts, p => p.Kind == BlueprintPartKind.Wheel);
        var most = 0f;
        var last = 0f;
        while (ride.Laps < 2)
        {
            ride.Advance(Frame);
            ride.Arrange(1f);
            Assert.InRange(MathF.Abs(ride.Steering - last) * blueprint.Definition.Driver.Wheel.LockAngle * MathF.PI / 180f, 0f, SteeringMotion.MaxWheelSpeed * Frame);
            last = ride.Steering;
            most = MathF.Max(most, MathF.Abs(last));
            Assert.True(Vector3.Distance(Vector3.Transform(parts[steering].Center, ride.Parts[steering]), Vector3.Transform(parts[steering].Center, ride.Body)) < 1e-3f);
            if (MathF.Abs(last) > 0.02f)
            {
                var ahead = Vector3.TransformNormal(-Vector3.UnitZ, ride.Parts[front]) - Vector3.TransformNormal(-Vector3.UnitZ, ride.Body);
                Assert.Equal(MathF.Sign(last) * (behind ? -1 : 1), MathF.Sign(ahead.X)); // Right is +X.
            }
        }

        output.WriteLine($"{model}: {most:F2} of the lock at most");
        Assert.InRange(most, 0.05f, 0.4f);
    }

    [Theory]
    [MemberData(nameof(Models))]
    public void ItSmokesFromThePipesOnceTheEngineRuns(string model)
    {
        var blueprint = new VehicleBlueprint(TestWorld.Load(model));
        var ride = new BlueprintRide(blueprint);
        var exhaust = blueprint.Definition.Engine.Exhaust;
        var most = 0;
        while (ride.Laps < 2)
        {
            ride.Advance(Frame);
            ride.Arrange(1f);
            ride.PlaceSmoke(0f);
            most = Math.Max(most, ride.Smoke.Length);
            if (ride.Time < 2.5f)
            {
                Assert.Equal(0, ride.Smoke.Length);
            }
            else if (ride.Time > 3f && ride.Laps == 0)
            {
                Assert.True(ride.Smoke.Length > 0);
                var tip = Vector3.Transform(exhaust.Path[^1].Position, ride.Body);
                Assert.InRange(Vector3.Distance(ride.Smoke[0].Center, tip), 0f, 1f); // The newest first.
            }

            foreach (var puff in ride.Smoke)
            {
                Assert.InRange(puff.Opacity, 0f, 1f);
                Assert.InRange(puff.Radius, 0.05f, 2f);
            }
        }

        output.WriteLine($"{model}: {most} puffs at most");
        Assert.InRange(most, 1, RideSmoke.MaxPuffs);
        Assert.InRange(RideSmoke.MaxPuffs, 1, 96); // HologramRenderer.MaxParts.
    }

    [Fact]
    public void TheSmokeOfAnyMomentIsTheSameAsWhenPlayed()
    {
        var played = Ride("race_gt3"); // Two pipes.
        var sought = Ride("race_gt3");
        while (played.Time < played.Duration * 0.7f)
        {
            played.Advance(1f / 240f);
        }

        sought.Seek(played.Time);
        played.Arrange(1f);
        sought.Arrange(1f);
        played.PlaceSmoke(0.5f);
        sought.PlaceSmoke(0.5f);
        Assert.InRange(Math.Abs(played.Smoke.Length - sought.Smoke.Length), 0, 2);
        Assert.True(Vector3.Distance(played.Smoke[^1].Center, sought.Smoke[^1].Center) < 0.3f);
    }

    [Fact]
    public void TheTrackClosesOnItself()
    {
        var track = new RideTrack(TestWorld.Load("pickup_ifs"));
        for (var x = -6f; x <= 6f; x += 1.5f)
        {
            Assert.Equal(track.Height(x, 0.001f), track.Height(x, track.Length - 0.001f), 0.01f);
            Assert.Equal(track.Height(x, 10f), track.Height(x, 10f + track.Length), 0.01f);
        }
    }

    [Fact]
    public void RidingDoesNotAllocate()
    {
        var ride = Ride("military_10x10");
        ride.Advance(Frame);
        ride.Arrange(0.5f);
        var before = GC.GetAllocatedBytesForCurrentThread();
        for (var i = 0; i < 100; i++)
        {
            ride.Advance(Frame);
            ride.Arrange(0.5f);
            ride.PlaceSmoke(0.5f);
            ride.Seek(i * 0.5f);
        }

        Assert.Equal(0, GC.GetAllocatedBytesForCurrentThread() - before);
    }
}

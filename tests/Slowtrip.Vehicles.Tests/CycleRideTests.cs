using System.Numerics;
using Slowtrip.Vehicles.Display;
using Xunit;

namespace Slowtrip.Vehicles.Tests;

/// <summary>A bicycle on the track of its film.</summary>
public class CycleRideTests
{
    private static CycleRide Create(string id) => new(new VehicleBlueprint(TestWorld.LoadCycle(id)));

    [Theory]
    [InlineData("bike_road")]
    [InlineData("bike_mtb")]
    public void Wheels_StayOnTheTrackAndTheBodyRigid(string id)
    {
        var ride = Create(id);
        var wheels = ride.Body.Blueprint.Wheels;
        var radius = ride.Body.Blueprint.Definition.Axles[0].Wheel.Radius;
        for (var time = 0f; time < ride.Duration; time += 1f / 60f)
        {
            ride.Seek(time);
            Assert.Equal(1f, ride.Carriage.GetDeterminant(), 0.001f);
            var rear = Vector3.Transform(wheels[2].Center, ride.Carriage);
            var front = Vector3.Transform(wheels[0].Center, ride.Carriage);
            Assert.Equal(radius, Gap(rear), 0.02f);
            Assert.Equal(radius, Gap(front), 0.02f);
        }

        // From a hub to the middle line of the track near it.
        float Gap(Vector3 hub)
        {
            var least = float.MaxValue;
            for (var at = ride.Place - 1.5f; at < ride.Place + 1.5f; at += 0.02f)
            {
                least = MathF.Min(least, Vector3.Distance(hub, ride.Track.At(at).Position));
            }

            return least;
        }
    }

    [Theory]
    [InlineData("bike_road")]
    [InlineData("bike_mtb")]
    public void Motion_IsSmoothAndEveryMomentIsTheSameHoweverReached(string id)
    {
        var ride = Create(id);
        Assert.InRange(ride.Duration, 18f, 45f);
        var last = ride.Body.Body;
        for (var i = 1; i / 240f < ride.Duration; i++)
        {
            ride.Seek(i / 240f);
            var body = ride.Body.Body;
            Assert.True(Vector3.Distance(last.Translation, body.Translation) < 0.1f, $"{ride.Place}");
            Assert.True(Vector3.Dot(Vector3.TransformNormal(Vector3.UnitY, last), Vector3.TransformNormal(Vector3.UnitY, body)) > 0.995f, $"{ride.Place}");
            last = body;
        }

        ride.Seek(12f);
        var part = ride.Body.Parts[1];
        ride.Seek(3f);
        ride.Seek(12f);
        Assert.Equal(part, ride.Body.Parts[1]);
    }

    [Theory]
    [InlineData("bike_road")]
    [InlineData("bike_mtb")]
    public void Parts_AreInPlaceOnceItIsWholeAndAfterItsTrick(string id)
    {
        var ride = Create(id);
        foreach (var place in (ReadOnlySpan<float>)[CycleRide.Whole + 0.5f, CycleTrack.Loop, CycleTrack.Lip, CycleTrack.Landing + 0.5f])
        {
            ride.Seek(ride.TimeAt(place));
            Assert.True(Vector3.Distance(ride.Body.Parts[0].Translation, ride.Carriage.Translation) < 0.001f, $"{place}");
        }
    }

    [Fact]
    public void Riding_AllocatesNothing()
    {
        var ride = Create("bike_mtb");
        ride.Seek(1f);
        var before = GC.GetAllocatedBytesForCurrentThread();
        for (var i = 0; i < 1000; i++)
        {
            ride.Seek(i * 0.02f);
        }

        Assert.Equal(before, GC.GetAllocatedBytesForCurrentThread());
    }
}

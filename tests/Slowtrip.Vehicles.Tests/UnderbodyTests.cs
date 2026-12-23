using System.Numerics;
using Slowtrip.Vehicles.Simulation;
using Xunit;

namespace Slowtrip.Vehicles.Tests;

/// <summary>Obstacles between the wheels: axles, differentials, springs and arms meet them.</summary>
public sealed class UnderbodyTests
{
    private const float Face = -4.5f; // World Z of the obstacle's near side; vehicles face -Z.

    /// <summary>A post no wheel touches, higher than the axle but under the body, stops the vehicle at its front axle.</summary>
    [Theory]
    [InlineData("pickup_hd_coil_leaf", 0f, 0.55f, 1.5f)]
    [InlineData("pickup_hd_coil_leaf", 0f, 0.55f, 5f)]
    [InlineData("pickup_hd_coil_leaf", 0.3f, 0.55f, 3f)]
    [InlineData("pickup_ifs", 0.56f, 0.48f, 1.5f)]
    [InlineData("pickup_ifs", 0.56f, 0.48f, 5f)]
    [InlineData("pickup_hd_ifs_leaf", 0.57f, 0.58f, 3f)]
    public void Post_StopsTheFrontAxle(string id, float x, float height, float speed)
    {
        using var world = new TestWorld();
        AddHump(world, x, 0.06f, height, top: 0.3f, slope: 0f);
        var definition = TestWorld.Load(id);
        var vehicle = Start(world, id);
        var thrown = 0f;
        var back = 0f;
        for (var step = 0; step < 600; step++)
        {
            Drive(world, vehicle, speed);
            thrown = MathF.Max(thrown, vehicle.Body.LinearVelocity.Y);
            back = MathF.Min(back, vehicle.ForwardSpeed);
        }

        var axle = vehicle.Body.Position.Z - definition.Axles[0].Forward;
        Assert.True(axle > Face - 0.25f, // It may slew round a post off its centre line.
             $"Front axle {Face - axle:F2} m past the post's face.");
        Assert.True(axle < Face + 0.6f, $"Stopped {axle - Face:F2} m short of the post.");
        Assert.True(thrown < 1f, $"Thrown up at {thrown:F1} m/s.");
        Assert.True(back > -0.4f, $"Thrown back at {back:F1} m/s.");
    }

    /// <summary>A sloped hump between the wheels lifts what passes over it: no part goes through it, the vehicle crosses.</summary>
    [Theory]
    [InlineData("pickup_hd_coil_leaf", 0f, 0.42f)] // Under both differentials: higher, it would leave the front wheels hanging.
    [InlineData("pickup_hd_coil_leaf", 0.6f, 0.36f)]
    [InlineData("pickup_ifs", 0.56f, 0.45f)]
    [InlineData("pickup_hd_ifs_leaf", 0f, 0.48f)]
    public void Hump_LiftsThePartsOverIt(string id, float x, float height)
    {
        using var world = new TestWorld();
        AddHump(world, x, 0.05f, height, top: 0.3f, slope: 1.2f);
        var vehicle = Start(world, id);
        var parts = UnderbodyPart.Build(vehicle.Definition, vehicle.Layout);
        var deepest = 0f;
        var thrown = 0f;
        for (var step = 0; step < 1200; step++)
        {
            Drive(world, vehicle, 1.5f);
            thrown = MathF.Max(thrown, vehicle.Body.LinearVelocity.Y);
            foreach (var part in parts)
            {
                var rise = part.Rise(vehicle.Wheels[part.Axle * 2].Compression, vehicle.Wheels[(part.Axle * 2) + 1].Compression);
                var center = vehicle.Body.Position + Vector3.Transform(part.Center + new Vector3(0f, rise, 0f), vehicle.Body.Rotation);
                if (MathF.Abs(center.X - x) < part.HalfWidth && center.Z < Face - 1.2f && center.Z > Face - 1.5f)
                {
                    deepest = MathF.Max(deepest, height - (center.Y - part.Radius));
                }
            }
        }

        Assert.True(TestWorld.Progress(vehicle) > 9f, $"Stuck at {TestWorld.Progress(vehicle):F1} m.");
        Assert.True(deepest < 0.03f, $"A part went {deepest:F3} m into the hump.");
        Assert.True(thrown < 1.2f, $"Thrown up at {thrown:F1} m/s.");
    }

    /// <summary>Stopped with the front axle on a block: it rests there, still, and falls asleep.</summary>
    [Theory]
    [InlineData("pickup_hd_coil_leaf", 0f)]
    [InlineData("pickup_hd_coil_leaf", 0.4f)]
    [InlineData("pickup_ifs", 0.56f)]
    public void RestingOnABlock_SettlesAndSleeps(string id, float x)
    {
        var definition = TestWorld.Load(id);
        var height = definition.Axles[0].Wheel.Radius + 0.02f;
        using var world = new TestWorld();
        var z = -definition.Axles[0].Forward;
        AddHump(world, x, 0.05f, height, top: 0.4f, slope: 0f, face: z + 0.2f);
        var vehicle = new Vehicle(definition, world.World, new Vector3(0f, 0.3f, 0f), Quaternion.Identity);
        world.Run(vehicle, 6f);
        var before = vehicle.Body.Position;
        world.Run(vehicle, 2f);
        Assert.True(Vector3.Distance(before, vehicle.Body.Position) < 0.002f, "Still moving.");
        Assert.False(vehicle.Body.IsActive);
        var share = (vehicle.Wheels[0].Load + vehicle.Wheels[1].Load) / (2f * vehicle.Layout[0].StaticLoad);
        Assert.True(share < 0.9f, $"The front tires still carry {share:P0} of their load.");
    }

    /// <summary>Every axle the engine can drive has its differential, on the axle or in the body between independent wheels; the others have none.</summary>
    [Theory]
    [InlineData("truck_6x6", 3, 0)]
    [InlineData("military_10x10", 5, 0)]
    [InlineData("pickup_hd_coil_leaf", 2, 0)]
    [InlineData("pickup_hd_ifs_leaf", 1, 1)]
    [InlineData("pickup_ifs", 0, 2)]
    [InlineData("race_gt3", 0, 1)]
    [InlineData("suv_compact", 0, 1)]
    public void Differentials_OnEveryAxleThatCanBeDriven(string id, int onAxles, int onFrame)
    {
        using var world = new TestWorld();
        var vehicle = world.Spawn(TestWorld.Load(id));
        var parts = UnderbodyPart.Build(vehicle.Definition, vehicle.Layout);

        Assert.Equal(onAxles, parts.Count(p => p.Radius == p.HalfWidth && p.Center.X == 0f));
        Assert.Equal(onFrame, vehicle.Colliders.ToArray().Count(b => b.HalfExtents == new Vector3(UnderbodyPart.FrameDifferentialRadius)));
    }

    private static Vehicle Start(TestWorld world, string id)
    {
        var vehicle = world.Spawn(TestWorld.Load(id));
        world.Run(vehicle, 1f);
        vehicle.ToggleEngine();
        vehicle.ToggleHandbrake();
        vehicle.ToggleFourWheelDrive();
        return vehicle;
    }

    private static void Drive(TestWorld world, Vehicle vehicle, float speed)
    {
        vehicle.Controls = new VehicleControls { Drive = vehicle.ForwardSpeed < speed ? 0.6f : 0f };
        world.Run(vehicle, TestWorld.Step);
    }

    /// <summary>A bar along Z, its cross-section a rectangle, its ends sloped over <paramref name="slope"/> metres.</summary>
    private static void AddHump(TestWorld world, float x, float halfWidth, float height, float top, float slope, float face = Face)
    {
        var (l, r) = (x - halfWidth, x + halfWidth);
        var (z1, z2, z3) = (face - slope, face - slope - top, face - (2f * slope) - top);
        Vector3[] v =
        [
            new(l, 0f, face), new(r, 0f, face), new(l, height, z1), new(r, height, z1),
            new(l, height, z2), new(r, height, z2), new(l, 0f, z3), new(r, 0f, z3),
        ];
        int[] i = [0, 1, 3, 0, 3, 2, 2, 3, 5, 2, 5, 4, 4, 5, 7, 4, 7, 6, 1, 7, 5, 1, 5, 3, 0, 2, 4, 0, 4, 6];
        world.World.AddStaticMesh(v, i);
    }
}

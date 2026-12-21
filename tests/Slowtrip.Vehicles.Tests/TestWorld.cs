using System.Numerics;
using Slowtrip.Physics;
using Slowtrip.Vehicles.Definitions;
using Slowtrip.Vehicles.Simulation;

namespace Slowtrip.Vehicles.Tests;

/// <summary>A physics world with one large ground plane, optionally tilted, and helpers to run vehicles on it.</summary>
internal sealed class TestWorld : IDisposable
{
    public const float Step = 1f / 120f;

    public TestWorld(float slopeDegrees = 0f)
    {
        World = new PhysicsWorld(256);

        // Ground rising towards -Z (uphill ahead of a vehicle facing -Z) by the given angle.
        const float Half = 200f;
        var rise = MathF.Tan(slopeDegrees * MathF.PI / 180f) * Half;
        Vector3[] vertices =
        [
            new(-Half, rise, -Half), new(Half, rise, -Half), new(-Half, -rise, Half), new(Half, -rise, Half),
        ];

        // Counter-clockwise seen from above: (0, 2, 1) and (1, 2, 3).
        World.AddStaticMesh(vertices, [0, 2, 1, 1, 2, 3]);
        World.OptimizeBroadPhase();
        Slope = slopeDegrees * MathF.PI / 180f;
    }

    public PhysicsWorld World { get; }

    public float Slope { get; }

    public float GroundHeight(float z) => -MathF.Tan(Slope) * z;

    public static VehicleDefinition Load(string id) =>
        VehicleDefinitionLoader.Parse(File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Vehicles", id + ".json")));

    /// <summary>Spawns a vehicle facing -Z (uphill on a slope), aligned with the ground.</summary>
    public Vehicle Spawn(VehicleDefinition definition, float x = 0f)
    {
        var rotation = Quaternion.CreateFromAxisAngle(Vector3.UnitX, Slope);
        return new Vehicle(definition, World, new Vector3(x, GroundHeight(0f) + 0.05f, 0f), rotation);
    }

    public void Run(Vehicle vehicle, float seconds)
    {
        var steps = (int)MathF.Round(seconds / Step);
        for (var i = 0; i < steps; i++)
        {
            vehicle.Step(World, Step);
            World.Step(Step);
            vehicle.EndStep();
        }
    }

    public void Dispose() => World.Dispose();
}

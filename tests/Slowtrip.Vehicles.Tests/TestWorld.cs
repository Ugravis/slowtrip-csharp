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
        : this(slopeDegrees, [])
    {
    }

    /// <summary>
    /// Ground rising towards -Z by <paramref name="slopeDegrees"/>, with bottomless square holes
    /// (plan view, metres) that leave a wheel hanging. Near the origin the ground is a grid of cells,
    /// holes cut out of it; farther out, plain quads.
    /// </summary>
    public TestWorld(float slopeDegrees, ReadOnlySpan<GroundHole> holes)
    {
        World = new PhysicsWorld(256);
        Slope = slopeDegrees * MathF.PI / 180f;
        var vertices = new List<Vector3>();
        var indices = new List<int>();
        const float Half = 1000f; // Room for long runs: a vehicle leaving the ground falls.
        const float Inner = 8f;
        if (holes.IsEmpty)
        {
            AddQuad(vertices, indices, -Half, Half, -Half, Half);
        }
        else
        {
            AddQuad(vertices, indices, -Half, Half, -Half, -Inner);
            AddQuad(vertices, indices, -Half, Half, Inner, Half);
            AddQuad(vertices, indices, -Half, -Inner, -Inner, Inner);
            AddQuad(vertices, indices, Inner, Half, -Inner, Inner);
            const float Cell = 0.1f;
            var cells = (int)MathF.Round(2f * Inner / Cell);
            for (var ix = 0; ix < cells; ix++)
            {
                for (var iz = 0; iz < cells; iz++)
                {
                    var x0 = -Inner + (ix * Cell);
                    var z0 = -Inner + (iz * Cell);
                    if (!InHole(holes, x0 + (0.5f * Cell), z0 + (0.5f * Cell)))
                    {
                        AddQuad(vertices, indices, x0, x0 + Cell, z0, z0 + Cell);
                    }
                }
            }
        }

        World.AddStaticMesh(vertices.ToArray(), indices.ToArray());
        World.OptimizeBroadPhase();
    }

    public PhysicsWorld World { get; }

    public float Slope { get; }

    public float GroundHeight(float z) => -MathF.Tan(Slope) * z;

    public static VehicleDefinition Load(string id) =>
        VehicleDefinitionLoader.Parse(File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Vehicles", id + ".json")));

    public static VehicleDefinition LoadTrailer(string id) =>
        VehicleDefinitionLoader.Parse(File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Trailers", id + ".json")));

    public static VehicleDefinition LoadCycle(string id) =>
        VehicleDefinitionLoader.Parse(File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Cycles", id + ".json")));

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

    /// <summary>Hole under one wheel of <paramref name="definition"/> as spawned: <paramref name="axle"/>, <paramref name="side"/> 0 left, 1 right; 3 m each way so the wheel stays over it while the vehicle moves (a ray-cast wheel climbing a vertical edge is violent).</summary>
    public static GroundHole HoleUnder(VehicleDefinition definition, int axle, int side)
    {
        var a = definition.Axles[axle];
        var x = (side == 0 ? -0.5f : 0.5f) * a.Track;
        var z = -a.Forward;
        return new GroundHole(x - 0.45f, x + 0.45f, z - 3f, z + 3f);
    }

    /// <summary>Distance travelled forward (along -Z, on the slope) since spawning at the origin.</summary>
    public static float Progress(Vehicle vehicle) => -vehicle.Body.Position.Z;

    private static bool InHole(ReadOnlySpan<GroundHole> holes, float x, float z)
    {
        foreach (var h in holes)
        {
            if (x > h.MinX && x < h.MaxX && z > h.MinZ && z < h.MaxZ)
            {
                return true;
            }
        }

        return false;
    }

    private void AddQuad(List<Vector3> vertices, List<int> indices, float x0, float x1, float z0, float z1)
    {
        // Counter-clockwise seen from above: (0, 2, 1) and (1, 2, 3).
        var first = vertices.Count;
        vertices.Add(new Vector3(x0, GroundHeight(z0), z0));
        vertices.Add(new Vector3(x1, GroundHeight(z0), z0));
        vertices.Add(new Vector3(x0, GroundHeight(z1), z1));
        vertices.Add(new Vector3(x1, GroundHeight(z1), z1));
        indices.AddRange([first, first + 2, first + 1, first + 1, first + 2, first + 3]);
    }

    public void Dispose() => World.Dispose();
}

/// <summary>Bottomless rectangular hole in the test ground, plan view (X, Z), metres.</summary>
internal readonly record struct GroundHole(float MinX, float MaxX, float MinZ, float MaxZ);

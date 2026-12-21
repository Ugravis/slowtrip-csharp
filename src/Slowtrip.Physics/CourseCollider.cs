using System.Numerics;
using Slowtrip.Sim.Courses;

namespace Slowtrip.Physics;

/// <summary>
/// Turns course solids into static Jolt meshes, one body per non-empty mesh, built in parallel. Same
/// triangles and winding as drawn, so wheel rays meet the faces that are seen. Build-time only: allocates.
/// </summary>
public static class CourseCollider
{
    public static void Build(PhysicsWorld world, ReadOnlySpan<CourseMesh> meshes)
    {
        var sources = meshes.ToArray();
        var prepared = new StaticMesh?[sources.Length];
        Parallel.For(0, sources.Length, i => prepared[i] = Prepare(sources[i]));
        foreach (var mesh in prepared)
        {
            if (mesh != null)
            {
                world.AddStaticMesh(mesh);
            }
        }

        world.OptimizeBroadPhase();
    }

    private static StaticMesh? Prepare(CourseMesh mesh)
    {
        if (mesh.TriangleCount == 0)
        {
            return null;
        }

        var vertices = mesh.Vertices;
        var positions = new Vector3[vertices.Length];
        for (var i = 0; i < positions.Length; i++)
        {
            positions[i] = vertices[i].Position;
        }

        return PhysicsWorld.PrepareStaticMesh(positions, mesh.Indices);
    }
}

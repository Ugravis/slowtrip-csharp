using System.Numerics;
using Slowtrip.Sim.Courses;
using Slowtrip.Sim.Terrain;

namespace Slowtrip.Physics;

/// <summary>
/// Turns course solids into static Jolt meshes, one body per non-empty mesh, built in parallel. Same
/// triangles and winding as drawn, so wheel rays meet the faces that are seen. Build-time only: allocates.
/// </summary>
public static class CourseCollider
{
    /// <param name="surface">What the mesh at an index is made of.</param>
    public static void Build(PhysicsWorld world, ReadOnlySpan<CourseMesh> meshes, Func<int, SurfaceKind> surface)
    {
        var sources = meshes.ToArray();
        var prepared = new StaticMesh?[sources.Length];
        Parallel.For(0, sources.Length, i => prepared[i] = Prepare(sources[i]));
        for (var i = 0; i < prepared.Length; i++)
        {
            if (prepared[i] is { } mesh)
            {
                world.AddStaticMesh(mesh, new UniformSurface(surface(i)));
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

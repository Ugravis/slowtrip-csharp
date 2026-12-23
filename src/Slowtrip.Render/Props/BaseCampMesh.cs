using System.Numerics;
using Slowtrip.Sim.Interactables;

namespace Slowtrip.Render.Props;

/// <summary>Dev look of an expedition's base camp: orange ridge tents, a few crates and a flag.</summary>
public static class BaseCampMesh
{
    private const int TentVertices = 21; // Two slopes, two gables, a door.

    private static readonly Vector3 CanvasColor = new(0.95f, 0.45f, 0.08f);
    private static readonly Vector3 GableColor = new(0.84f, 0.37f, 0.06f);
    private static readonly Vector3 DoorColor = new(0.16f, 0.13f, 0.12f);
    private static readonly Vector3 MastColor = new(0.62f, 0.64f, 0.67f);

    /// <summary>Vertices <see cref="Build"/> adds.</summary>
    public static int SolidVertices => (((BaseCamp.Crates * CrateMesh.Boxes) + 2) * PropMeshBuilder.BoxVertexCount) + (BaseCamp.Tents.Length * TentVertices);

    /// <param name="solid">Of an opaque <see cref="PropRenderer"/>.</param>
    public static void Build(ref PropMeshBuilder solid, in Interactable site)
    {
        var world = Matrix4x4.CreateFromQuaternion(site.Rotation) * Matrix4x4.CreateTranslation(site.Position);
        var boxes = BaseCamp.Boxes;
        for (var i = 0; i < BaseCamp.Crates; i++)
        {
            CrateMesh.Add(ref solid, boxes[i], world);
        }

        var mast = boxes[BaseCamp.Mast];
        var top = mast.Center + new Vector3(0f, mast.HalfExtents.Y, 0f);
        solid.AddBox(Matrix4x4.CreateTranslation(mast.Center) * world, mast.HalfExtents, MastColor);
        solid.AddBox(Matrix4x4.CreateTranslation(top + new Vector3(-0.55f, -0.35f, 0f)) * world, new Vector3(0.5f, 0.3f, 0.015f), CanvasColor);
        foreach (var tent in BaseCamp.Tents)
        {
            AddTent(ref solid, tent, world);
        }
    }

    /// <summary>A prism in its box: ridge along Z, door in the gable facing -Z.</summary>
    private static void AddTent(ref PropMeshBuilder solid, in LocalBox box, in Matrix4x4 world)
    {
        const float DoorWidth = 0.42f; // Shares of the gable.
        const float DoorHeight = 0.72f;
        const float DoorGap = 0.015f;
        var center = box.Center;
        var (x, y, z) = (box.HalfExtents.X, box.HalfExtents.Y, box.HalfExtents.Z);
        var inside = Vector3.Transform(center, world);
        var (frontLeft, frontRight, frontTop) = (Corner(-x, -y, -z, world), Corner(x, -y, -z, world), Corner(0f, y, -z, world));
        var (backLeft, backRight, backTop) = (Corner(-x, -y, z, world), Corner(x, -y, z, world), Corner(0f, y, z, world));
        solid.AddQuad(frontLeft, frontTop, backTop, backLeft, inside, CanvasColor);
        solid.AddQuad(frontRight, frontTop, backTop, backRight, inside, CanvasColor);
        solid.AddTriangle(frontLeft, frontRight, frontTop, inside, GableColor);
        solid.AddTriangle(backLeft, backRight, backTop, inside, GableColor);
        var sill = -y + 0.01f;
        solid.AddTriangle(Corner(-x * DoorWidth, sill, -z - DoorGap, world), Corner(x * DoorWidth, sill, -z - DoorGap, world),
            Corner(0f, -y + (2f * y * DoorHeight), -z - DoorGap, world), inside, DoorColor);

        Vector3 Corner(float dx, float dy, float dz, in Matrix4x4 toWorld) => Vector3.Transform(center + new Vector3(dx, dy, dz), toWorld);
    }
}

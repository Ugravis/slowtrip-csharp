using System.Numerics;
using Slowtrip.Sim.Interactables;

namespace Slowtrip.Render.Props;

/// <summary>Dev look of a supply depot: wooden crates, goods wrapped on pallets, blue drums.</summary>
public static class SupplyDepotMesh
{
    private const int DrumSegments = 12;
    private const float PalletHeight = 0.07f; // Half of it.

    private static readonly Vector3 WrapColor = new(0.72f, 0.76f, 0.80f);
    private static readonly Vector3 StrapColor = new(0.95f, 0.55f, 0.12f);
    private static readonly Vector3 PalletColor = new(0.62f, 0.47f, 0.29f);
    private static readonly Vector3 DrumColor = new(0.14f, 0.33f, 0.60f);
    private static readonly Vector3 DrumLidColor = new(0.20f, 0.42f, 0.72f);

    /// <summary>Vertices <see cref="Build"/> adds.</summary>
    public static int SolidVertices =>
        (((SupplyDepot.Crates * CrateMesh.Boxes) + (SupplyDepot.Pallets * 3)) * PropMeshBuilder.BoxVertexCount)
        + ((SupplyDepot.Boxes.Length - SupplyDepot.Crates - SupplyDepot.Pallets) * PropMeshBuilder.CylinderVertexCount(DrumSegments));

    /// <param name="solid">Of an opaque <see cref="PropRenderer"/>.</param>
    public static void Build(ref PropMeshBuilder solid, in Interactable site)
    {
        var world = Matrix4x4.CreateFromQuaternion(site.Rotation) * Matrix4x4.CreateTranslation(site.Position);
        var boxes = SupplyDepot.Boxes;
        for (var i = 0; i < boxes.Length; i++)
        {
            ref readonly var box = ref boxes[i];
            if (i < SupplyDepot.Crates)
            {
                CrateMesh.Add(ref solid, box, world);
            }
            else if (i < SupplyDepot.Crates + SupplyDepot.Pallets)
            {
                AddPallet(ref solid, box, world);
            }
            else
            {
                var upright = Matrix4x4.CreateRotationZ(MathF.PI * 0.5f) * Matrix4x4.CreateTranslation(box.Center) * world; // Cylinders lie along X.
                solid.AddCylinder(upright, box.HalfExtents.X, box.HalfExtents.Y, DrumSegments, DrumColor, DrumLidColor, DrumLidColor);
            }
        }
    }

    /// <summary>A wrapped load on its pallet, an orange strap around it.</summary>
    private static void AddPallet(ref PropMeshBuilder solid, in LocalBox box, in Matrix4x4 world)
    {
        const float Proud = 0.01f;
        var half = box.HalfExtents;
        var load = new Vector3(half.X - (2f * Proud), half.Y - PalletHeight - Proud, half.Z - (2f * Proud));
        var center = box.Center + new Vector3(0f, PalletHeight - Proud, 0f);
        solid.AddBox(Matrix4x4.CreateTranslation(box.Center with { Y = PalletHeight }) * world, new Vector3(half.X, PalletHeight, half.Z), PalletColor);
        solid.AddBox(Matrix4x4.CreateTranslation(center) * world, load, WrapColor);
        solid.AddBox(Matrix4x4.CreateTranslation(center) * world, new Vector3(0.05f, load.Y + Proud, load.Z + Proud), StrapColor);
    }
}

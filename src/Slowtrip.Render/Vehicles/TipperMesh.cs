using System.Numerics;
using Slowtrip.Render.Props;
using Slowtrip.Vehicles.Definitions;
using Slowtrip.Vehicles.Simulation;

namespace Slowtrip.Render.Vehicles;

/// <summary>
/// Dev look of what tips a bed: its rams and their anchors, the axis at its rear end, the hinges of its tailgate. Allocation-free.
/// </summary>
internal static class TipperMesh
{
    private const int Sides = 12;
    private const float AxisRadius = 0.045f;
    private const float HingeRadius = 0.028f;
    private const float PinRadius = 0.028f;
    private const float PinReach = 0.012f; // Out of the block, each side.
    private const float BlockHalf = 1.3f; // Of the blocks at both ends of a ram, in radii of its barrel.
    private const float GateInset = 0.004f; // Clear of the bed's own faces.

    private static readonly Vector3 BarrelColor = new(0.20f, 0.22f, 0.26f);
    private static readonly Vector3 BlockColor = new(0.14f, 0.15f, 0.17f);
    private static readonly Vector3 RodColor = new(0.86f, 0.88f, 0.92f); // And the axis, the hinges and the pins.

    /// <summary>With the block it pivots in, square to what holds it.</summary>
    public static void AddBarrel(ref PropMeshBuilder solid, RamDefinition ram, in RamPose pose, in Matrix4x4 world)
    {
        solid.AddRod(Vector3.Transform(pose.Base, world), Vector3.Transform(pose.Mouth, world), ram.Radius, Sides, BarrelColor);
        AddBlock(ref solid, ram, ram.Base.Position, world);
    }

    /// <summary>With the block it pivots in, square to the bed: it tilts with it.</summary>
    /// <param name="from">Where it starts to show.</param>
    /// <param name="tilted">The bed's space to the world.</param>
    public static void AddRod(ref PropMeshBuilder solid, RamDefinition ram, Vector3 from, Vector3 tip, in Matrix4x4 world, in Matrix4x4 tilted)
    {
        solid.AddRod(Vector3.Transform(from, world), Vector3.Transform(tip, world), ram.RodRadius, Sides, RodColor);
        AddBlock(ref solid, ram, ram.Tip.Position, tilted);
    }

    private static void AddBlock(ref PropMeshBuilder solid, RamDefinition ram, Vector3 anchor, in Matrix4x4 place)
    {
        var half = ram.Radius * BlockHalf;
        solid.AddBox(Matrix4x4.CreateTranslation(anchor) * place, new Vector3(half), BlockColor);
        AddPin(ref solid, anchor, half + PinReach, PinRadius, place);
    }

    /// <summary>The axis the bed turns about.</summary>
    public static void AddAxis(ref PropMeshBuilder solid, TipperDefinition tipper, in Matrix4x4 world) =>
        AddPin(ref solid, tipper.Pivot with { X = tipper.Bed.Offset }, tipper.Bed.Width * 0.5f, AxisRadius, world);

    /// <summary>What the tailgate hangs from.</summary>
    /// <param name="tilted">The bed's space to the world.</param>
    public static void AddHinge(ref PropMeshBuilder solid, TipperDefinition tipper, in Matrix4x4 tilted) =>
        AddPin(ref solid, tipper.Hinge, (tipper.Bed.Width * 0.5f) + HingeRadius, HingeRadius, tilted);

    public static Vector3 GateHalfExtents(TipperDefinition tipper) => tipper.Gate.HalfExtents - new Vector3(GateInset);

    private static void AddPin(ref PropMeshBuilder solid, Vector3 center, float half, float radius, in Matrix4x4 world)
    {
        var reach = new Vector3(half, 0f, 0f);
        solid.AddRod(Vector3.Transform(center - reach, world), Vector3.Transform(center + reach, world), radius, Sides, RodColor);
    }
}

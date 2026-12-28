using System.Numerics;
using Slowtrip.Render.Props;
using Slowtrip.Vehicles.Definitions;
using Slowtrip.Vehicles.Display;
using Slowtrip.Vehicles.Simulation;

namespace Slowtrip.Render.Vehicles;

/// <summary>Dev look of what joins the two frames of an articulated vehicle: the hinge pin through the plates of both, and the rams that fold them. Allocation-free.</summary>
internal static class ArticulationMesh
{
    private const int Sides = 12;
    private const float PinRadius = 0.05f;
    private const float PlateHalf = 0.02f; // Half its thickness.
    private const float PlateHalfWidth = 0.17f;
    private const float PlateReach = 0.3f; // From the pin to its frame.

    private static readonly Vector3 PlateColor = new(0.30f, 0.31f, 0.34f);
    private static readonly Vector3 BarrelColor = new(0.20f, 0.22f, 0.26f);
    private static readonly Vector3 RodColor = new(0.86f, 0.88f, 0.92f);

    public const int FrameBoxCount = 5;

    /// <summary>Its rails and their crossmembers, as those of the main frame, in vehicle space straight ahead. <paramref name="boxes"/> holds <see cref="FrameBoxCount"/>.</summary>
    public static void FrameBoxes(VehicleDefinition d, Span<PartBox> boxes)
    {
        const float Inner = 0.40f;
        const float Outer = UnderbodyPart.FrameHalfWidth;
        const float Half = 0.04f; // Of a crossmember, along the vehicle.
        var hinge = d.Articulation!;
        var (front, rear) = hinge.Rails;
        var (low, high) = hinge.HingedAhead ? (-front, -rear - PlateReach) : (-front + PlateReach, -rear);
        var middle = (d.RailsTop + d.RailsBottom) * 0.5f;
        var height = (d.RailsTop - d.RailsBottom) * 0.5f;
        var rail = new Vector3((Outer - Inner) * 0.5f, height, (high - low) * 0.5f);
        boxes[0] = new PartBox(new Vector3(-(Inner + Outer) * 0.5f, middle, (low + high) * 0.5f), rail);
        boxes[1] = new PartBox(new Vector3((Inner + Outer) * 0.5f, middle, (low + high) * 0.5f), rail);
        for (var i = 0; i < 3; i++)
        {
            boxes[2 + i] = new PartBox(new Vector3(0f, middle, float.Lerp(low + Half, high - Half, i * 0.5f)), new Vector3(Inner, height, Half));
        }
    }

    /// <summary>The pin, the plates of the hinged frame between those of the main one, and the bearing that frame rolls on, if any.</summary>
    /// <param name="joint">The space of what steers with the hinged frame but does not roll, to the world: that of the frame itself if it does not either.</param>
    /// <param name="hinged">The space of the hinged frame to the world.</param>
    public static void AddHinge(ref PropMeshBuilder solid, ArticulationDefinition hinge, in Matrix4x4 world, in Matrix4x4 joint, in Matrix4x4 hinged)
    {
        const float Over = 0.06f;
        var pivot = hinge.Pivot;
        solid.AddRod(Vector3.Transform(pivot with { Y = hinge.LowerPlate - Over }, world), Vector3.Transform(pivot with { Y = hinge.UpperPlate + Over }, world), PinRadius, Sides, RodColor);
        var ahead = hinge.HingedAhead ? -1f : 1f; // Of -Z: towards the hinged frame.
        for (var plate = 0; plate < 2; plate++)
        {
            var (height, inwards) = plate == 0 ? (hinge.LowerPlate, 1f) : (hinge.UpperPlate, -1f);
            AddPlate(ref solid, pivot with { Y = height }, -ahead, world);
            AddPlate(ref solid, pivot with { Y = height + (inwards * PlateHalf * 2f) }, ahead, joint);
        }

        if (hinge.MaxRoll > 0f)
        {
            // A drum on the joint, a flange on the frame round it, with a mark that shows it roll.
            var (from, to) = (hinge.RollPivot + new Vector3(0f, 0f, ahead * PlateReach * 0.55f), hinge.RollPivot + new Vector3(0f, 0f, ahead * PlateReach * 1.2f));
            var radius = (hinge.UpperPlate - hinge.LowerPlate) * 0.42f;
            solid.AddRod(Vector3.Transform(from, joint), Vector3.Transform(to, joint), radius * 0.8f, Sides, RodColor);
            solid.AddRod(Vector3.Transform(to, hinged), Vector3.Transform(to + new Vector3(0f, 0f, ahead * 0.07f), hinged), radius, Sides, PlateColor);
            solid.AddBox(Matrix4x4.CreateTranslation(to + new Vector3(0f, radius, ahead * 0.035f)) * hinged, new Vector3(0.03f, 0.03f, 0.05f), RodColor);
        }
    }

    private static void AddPlate(ref PropMeshBuilder solid, Vector3 at, float way, in Matrix4x4 world) =>
        solid.AddBox(Matrix4x4.CreateTranslation(at + new Vector3(0f, 0f, way * ((PlateReach * 0.5f) - (PlateHalfWidth * 0.25f)))) * world, new Vector3(PlateHalfWidth, PlateHalf, (PlateReach + (PlateHalfWidth * 0.5f)) * 0.5f), PlateColor);

    /// <summary>Its barrel, with the eye it pivots on.</summary>
    public static void AddBarrel(ref PropMeshBuilder solid, RamDefinition ram, in RamPose pose, in Matrix4x4 world)
    {
        solid.AddRod(Vector3.Transform(pose.Base, world), Vector3.Transform(pose.Mouth, world), ram.Radius, Sides, BarrelColor);
        AddEye(ref solid, ram, pose.Base, world);
    }

    /// <summary>Its rod, with the eye that holds the hinged frame.</summary>
    /// <param name="from">Where it starts to show.</param>
    public static void AddRod(ref PropMeshBuilder solid, RamDefinition ram, Vector3 from, Vector3 tip, in Matrix4x4 world)
    {
        solid.AddRod(Vector3.Transform(from, world), Vector3.Transform(tip, world), ram.RodRadius, Sides, RodColor);
        AddEye(ref solid, ram, tip, world);
    }

    private static void AddEye(ref PropMeshBuilder solid, RamDefinition ram, Vector3 at, in Matrix4x4 world)
    {
        var half = new Vector3(0f, ram.Radius * 1.4f, 0f);
        solid.AddRod(Vector3.Transform(at - half, world), Vector3.Transform(at + half, world), ram.Radius * 0.9f, Sides, PlateColor);
    }
}

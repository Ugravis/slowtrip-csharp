using System.Numerics;
using Slowtrip.Physics;
using Slowtrip.Render.Props;
using Slowtrip.Vehicles.Definitions;
using Slowtrip.Vehicles.Simulation;

namespace Slowtrip.Render.Vehicles;

/// <summary>Dev solids of a trailer that carries vehicles: the very boxes wheels ride on, its ramps, the stands under its tail, and the straps over its loads.</summary>
internal static class DeckMesh
{
    private const float PlateHalf = 0.02f; // The floor is drawn as a plate: its frame stays in sight.
    private const float StrapHalfWidth = 0.03f;
    private const float StandRadius = 0.045f;
    private const float FenderGap = 0.09f; // m from the tire.
    private const int FenderBoards = 5;

    private static readonly Vector3 FloorColor = new(0.30f, 0.29f, 0.28f);
    private static readonly Vector3 RunwayColor = new(0.56f, 0.58f, 0.61f);
    private static readonly Vector3 RampColor = new(0.21f, 0.205f, 0.20f); // A little darker than the floor.
    private static readonly Vector3 RatchetColor = new(0.45f, 0.46f, 0.48f);
    private static readonly Vector3 RatchetHalf = new(0.04f, 0.03f, 0.07f);
    private static readonly Vector3 StandColor = new(0.45f, 0.47f, 0.50f);
    private static readonly Vector3 FenderColor = new(0.17f, 0.18f, 0.20f);
    private static readonly Vector3 StrapColor = new(0.95f, 0.42f, 0.06f); // As the winches'.

    /// <param name="alpha">Between the last two steps: the ramps swing.</param>
    public static void Add(ref PropMeshBuilder solid, Vehicle vehicle, float alpha, in Matrix4x4 world)
    {
        AddFloors(ref solid, vehicle.Definition, vehicle.Floors, world);

        for (var i = 0; i < vehicle.WalkwayCount; i++)
        {
            var ramp = vehicle.Walkway(i, alpha);
            solid.AddBox(Matrix4x4.CreateFromQuaternion(ramp.Rotation) * Matrix4x4.CreateTranslation(ramp.Center) * world, ramp.HalfExtents, RampColor);
        }

        for (var side = 0; side < 2; side++)
        {
            AddStand(ref solid, vehicle.StandTop(side), vehicle.StandFoot(side), world);
        }

        for (var i = 0; i < vehicle.Straps.Count; i++)
        {
            var strap = vehicle.Straps[i];
            if (vehicle.Loads[i / Vehicle.StrapsPerLoad] is { IsCycle: true } bike)
            {
                strap = strap with { Load = strap.Load - new Vector3(0f, TireSquash.Lowered(bike), 0f) }; // Where the bike is shown.
            }

            AddStrap(ref solid, strap, world);
        }
    }

    /// <summary>What wheels ride on but for the ramps, and the fenders of wheels that stand beside it.</summary>
    internal static void AddFloors(ref PropMeshBuilder solid, VehicleDefinition d, ReadOnlySpan<ColliderBox> floors, in Matrix4x4 world)
    {
        var color = d.Trailer!.Deck!.OpenHalfWidth > 0f ? RunwayColor : FloorColor;
        foreach (var floor in floors)
        {
            var top = floor.Center + new Vector3(0f, floor.HalfExtents.Y - PlateHalf, 0f);
            solid.AddBox(Matrix4x4.CreateTranslation(top) * world, floor.HalfExtents with { Y = PlateHalf }, color);
        }

        foreach (var axle in d.Axles)
        {
            if (axle.Track - axle.Wheel.Width >= d.Chassis.Width)
            {
                AddFenders(ref solid, axle, world);
            }
        }
    }

    /// <summary>A rear stand, from where it hangs down to its foot.</summary>
    internal static void AddStand(ref PropMeshBuilder solid, Vector3 hung, float footHeight, in Matrix4x4 world)
    {
        var foot = hung with { Y = footHeight };
        solid.AddRod(Vector3.Transform(hung, world), Vector3.Transform(foot, world), StandRadius, 6, StandColor);
        solid.AddBox(Matrix4x4.CreateTranslation(foot + new Vector3(0f, 0.012f, 0f)) * world, new Vector3(0.1f, 0.012f, 0.1f), StandColor);
    }

    /// <summary>Boards in an arc over each wheel.</summary>
    private static void AddFenders(ref PropMeshBuilder solid, AxleDefinition axle, in Matrix4x4 world)
    {
        var radius = axle.Wheel.Radius + FenderGap;
        const float Turn = MathF.PI / FenderBoards;
        for (var side = -1f; side <= 1f; side += 2f)
        {
            var hub = Matrix4x4.CreateTranslation(side * axle.Track * 0.5f, axle.Wheel.Radius, -axle.Forward) * world;
            for (var i = 0; i < FenderBoards; i++)
            {
                var angle = (i + 0.5f - (FenderBoards * 0.5f)) * Turn;
                var board = Matrix4x4.CreateTranslation(0f, radius, 0f) * Matrix4x4.CreateRotationX(angle) * hub;
                solid.AddBox(board, new Vector3((axle.Wheel.Width * 0.5f) + 0.02f, 0.01f, radius * MathF.Tan(Turn * 0.5f)), FenderColor);
            }
        }
    }

    /// <summary>Its way over the load, if any, and down to its ratchet, which lies on the floor.</summary>
    private static void AddStrap(ref PropMeshBuilder solid, in Strap strap, in Matrix4x4 world)
    {
        for (var i = 0; strap.Over is { } over && i + 1 < over.Length; i++)
        {
            AddBand(ref solid, over[i], over[i + 1], world);
        }

        AddBand(ref solid, strap.Load, strap.Floor, world);
        solid.AddBox(Matrix4x4.CreateTranslation(strap.Floor + new Vector3(0f, RatchetHalf.Y, 0f)) * world, RatchetHalf, RatchetColor);
    }

    /// <summary>A flat band, seen from both sides.</summary>
    private static void AddBand(ref PropMeshBuilder solid, Vector3 from, Vector3 to, in Matrix4x4 world)
    {
        var along = Vector3.Normalize(to - from);
        var across = Vector3.Cross(along, Vector3.UnitY);
        across = (across.LengthSquared() > 1e-4f ? Vector3.Normalize(across) : Vector3.UnitZ) * StrapHalfWidth;
        var a = Vector3.Transform(from - across, world);
        var b = Vector3.Transform(from + across, world);
        var c = Vector3.Transform(to + across, world);
        var e = Vector3.Transform(to - across, world);
        var normal = Vector3.Cross(b - a, e - a);
        var middle = (a + c) * 0.5f;
        solid.AddQuad(a, b, c, e, middle - normal, StrapColor);
        solid.AddQuad(a, b, c, e, middle + normal, StrapColor);
    }
}

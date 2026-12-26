using System.Numerics;
using Slowtrip.Physics;
using Slowtrip.Render.Lighting;
using Slowtrip.Render.Props;
using Slowtrip.Vehicles.Definitions;
using Slowtrip.Vehicles.Display;
using Slowtrip.Vehicles.Interiors;
using Slowtrip.Vehicles.Simulation;

namespace Slowtrip.Render.Vehicles;

/// <summary>Stand-ins for the inside of a body people walk in: its floor, furniture, doors and glass. Allocation-free.</summary>
public static class InteriorMesh
{
    /// <summary>Its top is where one walks; thick enough not to flicker against what is under it.</summary>
    public const float FloorThickness = InteriorDefinition.FloorThickness;

    private const float PanelAlpha = 0.10f; // Of the doors: the rest of the body has no faces at all.
    private const float GlassAlpha = 0.5f; // Of each face: one sees through two.
    private const float WaterAlpha = 0.6f;
    private const float GlassOut = 0.004f; // Off the faces of its leaf or wall.
    private const float HandleHeight = 1f; // Above the floor.
    private const float LampRange = 3f;
    private const float LampSeen = 60f; // m from the eye: farther, its strip glows but lights nothing.

    private static readonly Vector3 FloorColor = new(0.46f, 0.40f, 0.33f);
    private static readonly Vector3 PanelColor = new(0.92f, 0.94f, 0.97f);
    private static readonly Vector3 GlassColor = new(0.015f, 0.015f, 0.02f);
    private static readonly Vector3 WoodColor = new(0.88f, 0.77f, 0.59f); // Birch.
    private static readonly Vector3 WaterColor = new(0.45f, 0.75f, 1f);
    private static readonly Vector3 LampColor = new(0.96f, 0.98f, 1f); // Neutral: nothing like the wood.
    private static readonly Vector3 LampOffColor = new(0.52f, 0.57f, 0.64f);

    /// <summary>Everything but the edges of the outer doors, which are lines.</summary>
    public static void Add(ref PropMeshBuilder solid, ref PropMeshBuilder shell, VehicleDefinition d, VehicleInterior interior, float alpha, in Matrix4x4 world)
    {
        var room = d.Interior!;
        var floor = new Vector3(0f, room.Floor - (FloorThickness * 0.5f), -(room.Front + room.Rear) * 0.5f);
        solid.AddBox(Matrix4x4.CreateTranslation(floor) * world, new Vector3(room.HalfWidth, FloorThickness * 0.5f, (room.Front - room.Rear) * 0.5f), FloorColor);

        if (room.Alcove is { } alcove)
        {
            floor = new Vector3(0f, alcove.Floor - (FloorThickness * 0.5f), -(room.Front + alcove.Front) * 0.5f);
            solid.AddBox(Matrix4x4.CreateTranslation(floor) * world, new Vector3(room.HalfWidth, FloorThickness * 0.5f, (alcove.Front - room.Front) * 0.5f), FloorColor);
        }

        var before = shell.Alpha;
        Span<FurniturePiece> pieces = stackalloc FurniturePiece[FurnitureShape.MaxPieces];
        for (var i = 0; i < room.Furniture.Length; i++)
        {
            var on = interior.IsOn(i);
            foreach (ref readonly var piece in pieces[..FurnitureShape.Build(room.Furniture[i], on, pieces)])
            {
                AddPiece(ref solid, ref shell, piece, on, world);
            }
        }

        for (var i = 0; i < room.Doors.Length; i++)
        {
            AddDoor(ref solid, ref shell, d, interior, i, alpha, world);
        }

        shell.Alpha = GlassAlpha;
        foreach (var window in room.Windows)
        {
            var pane = Pane(d, window);
            shell.AddBox(Matrix4x4.CreateTranslation(pane.Center) * world, pane.HalfExtents, GlassColor);
        }

        shell.Alpha = before;
    }

    /// <summary>A soft spot under each lamp that is on, while the budget of <paramref name="lights"/> lasts.</summary>
    public static void AddLights(ref SceneLights lights, Vehicle vehicle, Vector3 eye, float alpha)
    {
        var room = vehicle.Definition.Interior!;
        for (var i = 0; i < room.Furniture.Length; i++)
        {
            if (room.Furniture[i].Kind != FurnitureKind.Lamp || !vehicle.Interior!.IsOn(i))
            {
                continue;
            }

            var at = vehicle.InterpolatePoint(room.Furniture[i].Center, alpha);
            if (Vector3.DistanceSquared(at, eye) < LampSeen * LampSeen)
            {
                vehicle.InterpolateBody(alpha, out _, out var rotation);
                lights.TryAddSpot(at, Vector3.Transform(-Vector3.UnitY, rotation), LampRange, 0.7f, 1.4f, LampColor);
            }
        }
    }

    /// <summary>The glass of a leaf closed at <paramref name="leaf"/>, in the same space; null without any.</summary>
    /// <param name="height">Of the leaf's middle above the ground, when that space is the leaf's own.</param>
    public static PartBox? Pane(DoorDefinition door, in ColliderBox leaf, float? height = null)
    {
        if (door.Window is not { } glass)
        {
            return null;
        }

        var half = leaf.HalfExtents;
        var acrossX = half.X < half.Z; // Its thin side.
        var lift = height is { } middle ? middle : 0f;
        return new PartBox(
            leaf.Center with { Y = ((glass.Bottom + glass.Top) * 0.5f) - lift },
            new Vector3(acrossX ? half.X + GlassOut : half.X - glass.Margin, (glass.Top - glass.Bottom) * 0.5f, acrossX ? half.Z - glass.Margin : half.Z + GlassOut));
    }

    /// <summary>The glass of a window in a side wall, vehicle space.</summary>
    public static PartBox Pane(VehicleDefinition d, WindowDefinition window)
    {
        var side = window.Side == VehicleSide.Left ? -1f : 1f;
        return new PartBox(
            new Vector3(side * d.CabHalfWidth, (window.Bottom + window.Top) * 0.5f, -window.Forward),
            new Vector3(GlassOut, (window.Top - window.Bottom) * 0.5f, window.Width * 0.5f));
    }

    private static void AddDoor(ref PropMeshBuilder solid, ref PropMeshBuilder shell, VehicleDefinition d, VehicleInterior interior, int index, float alpha, in Matrix4x4 world)
    {
        var door = d.Interior!.Doors[index];
        for (var leaf = 0; leaf < door.LeafCount; leaf++)
        {
            var box = DoorShape.Leaf(d, door, leaf, interior.Open(index, leaf, alpha));
            var placed = Matrix4x4.CreateFromQuaternion(box.Rotation) * Matrix4x4.CreateTranslation(box.Center) * world;
            if (!door.IsExterior)
            {
                solid.AddBox(placed, box.HalfExtents, WoodColor);
                AddHandle(ref solid, box.HalfExtents, d.Interior.Floor + HandleHeight - box.Center.Y, placed);
                continue;
            }

            box = DoorShape.Face(door, box);
            placed = Matrix4x4.CreateFromQuaternion(box.Rotation) * Matrix4x4.CreateTranslation(box.Center) * world;
            shell.Alpha = PanelAlpha;
            shell.AddBox(placed, box.HalfExtents, PanelColor);
            if (Pane(door, new ColliderBox(Vector3.Zero, box.HalfExtents), box.Center.Y) is { } pane)
            {
                shell.Alpha = GlassAlpha;
                shell.AddBox(Matrix4x4.CreateTranslation(pane.Center) * placed, pane.HalfExtents, GlassColor);
            }
        }
    }

    /// <summary>A bar on each face of an inner door, near its free end.</summary>
    private static void AddHandle(ref PropMeshBuilder solid, Vector3 leaf, float height, in Matrix4x4 placed)
    {
        const float Out = 0.04f; // Of the faces.
        const float FromEdge = 0.07f;
        var at = new Vector3(0f, height, FromEdge - leaf.Z);
        var metal = ColorOf(FurnitureTone.Metal);
        for (var end = -1f; end <= 1f; end += 2f)
        {
            solid.AddBox(Matrix4x4.CreateTranslation(at + new Vector3(0f, end * 0.08f, 0f)) * placed, new Vector3(leaf.X + Out, 0.008f, 0.008f), metal);
            solid.AddBox(Matrix4x4.CreateTranslation(at + new Vector3(end * (leaf.X + Out), 0f, 0f)) * placed, new Vector3(0.009f, 0.11f, 0.011f), metal);
        }
    }

    private static void AddPiece(ref PropMeshBuilder solid, ref PropMeshBuilder shell, in FurniturePiece piece, bool on, in Matrix4x4 world)
    {
        var at = Matrix4x4.CreateTranslation(piece.Center) * world;
        if (piece.Tone == FurnitureTone.Water)
        {
            shell.Alpha = WaterAlpha;
            shell.AddBox(at, piece.HalfExtents, WaterColor);
            return;
        }

        solid.Emissive = piece.Tone == FurnitureTone.Flame || (piece.Tone == FurnitureTone.Lamp && on);
        solid.AddBox(at, piece.HalfExtents, piece.Tone == FurnitureTone.Lamp && !on ? LampOffColor : ColorOf(piece.Tone));
        solid.Emissive = false;
    }

    private static Vector3 ColorOf(FurnitureTone tone) => tone switch
    {
        FurnitureTone.Wood => WoodColor,
        FurnitureTone.Worktop => new(0.86f, 0.84f, 0.80f),
        FurnitureTone.Fabric => new(0.36f, 0.47f, 0.52f),
        FurnitureTone.Metal => new(0.60f, 0.62f, 0.65f),
        FurnitureTone.Dark => new(0.10f, 0.11f, 0.12f),
        FurnitureTone.Flame => new(0.20f, 0.50f, 1f),
        FurnitureTone.Lamp => LampColor,
        _ => new(0.92f, 0.92f, 0.90f),
    };
}

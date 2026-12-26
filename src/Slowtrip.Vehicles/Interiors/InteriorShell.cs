using System.Numerics;
using Slowtrip.Physics;
using Slowtrip.Vehicles.Definitions;

namespace Slowtrip.Vehicles.Interiors;

/// <summary>What stops people on foot in and around a hollow body, but for its doors. Load-time only: allocates.</summary>
public static class InteriorShell
{
    private const float Partition = 0.03f;
    private const float Dashboard = 0.75f; // Above the floor.

    /// <summary>
    /// Floor down to the underside, bonnet, dashboard, windscreen, roof, and walls with the openings of the doors left out. A trailer has a
    /// front wall instead of those of a cab, or an alcove. The floor comes first. In vehicle space.
    /// </summary>
    public static ColliderBox[] Walls(VehicleDefinition d)
    {
        var c = d.Chassis;
        var room = d.Interior!;
        var skin = d.CabHalfWidth;
        var rear = c.BodyForward - (c.Length * 0.5f);
        var nose = c.BodyForward + (c.Length * 0.5f);
        var trailer = d.Trailer != null;
        var front = trailer ? c.LowerForward + (c.LowerLength * 0.5f) : c.BodyForward + c.CabForward + (c.CabLength * 0.5f); // Of the walls: the windscreen of a van.
        List<ColliderBox> boxes = [Box(-c.Width * 0.5f, c.Width * 0.5f, c.CollisionBottom, room.Floor, rear, trailer ? front : nose), Box(-skin, skin, room.Ceiling, c.Height, rear, trailer ? nose : front)];
        if (!trailer)
        {
            boxes.Add(Box(-c.Width * 0.5f, c.Width * 0.5f, room.Floor, c.BeltHeight, room.Front, nose));
            boxes.Add(Box(-skin, skin, room.Floor, room.Floor + Dashboard, room.Front, front));
            boxes.Add(Box(-skin, skin, c.BeltHeight, c.Height, front - 0.1f, front));
        }
        else
        {
            boxes.Add(Box(-skin, skin, room.Floor, room.Alcove?.Floor ?? room.Ceiling, room.Front, front));
        }

        if (room.Alcove is { } alcove)
        {
            boxes.Add(Box(-skin, skin, c.Neck!.Bottom, alcove.Floor, front, nose));
            boxes.Add(Box(-skin, skin, alcove.Floor, room.Ceiling, alcove.Front, nose));
            boxes.Add(Box(-skin, -room.HalfWidth, alcove.Floor, room.Ceiling, front, nose));
            boxes.Add(Box(room.HalfWidth, skin, alcove.Floor, room.Ceiling, front, nose));
        }

        foreach (var side in (ReadOnlySpan<VehicleSide>)[VehicleSide.Left, VehicleSide.Right])
        {
            var inner = side == VehicleSide.Left ? -room.HalfWidth : room.HalfWidth;
            var outer = side == VehicleSide.Left ? -skin : skin;
            var door = Array.Find(room.Doors, o => o.IsExterior && o.Side == side);
            if (door == null)
            {
                boxes.Add(Box(inner, outer, room.Floor, room.Ceiling, rear, front));
                continue;
            }

            boxes.Add(Box(inner, outer, room.Floor, room.Ceiling, rear, door.Forward - (door.Width * 0.5f)));
            boxes.Add(Box(inner, outer, room.Floor, room.Ceiling, door.Forward + (door.Width * 0.5f), front));
            boxes.Add(Box(inner, outer, door.Top, room.Ceiling, door.Forward - (door.Width * 0.5f), door.Forward + (door.Width * 0.5f)));
        }

        var back = Array.Find(room.Doors, o => o.IsExterior && o.Side == VehicleSide.Rear);
        if (back == null)
        {
            boxes.Add(Box(-skin, skin, room.Floor, room.Ceiling, rear, room.Rear));
        }
        else
        {
            var half = back.Width * 0.5f;
            boxes.Add(Box(-skin, -half, room.Floor, room.Ceiling, rear, room.Rear));
            boxes.Add(Box(half, skin, room.Floor, room.Ceiling, rear, room.Rear));
            boxes.Add(Box(-half, half, back.Top, room.Ceiling, rear, room.Rear));
        }

        foreach (var piece in room.Furniture)
        {
            AddFurniture(boxes, piece);
        }

        if (!trailer)
        {
            boxes.Add(SeatBox(d));
        }

        return [.. boxes];
    }

    private static void AddFurniture(List<ColliderBox> boxes, FurnitureDefinition piece)
    {
        var center = piece.Center;
        var half = piece.HalfExtents;
        switch (piece.Kind)
        {
            case FurnitureKind.Lamp:
            case FurnitureKind.Sink or FurnitureKind.Hob when piece.Inset:
                break;
            case FurnitureKind.Shower:
                for (var end = -1f; end <= 1f; end += 2f)
                {
                    boxes.Add(new ColliderBox(center + new Vector3(0f, 0f, end * (half.Z - (Partition * 0.5f))), half with { Z = Partition * 0.5f }));
                }

                break;
            default:
                boxes.Add(new ColliderBox(center, half));
                break;
        }
    }

    /// <summary>The driver's seat, whole.</summary>
    public static ColliderBox SeatBox(VehicleDefinition d)
    {
        var driver = d.Driver;
        var floor = d.Interior!.Floor;
        var hip = driver.Hip;
        var top = hip.Y + (driver.BackDirection.Y * SeatSize.BackTop);
        var back = hip.Z + (driver.BackDirection.Z * SeatSize.BackTop) + SeatSize.BackReach;
        var front = hip.Z - SeatSize.CushionAhead;
        return new ColliderBox(new Vector3(hip.X, (floor + top) * 0.5f, (front + back) * 0.5f), new Vector3(SeatSize.HalfWidth, (top - floor) * 0.5f, (back - front) * 0.5f));
    }

    /// <summary>From two sides, in any order, two heights and two distances ahead of the origin.</summary>
    private static ColliderBox Box(float x0, float x1, float bottom, float top, float rear, float front) =>
        new(new Vector3((x0 + x1) * 0.5f, (bottom + top) * 0.5f, -(rear + front) * 0.5f), new Vector3(MathF.Abs(x1 - x0), top - bottom, front - rear) * 0.5f);
}

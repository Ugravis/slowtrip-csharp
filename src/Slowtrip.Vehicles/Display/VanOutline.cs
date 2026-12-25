using System.Numerics;
using Slowtrip.Physics;
using Slowtrip.Vehicles.Definitions;
using Slowtrip.Vehicles.Interiors;

namespace Slowtrip.Vehicles.Display;

/// <summary>
/// The body of a van or a caravan as lines, vehicle space: the outside of its two boxes, the bonnet or the neck and the rest, without a line where they join, and
/// the openings of its doors, flat on the walls. Allocation-free.
/// </summary>
public static class VanOutline
{
    /// <summary>At most, for one body.</summary>
    public const int MostSegments = 40;

    /// <summary>Writes the segments, and returns how many.</summary>
    public static int Build(VehicleDefinition d, Span<(Vector3 A, Vector3 B)> lines)
    {
        var c = d.Chassis;
        var half = c.Width * 0.5f;
        var bottom = c.CollisionBottom;
        var nose = c.BodyForward + (c.Length * 0.5f);
        var rear = c.BodyForward - (c.Length * 0.5f);
        var front = c.BodyForward + c.CabForward + (c.CabLength * 0.5f);
        var lower = c.LowerForward + (c.LowerLength * 0.5f);
        ReadOnlySpan<Vector2> profile = c.Neck is { } neck // Forward, up.
            ?
        [
            new(nose, neck.Bottom), new(nose, c.Height - neck.Rake), new(nose - neck.Rake, c.Height), new(rear, c.Height), new(rear, bottom), new(lower, bottom), new(lower, neck.Bottom),
        ]
            :
        [
            new(nose, bottom), new(nose, c.BeltHeight), new(front, c.BeltHeight), new(front, c.Height), new(rear, c.Height), new(rear, bottom),
        ];
        var count = 0;
        for (var i = 0; i < profile.Length; i++)
        {
            var next = profile[(i + 1) % profile.Length];
            lines[count++] = (At(-half, profile[i]), At(half, profile[i])); // From side to side.
            lines[count++] = (At(-half, profile[i]), At(-half, next));
            lines[count++] = (At(half, profile[i]), At(half, next));
        }

        foreach (var door in d.Interior?.Doors ?? [])
        {
            if (door.IsExterior)
            {
                count += Rectangle(DoorShape.Face(door, DoorShape.Opening(d, door)), lines[count..]);
            }
        }

        return count;

        static Vector3 At(float x, Vector2 point) => new(x, point.Y, -point.X);
    }

    /// <summary>The four edges of a flat box, seen as a rectangle. Returns how many.</summary>
    public static int Rectangle(in ColliderBox flat, Span<(Vector3 A, Vector3 B)> lines)
    {
        var half = flat.HalfExtents;
        var along = Vector3.Transform(half.X < half.Z ? new Vector3(0f, 0f, half.Z) : new Vector3(half.X, 0f, 0f), flat.Rotation);
        var up = Vector3.Transform(new Vector3(0f, half.Y, 0f), flat.Rotation);
        ReadOnlySpan<Vector3> corners = [flat.Center - along - up, flat.Center + along - up, flat.Center + along + up, flat.Center - along + up];
        for (var i = 0; i < 4; i++)
        {
            lines[i] = (corners[i], corners[(i + 1) % 4]);
        }

        return 4;
    }
}

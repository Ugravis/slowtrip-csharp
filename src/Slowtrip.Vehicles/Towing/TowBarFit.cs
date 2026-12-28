using System.Numerics;
using Slowtrip.Vehicles.Definitions;
using Slowtrip.Vehicles.Simulation;

namespace Slowtrip.Vehicles.Towing;

/// <summary>
/// How a triangular tow bar goes between two vehicles as they stand: its tip on a tow point of the one that pulls, its base
/// through the tow point of the other. Each arm slides out to the length it needs, so the two need not be quite in line.
/// </summary>
/// <param name="Tow">The vehicle that pulls.</param>
/// <param name="TowPoint">Index into its <see cref="VehicleDefinition.TowPoints"/>.</param>
/// <param name="Towed">The vehicle pulled.</param>
/// <param name="End">Its end the base is at: <see cref="VehicleSide.Front"/> or <see cref="VehicleSide.Rear"/>.</param>
/// <param name="Length">From the tip to the middle of the base, m.</param>
/// <param name="Offset">Of the tip to the right of the middle of the base, seen from the vehicle pulled, m: 0 when the triangle is even.</param>
public readonly record struct TowBarFit(Vehicle Tow, int TowPoint, Vehicle Towed, VehicleSide End, float Length, float Offset)
{
    /// <summary>Shortest <see cref="Length"/>, m: the two vehicles need that much room to turn.</summary>
    public const float MinLength = 1f;

    /// <summary>Longest <see cref="Length"/>, m.</summary>
    public const float MaxLength = 2.5f;

    private const float FootInset = 0.25f; // m from the end of a body without a tow point to the base, under it.
    private const float FootSpread = 0.24f; // Of the body's width, from the middle of the base to its ends.
    private const float LowestFoot = 0.15f; // m above the ground: a racing car's floor is lower than its bar.
    private static readonly float LeastTowCos = MathF.Cos(50f * (MathF.PI / 180f)); // Out of the end that pulls.
    private static readonly float LeastTowedCos = MathF.Cos(35f * (MathF.PI / 180f)); // Out of the end pulled.
    private static readonly float MostSlopeSin = MathF.Sin(45f * (MathF.PI / 180f)); // Up or down.

    /// <summary>World position of the tip now, as the physics has it.</summary>
    public Vector3 Tip() => ToWorld(Tow, Tow.Definition.TowPoints[TowPoint].Side, Tow.Definition.TowPoints[TowPoint].Hook);

    /// <summary>World position of an end of the base now, as the physics has it. <paramref name="side"/>: -1 left, 1 right.</summary>
    public Vector3 Foot(int side) => ToWorld(Towed, End, Foot(Towed.Definition, End, side));

    /// <summary>World position of the middle of the base at that end of a vehicle.</summary>
    public static Vector3 Base(Vehicle towed, VehicleSide end) => ToWorld(towed, end, Base(towed.Definition, end));

    /// <summary>An end of the base, in vehicle space. <paramref name="side"/>: -1 left, 1 right.</summary>
    public static Vector3 Foot(VehicleDefinition towed, VehicleSide end, int side) =>
        Base(towed, end) + new Vector3(side * HalfBase(towed), 0f, 0f);

    /// <summary>Half the length of the base, m.</summary>
    public static float HalfBase(VehicleDefinition towed) => FootSpread * towed.Chassis.Width;

    /// <summary>The middle of the base, in vehicle space: in the ring of the tow point there, else under the body.</summary>
    public static Vector3 Base(VehicleDefinition towed, VehicleSide end)
    {
        foreach (var point in towed.TowPoints)
        {
            if (point.Side == end)
            {
                return point.Hook;
            }
        }

        var c = towed.Chassis;
        var forward = c.BodyForward + ((end == VehicleSide.Front ? 1f : -1f) * ((c.Length * 0.5f) - FootInset));
        var bottom = c.CollisionBottom;
        foreach (var box in c.Boxes)
        {
            bottom = MathF.Abs(box.Forward - forward) <= box.Length * 0.5f ? MathF.Min(bottom, box.Bottom) : bottom; // A low bumper.
        }

        return new Vector3(0f, MathF.Max(bottom, LowestFoot), -forward);
    }

    /// <summary>
    /// The bar from that tow point to that end of <paramref name="towed"/>, moving or not. False when it is out of reach or of line,
    /// or when one of the vehicles has a bar already or is strapped to a trailer. Allocation-free.
    /// </summary>
    public static bool TryFit(Vehicle tow, int towPoint, Vehicle towed, VehicleSide end, out TowBarFit fit)
    {
        fit = default;
        var outwards = tow.Definition.TowPoints[towPoint].Side;
        if (tow == towed || outwards is VehicleSide.Left or VehicleSide.Right || !IsFree(tow) || !IsFree(towed))
        {
            return false;
        }

        var span = ToWorld(tow, outwards, tow.Definition.TowPoints[towPoint].Hook) - Base(towed, end);
        var length = span.Length();
        if (length is < MinLength or > MaxLength)
        {
            return false;
        }

        var local = Vector3.Transform(span, Quaternion.Conjugate(towed.BodyAt(end).Rotation)) / length;
        var pull = Vector3.Transform(-span, Quaternion.Conjugate(tow.BodyAt(outwards).Rotation)) / length;
        fit = new TowBarFit(tow, towPoint, towed, end, length, local.X * length);
        return Vector3.Dot(local, end.Outward()) >= LeastTowedCos * new Vector2(local.X, local.Z).Length()
            && MathF.Abs(local.Y) <= MostSlopeSin
            && Vector3.Dot(pull, outwards.Outward()) >= LeastTowCos * new Vector2(pull.X, pull.Z).Length();
    }

    private static bool IsFree(Vehicle vehicle) => vehicle.Definition.HasEngine && !vehicle.IsCycle && vehicle.TowBar == null && vehicle.StrappedTo == null && !vehicle.Dropping;

    /// <param name="end">Where it is on the vehicle: the two ends of an articulated one are not on the same frame.</param>
    private static Vector3 ToWorld(Vehicle vehicle, VehicleSide end, Vector3 local)
    {
        var body = vehicle.BodyAt(end);
        return body.Position + Vector3.Transform(local, body.Rotation);
    }
}

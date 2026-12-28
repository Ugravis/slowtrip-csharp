using System.Numerics;
using Slowtrip.Vehicles.Definitions;

namespace Slowtrip.Vehicles.Display;

/// <summary>A vehicle that drives up the ramps of a trailer and is strapped on its floor, for show.</summary>
public sealed class RideLoad
{
    private const float Behind = 1.2f; // m from the foot of the ramps to its front wheels, at the start.
    private const float Clear = 0.15f; // m left at each end, between ramps that stand up.
    private const float StrapReach = 0.7f; // m along the floor, away from its middle.

    private readonly VehicleBlueprint _trailer;
    /// <summary>Runs of its straps, at most: four down to the floor, and those over both belts of one on tracks.</summary>
    public const int MostStraps = 4 + (2 * (TrackPath.MostStrapPoints - 1));

    private readonly (Vector3 Load, Vector3 Floor)[] _straps;
    private readonly Vector2[] _over = []; // Over a belt, in its own space.
    private readonly float _rear; // End of the floor, in the space of the trailer.
    private readonly float _run; // Of the ramps down, along the ground.
    private readonly float _from; // Of its origin, along...
    private readonly float _to;

    internal RideLoad(VehicleBlueprint trailer, VehicleBlueprint load)
    {
        _trailer = trailer;
        Shape = new RideBody(load);
        if (load.Definition.Tracks is { } tracks)
        {
            Span<Vector2> points = stackalloc Vector2[TrackPath.MostStrapPoints];
            _over = points[..TrackPath.StrapOver(tracks, tracks.Front.Forward + tracks.Front.Radius + StrapReach, tracks.Rear.Forward - tracks.Rear.Radius - StrapReach, points)].ToArray();
        }

        _straps = new (Vector3, Vector3)[4 + (2 * Math.Max(_over.Length - 1, 0))];
        var c = trailer.Definition.Chassis;
        var deck = trailer.Definition.Trailer!.Deck!;
        _rear = deck.RampHinge(c, 0).Z;
        _run = deck.Ramps.Length * MathF.Cos(deck.RampDown(c));
        var (front, rear) = Room(trailer.Definition);
        _to = ((front + rear) * 0.5f) - load.Middle.Z;
        _from = _rear + _run + Behind - load.Wheels[0].Center.Z;
    }

    internal RideBody Shape { get; }

    /// <summary>From it to the floor, in the space of the vehicle driven.</summary>
    internal ReadOnlySpan<(Vector3 Load, Vector3 Floor)> Straps => _straps;

    /// <summary>The heaviest of <paramref name="vehicles"/> that fits on the floor of a trailer and its ramps, but for road tractors: they look like the one that tows; null for none.</summary>
    /// <param name="tow">Not that one: it is busy.</param>
    public static VehicleDefinition? Pick(ReadOnlySpan<VehicleDefinition> vehicles, VehicleDefinition trailer, VehicleDefinition tow)
    {
        VehicleDefinition? best = null;
        foreach (var vehicle in vehicles)
        {
            best = vehicle.Id != tow.Id && Fits(vehicle, trailer) && vehicle.Mass > (best?.Mass ?? 0f) ? vehicle : best;
        }

        return best;
    }

    /// <summary>The part of the floor a load has for itself, front and rear ends in the space of the trailer: behind the foot of the ramps up to the neck.</summary>
    public static (float Front, float Rear) Room(VehicleDefinition trailer)
    {
        var c = trailer.Chassis;
        var half = c.LowerLength * 0.5f;
        return (-c.LowerForward - half + trailer.Trailer!.Deck!.NeckRampLength, -c.LowerForward + half);
    }

    private static bool Fits(VehicleDefinition vehicle, VehicleDefinition trailer)
    {
        if (trailer.Trailer?.Deck is not { } deck || vehicle.Category is VehicleCategory.Trailer or VehicleCategory.Tractor or VehicleCategory.Articulated || vehicle.Mass > deck.MaxWeight)
        {
            return false;
        }

        // Ramps folded up at the rear or on the way to the neck leave no room for bumpers that stick out.
        var closed = deck.Ramps.Stow == RampStow.Upright || deck.NeckRampLength > 0f;
        var (front, rear) = Room(trailer);
        if ((closed ? vehicle.Chassis.Length + (2f * Clear) : vehicle.Wheelbase + (2f * vehicle.Axles[0].Wheel.Radius)) > rear - front)
        {
            return false;
        }

        foreach (var axle in vehicle.Axles)
        {
            var middle = axle.Track * 0.5f;
            var half = axle.Wheel.Width * 0.5f;
            if (middle + half > trailer.Chassis.Width * 0.5f || middle < deck.OpenHalfWidth || MathF.Abs(middle - deck.Ramps.Offset) > deck.Ramps.Width * 0.5f)
            {
                return false;
            }
        }

        return true;
    }

    /// <param name="trailer">Body of the trailer.</param>
    /// <param name="way">0 behind the ramps, 1 in its place.</param>
    internal void Arrange(Matrix4x4 trailer, float way, float gathered)
    {
        var load = Shape.Blueprint;
        var wheels = load.Wheels;
        var at = float.Lerp(_from, _to, way * way * (3f - (2f * way)));
        var (front, rear) = (wheels[0].Center, wheels[^1].Center);
        var (low, high) = (Floor(at + rear.Z, rear.Y), Floor(at + front.Z, front.Y));
        var slope = (high - low) / (rear.Z - front.Z);
        for (var i = 0; i < wheels.Length; i++)
        {
            Shape.Lifts[i] = Floor(at + wheels[i].Center.Z, wheels[i].Center.Y) - (low + (slope * (rear.Z - wheels[i].Center.Z)));
        }

        Shape.WheelAngle = (_from - at) / front.Y;
        var body = Matrix4x4.CreateRotationX(MathF.Atan(slope), new Vector3(0f, 0f, rear.Z)) * Matrix4x4.CreateTranslation(0f, low, at) * trailer;
        Shape.Arrange(body, gathered);

        var c = _trailer.Definition.Chassis;
        if (load.Definition.Tracks is { } tracks)
        {
            var next = 4;
            for (var belt = 0; belt < 2; belt++)
            {
                var x = wheels[belt].Center.X;
                for (var i = 0; i + 1 < _over.Length; i++)
                {
                    _straps[next++] = (Over(i, x), Over(i + 1, x));
                }

                _straps[belt] = (Over(0, x), Foot(x, tracks.Front.Forward + tracks.Front.Radius + StrapReach));
                _straps[belt + 2] = (Over(_over.Length - 1, x), Foot(x, tracks.Rear.Forward - tracks.Rear.Radius - StrapReach));
            }

            return;
        }

        for (var i = 0; i < _straps.Length; i++)
        {
            var hub = i < 2 ? wheels[i].Center : wheels[wheels.Length - 4 + i].Center;
            var side = MathF.Sign(hub.X);
            var floor = new Vector3(side * ((c.Width * 0.5f) - 0.05f), c.BeltHeight, at + hub.Z + (i < 2 ? -StrapReach : StrapReach));
            _straps[i] = (Vector3.Transform(hub, body), Vector3.Transform(floor, trailer));
        }

        Vector3 Over(int i, float x) => Vector3.Transform(new Vector3(x, _over[i].Y, -_over[i].X), body);

        Vector3 Foot(float x, float forward) => Vector3.Transform(new Vector3(x, c.BeltHeight, at - forward), trailer);
    }

    /// <summary>How high a wheel of <paramref name="radius"/> stands there, over the ground the trailer is on.</summary>
    private float Floor(float z, float radius)
    {
        var highest = 0f;
        for (var k = -3; k <= 3; k++)
        {
            var off = radius * k * 0.3f;
            var share = Math.Clamp(1f - ((z + off - _rear) / _run), 0f, 1f);
            highest = MathF.Max(highest, (share * _trailer.Definition.Chassis.BeltHeight) + MathF.Sqrt((radius * radius) - (off * off)) - radius);
        }

        return highest;
    }
}

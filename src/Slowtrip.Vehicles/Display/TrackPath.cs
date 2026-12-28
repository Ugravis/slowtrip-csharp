using System.Numerics;
using Slowtrip.Vehicles.Definitions;
using Slowtrip.Vehicles.Simulation;

namespace Slowtrip.Vehicles.Display;

/// <summary>A wheel a belt goes round, seen from the side: X ahead of the origin, Y up.</summary>
/// <param name="Holds">The belt goes round it wherever it is: not a return roller, which it may clear.</param>
public readonly record struct TrackCircle(Vector2 Center, float Radius, bool Holds = true);

/// <summary>
/// The way of a belt round its wheels, where these are: straight from one to the next, under every road wheel and over what it bears on, so a rock lifts it
/// with the wheels around. A closed line in the middle of the belt's thickness, front wheel first, then backwards along the ground. Allocation-free.
/// </summary>
public static class TrackPath
{
    /// <summary>Of a vehicle, the return rollers and what the belt bears on included.</summary>
    public const int MostCircles = 32;

    /// <summary>Contacts of a belt taken into account, at most.</summary>
    public const int MostContacts = 12;

    /// <summary>Bulge under a belt lower than this is flat ground, m.</summary>
    private const float LeastBulge = 0.001f;

    /// <summary>Points of <see cref="Build"/>, at most.</summary>
    public const int MostPoints = MostCircles * (ArcSteps + 1);

    /// <summary>Radius of a return roller, m.</summary>
    public const float RollerRadius = 0.07f;

    /// <summary>Of <see cref="StrapOver"/>.</summary>
    public const int MostStrapPoints = 8;

    private const float MostSink = 1.7f; // The ground stands that much above the bottom of a loaded wheel, of its rated deflection: no bump, or links would tip under each wheel.

    private const int ArcSteps = 12; // Round one wheel, at most.
    private const float ArcAngle = 0.3f; // rad between two points.

    /// <summary>The wheels of a belt in the order it meets them. Returns how many.</summary>
    /// <param name="side">0 left, 1 right.</param>
    /// <param name="wheels">Poses of the road wheels, both sides.</param>
    /// <param name="swing">Pitch of the left track frame, rad.</param>
    public static int Circles(VehicleDefinition d, int side, ReadOnlySpan<WheelPose> wheels, float swing, Span<TrackCircle> circles)
    {
        var t = d.Tracks!;
        var count = 0;
        var front = OnFrame(d, side, t.Front, swing);
        var rear = OnFrame(d, side, t.Rear, swing);
        circles[count++] = front;
        for (var a = 0; a < d.Axles.Length; a++)
        {
            var center = wheels[(a * 2) + side].Center;
            circles[count++] = new TrackCircle(new Vector2(-center.Z, center.Y), d.Axles[a].Wheel.Radius);
        }

        circles[count++] = rear;
        if (t.Top is { } top)
        {
            circles[count++] = new TrackCircle(new Vector2(top.Forward, top.Height), top.Radius);
        }

        for (var i = 0; i < t.ReturnRollers; i++)
        {
            var share = (i + 1f) / (t.ReturnRollers + 1f);
            var over = float.Lerp(rear.Center.Y + rear.Radius, front.Center.Y + front.Radius, share);
            circles[count++] = new TrackCircle(new Vector2(float.Lerp(rear.Center.X, front.Center.X, share), over + 0.01f - RollerRadius), RollerRadius, Holds: false);
        }

        return count;
    }

    /// <summary>
    /// Adds what the belt bears on between its wheels to <paramref name="circles"/>: points it passes over, those only that stand out of its straight
    /// line, the highest one between two wheels. Returns how many there are then.
    /// </summary>
    /// <param name="wheels">How many of them are wheels: those of <see cref="Circles"/>.</param>
    /// <param name="contacts">Front to rear.</param>
    public static int AddContacts(VehicleDefinition d, Span<TrackCircle> circles, int wheels, ReadOnlySpan<Vector2> contacts)
    {
        var thickness = d.Tracks!.BeltThickness;
        var sink = MathF.Max(MostSink * d.Tire.RatedDeflection, 1e-4f);
        var count = wheels;
        for (var gap = d.Axles.Length; gap >= 0 && count < circles.Length; gap--) // From the rear: the places before do not move.
        {
            var (ahead, behind) = (circles[gap], circles[gap + 1]);
            var outwards = Outwards(ahead, behind);
            var from = ahead.Center + (outwards * (ahead.Radius + thickness));
            var to = behind.Center + (outwards * (behind.Radius + thickness));
            var best = LeastBulge;
            var at = Vector2.Zero;
            foreach (var contact in contacts)
            {
                var stands = -Vector2.Dot(contact - from, outwards);
                var lowered = sink * Math.Clamp((3f - (stands / sink)) * 0.5f, 0f, 1f); // Less and less as it stands out: a rock shows whole.
                var bulge = stands - lowered;
                if (contact.X < from.X && contact.X > to.X && bulge > best && bulge < thickness + ahead.Radius) // Deeper: it is no longer under the belt.
                {
                    (best, at) = (bulge, contact + (outwards * lowered));
                }
            }

            if (best > LeastBulge)
            {
                circles[(gap + 1)..count].CopyTo(circles[(gap + 2)..]);
                circles[gap + 1] = new TrackCircle(at, -thickness); // The belt is on its other side.
                count++;
            }
        }

        return count;
    }

    /// <summary>A strap over one belt, tight from the floor ahead to the floor behind: where it bends, front to rear. Returns how many points.</summary>
    /// <param name="ahead">Where it is fixed to the floor, distance ahead of the origin, <paramref name="behind"/> too.</param>
    /// <param name="behind"><inheritdoc cref="StrapOver" path="/param[@name='ahead']"/></param>
    /// <param name="points">At least <see cref="MostStrapPoints"/>.</param>
    public static int StrapOver(TracksDefinition t, float ahead, float behind, Span<Vector2> points)
    {
        Span<TrackCircle> circles = stackalloc TrackCircle[MostStrapped];
        var count = 0;
        foreach (var wheel in (ReadOnlySpan<TrackWheelDefinition?>)[t.Front, t.Rear, t.Top])
        {
            if (wheel != null)
            {
                circles[count++] = new TrackCircle(new Vector2(wheel.Forward, wheel.Height), wheel.Radius + t.BeltThickness);
            }
        }

        return StrapOver(circles[..count], ahead, behind, points);
    }

    private const int MostStrapped = 3; // Circles under one strap.

    /// <summary>The same over any wheels in line, <see cref="MostStrapped"/> at most, each as large as what the strap lies on.</summary>
    /// <inheritdoc cref="StrapOver(TracksDefinition, float, float, Span{Vector2})"/>
    public static int StrapOver(ReadOnlySpan<TrackCircle> circles, float ahead, float behind, Span<Vector2> points)
    {
        const float Clear = 0.02f; // Off the cleats.
        const int Sides = 8; // Of each wheel, as an octagon around it, flat on top.
        Span<Vector2> corners = stackalloc Vector2[MostStrapped * Sides];
        var count = 0;
        foreach (var circle in circles)
        {
            for (var i = 0; i < Sides; i++)
            {
                var (sin, cos) = MathF.SinCos((i + 0.5f) * MathF.Tau / Sides);
                corners[count++] = circle.Center + (new Vector2(cos, sin) * ((circle.Radius + Clear) / MathF.Cos(MathF.PI / Sides)));
            }
        }

        foreach (var corner in corners[..count])
        {
            (ahead, behind) = (MathF.Max(ahead, corner.X + Clear), MathF.Min(behind, corner.X - Clear)); // Never under it.
        }

        var written = 0;
        for (var at = new Vector2(ahead, 0f); written < points.Length;)
        {
            var next = new Vector2(behind, 0f);
            foreach (var corner in corners[..count])
            {
                var (way, other) = (next - at, corner - at);
                next = other.X < -1e-4f && (way.X * other.Y) - (way.Y * other.X) < 0f ? corner : next; // Higher, going back.
            }

            if (next.Y == 0f)
            {
                break;
            }

            points[written++] = at = next;
        }

        return written;
    }

    /// <summary>The closed line of a belt; its last point joins the first. Returns how many points, at most <see cref="MostPoints"/>.</summary>
    /// <param name="offset">From the wheels to the line, m.</param>
    public static int Build(ReadOnlySpan<TrackCircle> circles, float offset, Span<Vector2> points)
    {
        Span<int> met = stackalloc int[MostCircles];
        var count = circles.Length;
        for (var i = 0; i < count; i++)
        {
            met[i] = i;
        }

        for (var i = 0; i < count && count > 3;)
        {
            var before = circles[met[(i + count - 1) % count]];
            var circle = circles[met[i]];
            var after = circles[met[(i + 1) % count]];
            var out_ = Outwards(before, after);
            if (circle.Holds || Vector2.Dot(circle.Center - before.Center, out_) + circle.Radius - before.Radius > 0f)
            {
                i++;
                continue;
            }

            met[(i + 1)..count].CopyTo(met[i..]);
            count--;
            i = Math.Max(i - 1, 0); // The one before may stand back now.
        }

        var written = 0;
        for (var i = 0; i < count; i++)
        {
            var circle = circles[met[i]];
            var from = Outwards(circles[met[(i + count - 1) % count]], circle);
            var to = Outwards(circle, circles[met[(i + 1) % count]]);
            var start = MathF.Atan2(from.Y, from.X);
            var turn = start - MathF.Atan2(to.Y, to.X); // Clockwise.
            turn = MathF.IEEERemainder(turn, MathF.Tau);
            if (Vector2.Dot(from, to) < 0f && turn < 0f && circle.Radius > 0f)
            {
                turn += MathF.Tau; // More than half way round an end.
            }

            if (turn < 0f)
            {
                points[written++] = circle.Center + (Vector2.Normalize(from + to) * (circle.Radius + offset)); // Bent the other way: it only touches there.
                continue;
            }

            var steps = Math.Clamp((int)MathF.Ceiling(turn / ArcAngle), 1, ArcSteps);
            for (var s = 0; s <= steps; s++)
            {
                var (sin, cos) = MathF.SinCos(start - (turn * s / steps));
                points[written++] = circle.Center + (new Vector2(cos, sin) * (circle.Radius + offset));
            }
        }

        return written;
    }

    public static float Length(ReadOnlySpan<Vector2> points)
    {
        var length = 0f;
        for (var i = 0; i < points.Length; i++)
        {
            length += Vector2.Distance(points[i], points[(i + 1) % points.Length]);
        }

        return length;
    }

    /// <summary>Links of a belt: as many whatever its wheels do.</summary>
    public static int LinkCount(VehicleDefinition d)
    {
        Span<WheelPose> wheels = stackalloc WheelPose[MostCircles * 2];
        for (var i = 0; i < d.WheelCount; i++)
        {
            wheels[i].Center = RestCenter(d, i);
        }

        Span<TrackCircle> circles = stackalloc TrackCircle[MostCircles];
        Span<Vector2> points = stackalloc Vector2[MostPoints];
        var count = Build(circles[..Circles(d, 0, wheels, 0f, circles)], d.Tracks!.BeltThickness * 0.5f, points);
        return (int)MathF.Round(Length(points[..count]) / d.Tracks.LinkPitch);
    }

    /// <summary>Centre of a road wheel at ride height, in vehicle space.</summary>
    public static Vector3 RestCenter(VehicleDefinition d, int wheel)
    {
        var axle = d.Axles[wheel / 2];
        return new Vector3((wheel % 2 == 0 ? -0.5f : 0.5f) * axle.Track, axle.Wheel.Radius + (d.Tracks?.BeltThickness ?? 0f), -axle.Forward);
    }

    /// <summary>A wheel at an end of the belt, which goes with the track frame if there is one.</summary>
    private static TrackCircle OnFrame(VehicleDefinition d, int side, TrackWheelDefinition wheel, float swing)
    {
        var rise = d.Tracks!.Frames is { } frames ? (side == 0 ? 1f : -1f) * swing * (wheel.Forward - frames.PivotForward) : 0f;
        return new TrackCircle(new Vector2(wheel.Forward, wheel.Height + rise), wheel.Radius);
    }

    /// <summary>Unit normal, away from the wheels, of the belt between two of them.</summary>
    private static Vector2 Outwards(in TrackCircle a, in TrackCircle b)
    {
        var way = b.Center - a.Center;
        var length = MathF.Max(way.Length(), 1e-4f);
        way /= length;
        var lean = Math.Clamp((a.Radius - b.Radius) / length, -1f, 1f);
        return (new Vector2(-way.Y, way.X) * MathF.Sqrt(1f - (lean * lean))) + (way * lean);
    }
}

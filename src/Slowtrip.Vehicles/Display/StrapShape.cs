using System.Numerics;
using Slowtrip.Physics;

namespace Slowtrip.Vehicles.Display;

/// <summary>
/// Drawn shape of a strap pulled tight around a prop and looped through a ring on the cable's side. The prop is measured
/// once, from all around; the strap is the tightest convex outline that holds all of it, so it never cuts through a
/// corner. Allocation-free once built.
/// </summary>
public sealed class StrapShape
{
    /// <summary>Points around the prop.</summary>
    public const int Samples = 48;

    /// <summary>What <see cref="Build"/> needs room for.</summary>
    public const int MaxPoints = 2 * (Samples + LoopPoints + 1);

    private const int LoopPoints = 7; // Around the ring.

    private const float HalfWidth = 0.04f;
    private const float EndHalfWidth = 0.02f; // Gathered in the ring.
    private const float Gap = 0.012f; // m off the surface...
    private const float GapShare = 0.035f; // ...or this share of the radius: a corner between two rays does not show through.
    private const float MostRadius = 1.6f; // Of the prop's nominal radius: farther, it is something else.

    private static readonly Vector2[] Directions = [.. Enumerable.Range(0, Samples).Select(i => MathF.SinCos(MathF.Tau * i / Samples)).Select(a => new Vector2(a.Cos, a.Sin))];

    private readonly float[] _top = new float[Samples];
    private readonly float[] _bottom = new float[Samples];

    public Vector3 Center { get; private set; }

    /// <summary>Measures the prop <paramref name="center"/> is in the middle of.</summary>
    public void Fit(PhysicsWorld world, Vector3 center, float radius)
    {
        Center = center;
        Span<float> middle = stackalloc float[Samples]; // Holds both edges off a bump between them.
        Measure(world, center, radius, middle);
        FitEdge(world, center + new Vector3(0f, HalfWidth, 0f), radius, middle, _top);
        FitEdge(world, center - new Vector3(0f, HalfWidth, 0f), radius, middle, _bottom);
    }

    /// <summary>Distance from the centre to the strap towards a horizontal direction, m.</summary>
    public float RadiusTowards(Vector3 direction)
    {
        var turn = MathF.Atan2(direction.Z, direction.X) / MathF.Tau;
        var i = (int)MathF.Round((turn < 0f ? turn + 1f : turn) * Samples) % Samples;
        return MathF.Max(_top[i], _bottom[i]);
    }

    /// <summary>
    /// The closed strap, around the prop and around the ring's bar on its side: pairs of points, upper then lower edge,
    /// the first pair again at the end. Returns how many points it used.
    /// </summary>
    /// <param name="end">Middle of the ring's bar the strap goes around.</param>
    /// <param name="pull">Unit direction of the cable from the ring: the strap passes the bar on that side, in the ring.</param>
    /// <param name="up">Unit direction of the bar.</param>
    /// <param name="turn">m between the middle of the bar and the strap.</param>
    /// <param name="points">At least <see cref="MaxPoints"/>.</param>
    public int Build(Vector3 end, Vector3 pull, Vector3 up, float turn, Span<Vector3> points)
    {
        // It leaves the prop where the lines from the end graze it, on each side.
        var from = new Vector2(end.X - Center.X, end.Z - Center.Z);
        var (first, last) = (0, 0);
        var (least, most) = (float.MaxValue, float.MinValue);
        for (var i = 0; i < Samples; i++)
        {
            var to = (Directions[i] * _top[i]) - from;
            var angle = MathF.Atan2((from.Y * to.X) - (from.X * to.Y), -Vector2.Dot(from, to));
            if (angle < least)
            {
                (least, first) = (angle, i);
            }

            if (angle > most)
            {
                (most, last) = (angle, i);
            }
        }

        var count = 0;
        var side = Vector3.Cross(pull, up) * turn;
        side = Vector3.Dot(side, Towards(first) - Towards(last)) < 0f ? -side : side;
        for (var i = 0; i < LoopPoints; i++)
        {
            // From the side of the last point around to the first's.
            var (sin, cos) = MathF.SinCos(MathF.PI * ((i / (LoopPoints - 1f)) - 0.5f));
            var around = end + (pull * (turn * cos)) + (side * sin);
            points[count++] = around + (up * EndHalfWidth);
            points[count++] = around - (up * EndHalfWidth);
        }

        for (var i = first; ; i = (i + 1) % Samples)
        {
            points[count++] = Center + new Vector3(Directions[i].X * _top[i], HalfWidth, Directions[i].Y * _top[i]);
            points[count++] = Center + new Vector3(Directions[i].X * _bottom[i], -HalfWidth, Directions[i].Y * _bottom[i]);
            if (i == last)
            {
                break;
            }
        }

        points[count++] = points[0];
        points[count++] = points[1];
        return count;

        Vector3 Towards(int index) => new(Directions[index].X * _top[index], 0f, Directions[index].Y * _top[index]);
    }

    private static void Measure(PhysicsWorld world, Vector3 center, float radius, Span<float> measured)
    {
        var reach = radius * MostRadius;
        for (var i = 0; i < Samples; i++)
        {
            var direction = new Vector3(Directions[i].X, 0f, Directions[i].Y);
            var share = world.CastDistanceStatic(center + (direction * reach), direction * -reach);
            measured[i] = share is > 0f and < 1f ? reach * (1f - share) : radius * 0.5f;
        }
    }

    private static void FitEdge(PhysicsWorld world, Vector3 center, float radius, ReadOnlySpan<float> middle, float[] radii)
    {
        Span<float> measured = stackalloc float[Samples];
        Measure(world, center, radius, measured);

        // How far the prop goes each way, then the outline inside all those limits.
        Span<float> limits = stackalloc float[Samples];
        for (var i = 0; i < Samples; i++)
        {
            for (var k = 0; k < Samples; k++)
            {
                limits[i] = MathF.Max(limits[i], MathF.Max(measured[k], middle[k]) * Vector2.Dot(Directions[k], Directions[i]));
            }
        }

        var gap = MathF.Max(Gap, radius * GapShare);
        for (var i = 0; i < Samples; i++)
        {
            radii[i] = float.MaxValue;
            for (var k = 0; k < Samples; k++)
            {
                var facing = Vector2.Dot(Directions[k], Directions[i]);
                radii[i] = facing > 0.1f ? MathF.Min(radii[i], (limits[k] + gap) / facing) : radii[i];
            }
        }
    }
}

using System.Numerics;
using Slowtrip.Physics;
using Slowtrip.Vehicles.Winching;

namespace Slowtrip.Vehicles.Display;

/// <summary>
/// Drawn shape of a cable: tight along its path when taut; loose, it hangs from it and lies on the ground and the
/// obstacles underneath. It only depends on the path, the slack and what is below, continuously: no memory, no jump
/// from one frame to the next.
/// </summary>
public static class CableShape
{
    /// <summary>Most points of a cable: what <see cref="Sample"/> needs room for.</summary>
    public const int MaxPoints = Probes + CablePath.MaxBends + MaxEdges + MaxCrests + 1;

    private const int Probes = 48; // Where the ground is looked for, along the whole cable...
    private const float MinSpacing = 0.15f; // ...no closer than this, m.
    private const int MaxEdges = 16; // Steep drops followed exactly; past it, the cable cuts their corners a little.
    private const int EdgeRefinements = 5;
    private const int MaxCrests = 16; // Tops between two probes, the same.
    private const int CrestRefinements = 4;
    private const float CrestHeight = 0.015f; // m over the line between two probes from which one is followed.
    private const float Steepest = 1.5f; // How steeply it hangs from an edge: slope against the taut cable.
    private const float MinStep = 0.01f; // m between two points.

    /// <summary>
    /// Fills <paramref name="points"/> along <paramref name="path"/>, its ends moved to <paramref name="from"/> and
    /// <paramref name="to"/>, and returns how many it used. A shallow arc of length L over a span d sags by about
    /// sqrt(3/8 d (L - d)). 0 when its ends touch: nothing to draw. Rays into <paramref name="world"/>, only when loose. Allocation-free.
    /// </summary>
    /// <param name="slack">Cable let out beyond the taut path, m.</param>
    /// <param name="radius">Of the cable, m: how high it lies.</param>
    /// <param name="points">At least <see cref="MaxPoints"/>.</param>
    public static int Sample(CablePath path, Vector3 from, Vector3 to, float slack, float radius, PhysicsWorld world, Span<Vector3> points)
    {
        var stretches = path.BendCount + 1;
        Span<float> ends = stackalloc float[CablePath.MaxBends + 2]; // Distance along the taut cable of each end.
        ends[0] = 0f;
        for (var i = 0; i < stretches; i++)
        {
            ends[i + 1] = ends[i] + Vector3.Distance(End(i), End(i + 1));
        }

        var total = ends[stretches];
        if (total < MinStep)
        {
            return 0;
        }

        var sag = MathF.Sqrt(0.375f * total * MathF.Max(slack, 0f));
        if (sag <= radius)
        {
            for (var i = 0; i <= stretches; i++)
            {
                points[i] = End(i);
            }

            return stretches + 1;
        }

        // One arc for the whole cable, whatever its bends: a new bend, where the cable already lies, changes nothing.
        Span<float> drops = stackalloc float[MaxPoints];
        Span<float> along = stackalloc float[MaxPoints]; // Horizontal distance.
        var spacing = MathF.Max(total / Probes, MinSpacing);
        var count = 0;
        var edges = 0;
        var crests = 0;
        var level = 0f;
        points[0] = from;
        drops[0] = 0f;
        along[count++] = 0f;
        for (var i = 0; i < stretches; i++)
        {
            var a = End(i);
            var span = End(i + 1) - a;
            var length = ends[i + 1] - ends[i];
            var flat = new Vector2(span.X, span.Z).Length();
            var steps = Math.Max((int)(length / spacing), 1);
            var last = drops[count - 1];
            for (var k = 1; k <= steps; k++)
            {
                var t = k / (float)steps;
                var drop = DropAt(world, path.Scope, a + (span * t), ends[i] + (length * t), total, sag, radius);
                if (MathF.Abs(drop - last) > Steepest * flat / steps && edges < MaxEdges)
                {
                    // An edge in between: the last point before the drop, on the high side of it.
                    var (high, low) = drop < last ? (t, t - (1f / steps)) : (t - (1f / steps), t);
                    var top = MathF.Min(drop, last);
                    var middle = (drop + last) * 0.5f;
                    for (var r = 0; r < EdgeRefinements; r++)
                    {
                        var half = (high + low) * 0.5f;
                        var at = DropAt(world, path.Scope, a + (span * half), ends[i] + (length * half), total, sag, radius);
                        if (at < middle)
                        {
                            (high, top) = (half, at);
                        }
                        else
                        {
                            low = half;
                        }
                    }

                    edges += Add(a + (span * high), top, level + (flat * high), points, drops, along, ref count) ? 1 : 0;
                }

                else if (crests < MaxCrests)
                {
                    // A top in between: what stands out the most from the straight line.
                    var (at, top, over) = (0f, 0f, 0f);
                    var move = 0.5f / steps;
                    var middle = t - move;
                    for (var r = 0; r <= CrestRefinements && (r == 0 || over > CrestHeight * 0.5f); r++)
                    {
                        for (var way = -1; way <= 1; way += 2)
                        {
                            var u = r == 0 ? middle : middle + (way * move);
                            var under = DropAt(world, path.Scope, a + (span * u), ends[i] + (length * u), total, sag, radius);
                            var excess = float.Lerp(drop, last, (t - u) * steps) - under;
                            (at, top, over) = excess > over ? (u, under, excess) : (at, top, over);
                            if (r == 0)
                            {
                                break;
                            }
                        }

                        middle = at;
                        move *= 0.5f;
                    }

                    if (over > CrestHeight)
                    {
                        crests += Add(a + (span * at), top, level + (flat * at), points, drops, along, ref count) ? 1 : 0;
                    }
                }

                last = drop;
                if (!Add(a + (span * t), drop, level + (flat * t), points, drops, along, ref count))
                {
                    // On top of the edge just added: the highest of the two stays.
                    drops[count - 1] = MathF.Min(drops[count - 1], drop);
                }
            }

            level += flat;
        }

        if (count < 2)
        {
            return 0; // Every stretch shorter than a step.
        }

        points[count - 1] = to;
        drops[count - 1] = 0f;
        for (var i = 1; i < count; i++)
        {
            drops[i] = MathF.Min(drops[i], drops[i - 1] + (Steepest * (along[i] - along[i - 1])));
        }

        for (var i = count - 2; i > 0; i--)
        {
            drops[i] = MathF.Min(drops[i], drops[i + 1] + (Steepest * (along[i + 1] - along[i])));
            points[i].Y -= drops[i];
        }

        return count;

        Vector3 End(int index) => index == 0 ? from : index == stretches ? to : path.Point(index);
    }

    private static bool Add(Vector3 point, float drop, float at, Span<Vector3> points, Span<float> drops, Span<float> along, ref int count)
    {
        if (Vector3.DistanceSquared(point, points[count - 1]) < MinStep * MinStep)
        {
            return false;
        }

        points[count] = point;
        drops[count] = drop;
        along[count++] = at;
        return true;
    }

    /// <summary>How far below the taut cable it hangs, down to what is under it.</summary>
    private static float DropAt(PhysicsWorld world, in GroundScope scope, Vector3 point, float distance, float total, float sag, float radius)
    {
        var t = distance / total;
        var drop = 4f * sag * t * (1f - t);
        var reach = drop + radius;
        return MathF.Max(MathF.Min(drop, (reach * world.CastDistance(scope, point, new Vector3(0f, -reach, 0f))) - radius), 0f);
    }
}

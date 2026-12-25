using System.Numerics;
using Slowtrip.Gameplay.Geometry;

namespace Slowtrip.Gameplay.Interaction;

/// <summary>
/// Chooses what the player would interact with, from where they stand and where they look. Reach
/// alone is not enough: a candidate must be in front of the eye. One the view ray hits wins (nearest
/// hit); otherwise the one whose closest point is nearest the view direction, within
/// <see cref="ConeHalfAngle"/>. The current target gets a little slack (<see cref="Hysteresis"/>) so
/// the choice does not flicker at the edges. Allocation-free.
/// </summary>
public sealed class InteractionPicker
{
    /// <summary>Default <see cref="Reach"/>: arm's length to a door handle, plus a step.</summary>
    public const float DefaultReach = 1.8f;

    /// <summary>Default <see cref="ConeHalfAngle"/>, radians (35°).</summary>
    public const float DefaultConeHalfAngle = 35f * MathF.PI / 180f;

    /// <summary>Distance from the eye to a candidate's closest point, in meters, within which it can be used.</summary>
    public float Reach { get; set; } = DefaultReach;

    /// <summary>Largest angle between the view direction and a candidate's closest point.</summary>
    public float ConeHalfAngle { get; set; } = DefaultConeHalfAngle;

    /// <summary>Scale of reach and cone for the current target, so it is not dropped at the edge it was picked at.</summary>
    public float Hysteresis { get; set; } = 1.15f;

    /// <summary>Owner of the chosen candidate in the last <see cref="Update"/>, or -1.</summary>
    public int Target { get; private set; } = -1;

    /// <summary>Forgets the current target.</summary>
    public void Clear() => Target = -1;

    /// <param name="eye">Eye position, world space.</param>
    /// <param name="forward">Unit view direction.</param>
    /// <param name="candidates">Bounds of each candidate; the result indexes this span.</param>
    /// <returns><see cref="Target"/>.</returns>
    public int Update(Vector3 eye, Vector3 forward, ReadOnlySpan<OrientedBox> candidates) => Update(eye, forward, candidates, []);

    /// <param name="eye">Eye position, world space.</param>
    /// <param name="forward">Unit view direction.</param>
    /// <param name="candidates">Bounds; several may belong to one thing (a vehicle's body and cab).</param>
    /// <param name="owners">Owner of each box, the result's value; empty: each box is its own owner (its index).</param>
    /// <returns><see cref="Target"/>.</returns>
    /// <param name="background">Index of the first box that only counts when the view ray hits none before it: an opening one sees through.</param>
    public int Update(Vector3 eye, Vector3 forward, ReadOnlySpan<OrientedBox> candidates, ReadOnlySpan<int> owners, int background = int.MaxValue)
    {
        var previous = Target;
        var bestAimed = -1;
        var bestAimedDistance = float.MaxValue;
        var bestCone = -1;
        var bestCos = -1f;
        for (var i = 0; i < candidates.Length; i++)
        {
            if (i == background && bestAimed >= 0)
            {
                break;
            }

            var owner = owners.IsEmpty ? i : owners[i];
            var slack = owner == previous && previous >= 0 ? Hysteresis : 1f;
            var reach = Reach * slack;
            var box = candidates[i];
            var toClosest = box.ClosestPoint(eye) - eye;
            var distance = toClosest.Length();
            if (distance > reach)
            {
                continue;
            }

            // Aimed at: the view ray meets the box within reach of the closest point (a door seen at a
            // slant is a little farther along the ray than straight across).
            if (distance >= 1e-4f && box.Raycast(eye, forward, reach + 1f, out var hit) && hit < bestAimedDistance)
            {
                bestAimed = owner;
                bestAimedDistance = hit;
                continue;
            }

            // Inside the box (eye on a roof, in a cab): ahead by definition, but what is aimed at goes first.
            var cos = distance < 1e-4f ? 1f : Vector3.Dot(toClosest / distance, forward);
            if (cos >= MathF.Cos(MathF.Min(ConeHalfAngle * slack, MathF.PI)) && cos > bestCos)
            {
                bestCone = owner;
                bestCos = cos;
            }
        }

        Target = bestAimed >= 0 ? bestAimed : bestCone;
        return Target;
    }
}

using System.Numerics;
using Slowtrip.Render.Props;
using Slowtrip.Vehicles.Towing;

namespace Slowtrip.Render.Vehicles;

/// <summary>
/// Dev solid of a triangular tow bar: two arms, each a tube the inner one slides out of, a thinner base through the ring of the vehicle pulled, and a ring
/// through that of the tow point. As few triangles as it reads with. Allocation-free.
/// </summary>
internal static class TowBarMesh
{
    private const int Sides = 8;
    private const int RingPoints = 11;
    private const int RingSides = 5;
    private const float OuterRadius = 0.035f;
    private const float InnerRadius = 0.024f;
    private const float BaseRadius = 0.02f; // Goes through the smallest tow ring.
    private const float OuterLength = TowBarFit.MinLength - 0.35f; // The inner tube shows a little even all the way in.
    private const float RingRadius = 0.055f;
    private const float RingThickness = 0.012f;
    private const float RingOffset = 0.085f; // m from the middle of the tow point's ring to that of the bar's: one goes through the other.
    private const int CornerRings = 4;

    private static readonly Vector3 OuterColor = new(0.30f, 0.31f, 0.33f);
    private static readonly Vector3 InnerColor = new(0.62f, 0.63f, 0.65f);

    /// <summary>Vertices of one bar.</summary>
    public static readonly int VertexCount = (5 * PropMeshBuilder.RodVertexCount(Sides)) + (2 * PropMeshBuilder.SphereVertexCount(CornerRings, Sides))
        + PropMeshBuilder.TubeVertexCount(RingPoints, RingSides);

    /// <param name="alpha">Between the last two simulation steps.</param>
    public static void Add(ref PropMeshBuilder solid, TowBar bar, float alpha) =>
        Add(ref solid, bar.Tip(alpha), bar.Foot(-1, alpha), bar.Foot(1, alpha));

    /// <summary>A bar between three points, its arms at least <see cref="TowBarFit.MinLength"/> long.</summary>
    /// <param name="hook">The tow point its tip goes to.</param>
    public static void Add(ref PropMeshBuilder solid, Vector3 hook, Vector3 left, Vector3 right)
    {
        var back = Vector3.Normalize(((left + right) * 0.5f) - hook);
        var across = right - left;
        across = Vector3.Normalize(across - (back * Vector3.Dot(across, back)));

        var center = hook + (back * RingOffset);
        Span<Vector3> ring = stackalloc Vector3[RingPoints];
        for (var i = 0; i < RingPoints; i++)
        {
            var (sin, cos) = MathF.SinCos(MathF.Tau * i / (RingPoints - 1));
            ring[i] = center + (((back * cos) + (across * sin)) * RingRadius);
        }

        solid.AddTube(ring, RingThickness, RingSides, InnerColor);

        var head = center + (back * RingRadius);
        Arm(ref solid, head, left);
        Arm(ref solid, head, right);
        solid.AddRod(left, right, BaseRadius, Sides, OuterColor);
    }

    private static void Arm(ref PropMeshBuilder solid, Vector3 head, Vector3 foot)
    {
        var direction = Vector3.Normalize(head - foot);
        var end = foot + (direction * OuterLength);
        solid.AddRod(foot, end, OuterRadius, Sides, OuterColor);
        solid.AddSphere(foot, OuterRadius, CornerRings, Sides, OuterColor); // Rounds the corner off, where the base comes in.
        solid.AddRod(end, head, InnerRadius, Sides, InnerColor);
    }
}

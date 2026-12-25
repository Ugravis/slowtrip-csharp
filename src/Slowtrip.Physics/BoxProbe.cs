using System.Numerics;
using JoltPhysicsSharp;

namespace Slowtrip.Physics;

/// <summary>A box to look for obstacles with: see <see cref="PhysicsWorld.Overlaps"/>.</summary>
public sealed class BoxProbe
{
    internal BoxProbe(Vector3 halfExtents) =>
        Shape = new BoxShape(halfExtents, MathF.Min(0.02f, MathF.Min(halfExtents.X, MathF.Min(halfExtents.Y, halfExtents.Z)) * 0.5f));

    internal BoxShape Shape { get; }
}

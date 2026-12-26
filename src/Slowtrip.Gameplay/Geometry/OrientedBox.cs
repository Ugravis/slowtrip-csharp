using System.Numerics;

namespace Slowtrip.Gameplay.Geometry;

/// <summary>Box with any orientation, in world space. Allocation-free queries.</summary>
public readonly record struct OrientedBox(Vector3 Center, Vector3 HalfExtents, Quaternion Rotation)
{
    /// <summary>People walk up its top face and stand on it, however steep.</summary>
    public bool Stairs { get; init; }

    /// <summary>Box given in a body's space (<paramref name="localCenter"/>), placed at the body's pose.</summary>
    public static OrientedBox FromBody(Vector3 position, Quaternion rotation, Vector3 localCenter, Vector3 halfExtents) =>
        new(position + Vector3.Transform(localCenter, rotation), halfExtents, rotation);

    /// <summary>World direction of the box's local axis 0 (X), 1 (Y) or 2 (Z).</summary>
    public Vector3 Axis(int axis) => Vector3.Transform(axis == 0 ? Vector3.UnitX : axis == 1 ? Vector3.UnitY : Vector3.UnitZ, Rotation);

    /// <summary>World point in box space: origin at the centre, axes along the box's.</summary>
    public Vector3 ToLocal(Vector3 point) => Vector3.Transform(point - Center, Quaternion.Conjugate(Rotation));

    /// <summary>Point of the box (surface or inside) closest to <paramref name="point"/>; the point itself when inside.</summary>
    public Vector3 ClosestPoint(Vector3 point)
    {
        var local = ToLocal(point);
        return ToWorld(Vector3.Clamp(local, -HalfExtents, HalfExtents));
    }

    /// <summary>
    /// First hit of a ray (slab test). <paramref name="direction"/> must be unit length. A ray starting
    /// inside hits at distance 0.
    /// </summary>
    public bool Raycast(Vector3 origin, Vector3 direction, float maxDistance, out float distance)
    {
        var o = ToLocal(origin);
        var d = Vector3.Transform(direction, Quaternion.Conjugate(Rotation));
        var near = 0f;
        var far = maxDistance;
        distance = 0f;
        for (var axis = 0; axis < 3; axis++)
        {
            var oa = o[axis];
            var da = d[axis];
            var h = HalfExtents[axis];
            if (MathF.Abs(da) < 1e-8f)
            {
                if (oa < -h || oa > h)
                {
                    return false;
                }

                continue;
            }

            var inv = 1f / da;
            var t0 = (-h - oa) * inv;
            var t1 = (h - oa) * inv;
            if (t0 > t1)
            {
                (t0, t1) = (t1, t0);
            }

            near = MathF.Max(near, t0);
            far = MathF.Min(far, t1);
            if (near > far)
            {
                return false;
            }
        }

        distance = near;
        return true;
    }

    private Vector3 ToWorld(Vector3 local) => Center + Vector3.Transform(local, Rotation);
}

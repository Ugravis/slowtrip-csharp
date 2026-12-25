using System.Numerics;
using JoltPhysicsSharp;

namespace Slowtrip.Physics;

/// <summary>What wheel casts see besides the static world.</summary>
/// <param name="Platforms">Those of the <see cref="Platform"/>s too. False (the default) costs nothing more than the static world.</param>
/// <param name="Except">Whose platforms are left out: the body casting, that carries some itself...</param>
/// <param name="ExceptToo">...and one more, such as the trailer it tows.</param>
public readonly record struct GroundScope(bool Platforms, PhysicsBody? Except = null, PhysicsBody? ExceptToo = null);

/// <summary>
/// Ground that moves with a dynamic body, its carrier: the floor or a ramp of a trailer. Only the casts that ask for it
/// meet it (see <see cref="GroundScope"/>), never other bodies. Whoever rides on it pushes the carrier back with
/// <see cref="Push"/>. Allocation-free once created.
/// </summary>
public sealed class Platform
{
    private readonly BodyInterface _bodies;
    private bool _pressed;
    private readonly Shape[] _shapes; // Held for the shape filter, as PhysicsBody's.

    internal Platform(Body body, BodyInterface bodies, Shape[] shapes, PhysicsBody carrier)
    {
        Handle = body;
        _bodies = bodies;
        _shapes = shapes;
        Carrier = carrier;
    }

    internal Body Handle { get; }

    public PhysicsBody Carrier { get; }

    /// <summary>Casts meet it. Off at first.</summary>
    public bool Enabled { get; private set; }

    /// <summary>
    /// World vector from <see cref="Pivot"/> to its far end, when that end rests on the ground: the carrier then takes only a
    /// share of what stands on it. Zero when the carrier holds it whole.
    /// </summary>
    public Vector3 Span { get; set; }

    /// <summary>World point where the carrier holds it, when <see cref="Span"/> is set.</summary>
    public Vector3 Pivot { get; set; }

    /// <summary>Something pushed on it since this was last read.</summary>
    public bool TakePressed()
    {
        var pressed = _pressed;
        _pressed = false;
        return pressed;
    }

    /// <summary>Share of a push at <paramref name="point"/> that the carrier takes, 0..1: see <see cref="Span"/>.</summary>
    public float ShareAt(Vector3 point) =>
        Span == Vector3.Zero ? 1f : 1f - Math.Clamp(Vector3.Dot(point - Pivot, Span) / Span.LengthSquared(), 0f, 1f);

    /// <summary>To call whenever the carrier has moved, before the casts.</summary>
    public void Place(Vector3 position, Quaternion rotation) =>
        _bodies.SetPositionAndRotation(Handle.ID, position, rotation, Activation.DontActivate);

    public void SetEnabled(bool enabled)
    {
        if (enabled == Enabled)
        {
            return;
        }

        Enabled = enabled;
        if (enabled)
        {
            _bodies.AddBody(Handle.ID, Activation.DontActivate);
        }
        else
        {
            _bodies.RemoveBody(Handle.ID);
        }
    }

    /// <summary>
    /// Pushes the carrier with <paramref name="force"/> at <paramref name="point"/>, for the coming step. With its far end on the
    /// ground (<see cref="Span"/>), only what the pivot holds gets there, at the pivot.
    /// </summary>
    public void Push(Vector3 force, Vector3 point)
    {
        _pressed = true;
        if (Span == Vector3.Zero)
        {
            Carrier.AddForce(force, point);
            return;
        }

        var length = Span.LengthSquared();
        var lengthwise = Span * (Vector3.Dot(force, Span) / length); // What pulls along it, it does not share.
        var across = point - Pivot - (Span * (Vector3.Dot(point - Pivot, Span) / length));
        Carrier.AddForce(lengthwise + ((force - lengthwise) * ShareAt(point)), Pivot + across);
    }

    internal void ReleaseShapes()
    {
        foreach (var shape in _shapes)
        {
            shape.Dispose();
        }
    }
}

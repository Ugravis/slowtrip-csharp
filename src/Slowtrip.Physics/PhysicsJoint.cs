using System.Numerics;
using JoltPhysicsSharp;

namespace Slowtrip.Physics;

/// <summary>
/// A joint that keeps a point of two bodies together and lets them turn about it, within limits. Points are in
/// body space; both bodies share the same axes when aligned (X right, Y up, -Z forward). Angles in radians, either way.
/// </summary>
/// <param name="MaxYaw">About the vertical axis.</param>
/// <param name="MaxPitch">About the lateral axis.</param>
/// <param name="MaxRoll">About the longitudinal axis.</param>
public readonly record struct JointDesc(Vector3 PointA, Vector3 PointB, float MaxYaw, float MaxPitch, float MaxRoll);

/// <summary>
/// Handle to a joint between two dynamic bodies of a <see cref="PhysicsWorld"/> (see <see cref="PhysicsWorld.CreateJoint"/>).
/// It goes on through changes of their masses. Reading it is allocation-free.
/// </summary>
public sealed class PhysicsJoint
{
    private readonly SixDOFConstraint _constraint;

    internal PhysicsJoint(SixDOFConstraint constraint, PhysicsBody a, PhysicsBody b)
    {
        _constraint = constraint;
        A = a;
        B = b;
    }

    public PhysicsBody A { get; }

    public PhysicsBody B { get; }

    internal SixDOFConstraint Constraint => _constraint;

    /// <summary>What the joint gave to the momentum of <see cref="B"/> at the last step, N·s, world space; the opposite to <see cref="A"/>.</summary>
    public Vector3 Impulse => _constraint.TotalLambdaPosition;

    /// <summary>Off while its bodies are out of the world (<see cref="PhysicsBody.Leave"/>).</summary>
    public bool Enabled
    {
        get => _constraint.Enabled;
        set => _constraint.Enabled = value;
    }

    /// <summary>The bodies were moved by hand: forget the forces of the last step.</summary>
    public void Reset() => _constraint.ResetWarmStart();

    /// <summary>The centre of mass of <paramref name="body"/> moved by <paramref name="shift"/>, in body space.</summary>
    internal void ShiftCenterOfMass(PhysicsBody body, Vector3 shift)
    {
        var id = body.Id;
        _constraint.NotifyShapeChanged(id, shift);
    }
}

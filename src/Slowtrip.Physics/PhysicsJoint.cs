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
/// Handle to a joint between two dynamic bodies of a <see cref="PhysicsWorld"/> (see <see cref="PhysicsWorld.CreateJoint"/>
/// and <see cref="PhysicsWorld.CreateRod"/>).
/// It goes on through changes of their masses. Reading it is allocation-free.
/// </summary>
public sealed class PhysicsJoint
{
    private readonly TwoBodyConstraint _constraint;
    private readonly Vector3 _pointA; // Ends of a rod, in body space.
    private readonly Vector3 _pointB;

    internal PhysicsJoint(TwoBodyConstraint constraint, PhysicsBody a, PhysicsBody b, Vector3 pointA = default, Vector3 pointB = default)
    {
        _constraint = constraint;
        _pointA = pointA;
        _pointB = pointB;
        A = a;
        B = b;
    }

    public PhysicsBody A { get; }

    public PhysicsBody B { get; }

    internal TwoBodyConstraint Constraint => _constraint;

    /// <summary>What the joint gave to the momentum of <see cref="B"/> at the last step, N·s, world space; the opposite to <see cref="A"/>.</summary>
    public Vector3 Impulse => _constraint switch
    {
        SixDOFConstraint joint => joint.TotalLambdaPosition,
        HingeConstraint hinge => hinge.TotalLambdaPosition,
        DistanceConstraint rod => RodDirection() * rod.TotalLambdaPosition,
        _ => Vector3.Zero,
    };

    /// <summary>Off while its bodies are out of the world (<see cref="PhysicsBody.Leave"/>).</summary>
    public bool Enabled
    {
        get => _constraint.Enabled;
        set => _constraint.Enabled = value;
    }

    /// <summary>The bodies were moved by hand: forget the forces of the last step.</summary>
    public void Reset() => _constraint.ResetWarmStart();

    /// <summary>Another length for a rod (<see cref="PhysicsWorld.CreateRod"/>), m. A little at a time: the bodies are moved to it.</summary>
    public void SetRodLength(float length) => ((DistanceConstraint)_constraint).SetDistance(length, length);

    /// <summary>Of a hinge (<see cref="PhysicsWorld.CreateHinge"/>): how far <see cref="B"/> has turned about its axis from <see cref="A"/>, rad.</summary>
    public float HingeAngle => ((HingeConstraint)_constraint).CurrentAngle;

    /// <summary>How fast the motor of a hinge turns <see cref="B"/>, rad/s, as hard as it can: 0 holds it.</summary>
    public void DriveHinge(float speed)
    {
        var hinge = (HingeConstraint)_constraint;
        hinge.MotorState = MotorState.Velocity;
        hinge.TargetAngularVelocity = speed;
    }

    /// <summary>Its motor lets it turn: only its friction holds it.</summary>
    public void FreeHinge() => ((HingeConstraint)_constraint).MotorState = MotorState.Off;

    /// <summary>Unit world direction from the end on <see cref="A"/> to the one on <see cref="B"/>.</summary>
    private Vector3 RodDirection()
    {
        var span = B.Position + Vector3.Transform(_pointB, B.Rotation) - A.Position - Vector3.Transform(_pointA, A.Rotation);
        var length = span.Length();
        return length > 1e-4f ? span / length : Vector3.Zero;
    }

    /// <summary>The centre of mass of <paramref name="body"/> moved by <paramref name="shift"/>, in body space.</summary>
    internal void ShiftCenterOfMass(PhysicsBody body, Vector3 shift)
    {
        var id = body.Id;
        _constraint.NotifyShapeChanged(id, shift);
    }
}

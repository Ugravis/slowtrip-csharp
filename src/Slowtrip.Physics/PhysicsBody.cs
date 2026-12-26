using System.Numerics;
using JoltPhysicsSharp;

namespace Slowtrip.Physics;

/// <summary>
/// Handle to a dynamic rigid body of a <see cref="PhysicsWorld"/>. Every member is allocation-free.
/// Forces apply to the next <see cref="PhysicsWorld.Step"/> only. Not thread-safe: use between steps.
/// </summary>
public sealed class PhysicsBody
{
    private readonly Body _body;
    private readonly BodyInterface _bodies;
    private Shape _inner; // The collision shape, around its own centre of mass...
    private Vector3 _innerCenter; // ...which is there in body space.
    private readonly List<PhysicsJoint> _joints = [];
    private Vector3 _centerOfMass; // Body space.
    private Shape[] _shapes; // Held for the shape filter: the binding would create a wrapper at each contact otherwise.

    internal PhysicsBody(Body body, BodyInterface bodies, float mass, Shape[] shapes, Shape inner, Vector3 innerCenter, Vector3 centerOfMass)
    {
        _centerOfMass = centerOfMass;
        _shapes = shapes;
        _body = body;
        _bodies = bodies;
        _inner = inner;
        _innerCenter = innerCenter;
        Mass = mass;
    }

    internal BodyID Id => _body.ID;

    internal Body Handle => _body;

    /// <summary>To call once the body is destroyed.</summary>
    internal void ReleaseShapes()
    {
        foreach (var shape in _shapes)
        {
            shape.Dispose();
        }
    }

    public float Mass { get; private set; }

    /// <summary>False once asleep: no motion until woken by a force, a contact or <see cref="Wake"/>.</summary>
    public bool IsActive => _body.IsActive;

    public Vector3 Position
    {
        get
        {
            _body.GetPosition(out var p);
            return p;
        }
    }

    public Quaternion Rotation
    {
        get
        {
            _body.GetRotation(out var q);
            return q;
        }
    }

    public Vector3 CenterOfMass
    {
        get
        {
            _body.GetCenterOfMassPosition(out var p);
            return p;
        }
    }

    public Vector3 LinearVelocity
    {
        get
        {
            _body.GetLinearVelocity(out var v);
            return v;
        }
    }

    public Vector3 AngularVelocity
    {
        get
        {
            _body.GetAngularVelocity(out var w);
            return w;
        }
    }

    /// <summary>Velocity of a world-space point attached to the body.</summary>
    public Vector3 PointVelocity(Vector3 point)
    {
        _body.GetPointVelocity(point, out var v);
        return v;
    }

    /// <summary>Sum of the forces added since the last physics step, N.</summary>
    public Vector3 AccumulatedForce => _body.GetAccumulatedForce();

    /// <summary>World-space inverse inertia tensor (row-vector convention: w = L * M).</summary>
    public Matrix4x4 InverseInertia
    {
        get
        {
            _body.GetInverseInertia(out var m);
            return m;
        }
    }

    /// <summary>
    /// Mass seen by an impulse along <paramref name="direction"/> (unit) at <paramref name="point"/>:
    /// 1 / (1/m + (r x d) . I⁻¹ (r x d)).
    /// </summary>
    public float EffectiveMass(Vector3 point, Vector3 direction)
    {
        var rxd = Vector3.Cross(point - CenterOfMass, direction);
        var angular = Vector3.Dot(rxd, Vector3.TransformNormal(rxd, InverseInertia));
        return 1f / ((1f / Mass) + angular);
    }

    /// <summary>
    /// Inertia tensor of a solid box about a point <paramref name="offset"/> away from its centre (either way), in kg·m².
    /// Those of several boxes about one point add up.
    /// </summary>
    public static Matrix4x4 BoxInertia(Vector3 size, float mass, Vector3 offset)
    {
        var s = size * size / 12f;
        var o = offset * offset;
        return new Matrix4x4(
            mass * (s.Y + s.Z + o.Y + o.Z), -mass * offset.X * offset.Y, -mass * offset.X * offset.Z, 0f,
            -mass * offset.X * offset.Y, mass * (s.X + s.Z + o.X + o.Z), -mass * offset.Y * offset.Z, 0f,
            -mass * offset.X * offset.Z, -mass * offset.Y * offset.Z, mass * (s.X + s.Y + o.X + o.Y), 0f,
            0f, 0f, 0f, 0f);
    }

    /// <summary>
    /// Dynamic bodies: another mass, centre of mass (body space) and inertia about it (see <see cref="BoxInertia"/>). The
    /// body stays where it is, keeps its velocity and wakes. Allocates: for a change of load, not for every step.
    /// </summary>
    public void SetMass(float mass, Vector3 centerOfMass, Matrix4x4 inertia)
    {
        var shift = centerOfMass - _centerOfMass;
        _centerOfMass = centerOfMass;
        Shape shape = new OffsetCenterOfMassShape(centerOfMass - _innerCenter, _inner);
        _bodies.SetShape(_body.ID, shape, false, InWorld ? Activation.Activate : Activation.DontActivate);
        _shapes[^1].Dispose(); // The body no longer uses it.
        _shapes[^1] = shape;

        inertia.M44 = 1f; // Jolt wants a 4x4 with nothing in its last row and column.
        var properties = new MassProperties { Mass = mass, Inertia = inertia };
        _body.MotionProperties.SetMassProperties(AllowedDOFs.All, properties);
        Mass = mass;
        foreach (var joint in _joints)
        {
            joint.ShiftCenterOfMass(this, shift);
        }
    }

    /// <summary>
    /// Another collision shape, built by <see cref="PhysicsWorld.SetColliders"/>: the mass, its centre and the pose stay. Allocates.
    /// </summary>
    internal void SetShape(Shape[] parts, Shape inner, Vector3 innerCenter)
    {
        var before = _shapes;
        _inner = inner;
        _innerCenter = innerCenter;
        Shape shape = new OffsetCenterOfMassShape(_centerOfMass - innerCenter, inner);
        _bodies.SetShape(_body.ID, shape, false, InWorld ? Activation.Activate : Activation.DontActivate);
        _shapes = [.. parts, inner, shape];
        foreach (var old in before)
        {
            old.Dispose(); // The body no longer uses them.
        }
    }

    /// <summary>False between <see cref="Leave"/> and <see cref="Return"/>.</summary>
    public bool InWorld { get; private set; } = true;

    /// <summary>
    /// Out of the world: no motion, no contacts, no cost, until <see cref="Return"/>. It keeps a pose, set with
    /// <see cref="Carry"/>. Its joints must be off (<see cref="PhysicsJoint.Enabled"/>) unless the other body leaves too.
    /// </summary>
    public void Leave()
    {
        if (InWorld)
        {
            _bodies.SetLinearAndAngularVelocity(_body.ID, Vector3.Zero, Vector3.Zero);
            _bodies.RemoveBody(_body.ID);
            InWorld = false;
        }
    }

    /// <summary>Back in the world, awake, where it is, at the given velocity (at the centre of mass).</summary>
    public void Return(Vector3 linear, Vector3 angular)
    {
        if (!InWorld)
        {
            InWorld = true;
            _bodies.AddBody(_body.ID, Activation.Activate);
            _bodies.SetLinearAndAngularVelocity(_body.ID, linear, angular);
        }
    }

    /// <summary>Out of the world only: moves it along with what carries it.</summary>
    public void Carry(Vector3 position, Quaternion rotation) =>
        _bodies.SetPositionAndRotation(_body.ID, position, rotation, Activation.DontActivate);

    /// <summary>In body space.</summary>
    internal Vector3 LocalCenterOfMass => _centerOfMass;

    internal List<PhysicsJoint> Joints => _joints;

    /// <summary>Dynamic bodies: imposes the velocity (at the centre of mass), whatever moved the body before. Wakes it.</summary>
    public void SetVelocity(Vector3 linear, Vector3 angular)
    {
        if (!InWorld)
        {
            return;
        }

        _bodies.ActivateBody(_body.ID);
        _bodies.SetLinearAndAngularVelocity(_body.ID, linear, angular);
    }

    public void AddForce(Vector3 force, Vector3 point) => _body.AddForceAtPosition(force, point);

    public void AddForce(Vector3 force) => _body.AddForce(force);

    public void AddTorque(Vector3 torque) => _body.AddTorque(torque);

    /// <summary>Nothing out of the world.</summary>
    public void Wake()
    {
        if (InWorld)
        {
            _bodies.ActivateBody(_body.ID);
        }
    }

    /// <summary>Puts it to sleep at once, as it is. Bodies joined or leaning on each other go together, or wake each other.</summary>
    public void Sleep()
    {
        if (InWorld)
        {
            _bodies.SetLinearAndAngularVelocity(_body.ID, Vector3.Zero, Vector3.Zero);
            _bodies.DeactivateBody(_body.ID);
        }
    }

    /// <summary>Restarts the countdown to sleep: the body stays awake at least another sleep delay. Nothing out of the world.</summary>
    public void ResetSleepTimer()
    {
        if (InWorld)
        {
            _bodies.ResetSleepTimer(_body.ID);
        }
    }

    /// <summary>Kinematic bodies: moves to a pose over <paramref name="dt"/> seconds, pushing what it meets.</summary>
    public void MoveKinematic(Vector3 position, Quaternion rotation, float dt) =>
        _bodies.MoveKinematic(_body.ID, position, rotation, dt);

    /// <summary>Teleports the body, stops it and wakes it (it may be dropped in the air).</summary>
    public void Reset(Vector3 position, Quaternion rotation)
    {
        _bodies.SetPositionRotationAndVelocity(_body.ID, position, rotation, Vector3.Zero, Vector3.Zero);
        Wake();
    }
}

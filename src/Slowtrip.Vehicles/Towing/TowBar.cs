using System.Numerics;
using Slowtrip.Physics;
using Slowtrip.Vehicles.Definitions;
using Slowtrip.Vehicles.Simulation;
using Slowtrip.Vehicles.Winching;

namespace Slowtrip.Vehicles.Towing;

/// <summary>
/// A rigid triangular tow bar between two vehicles (see <see cref="TowBarFit"/>). Its arms are two massless rods from the tow point:
/// together they let the bar swing up and down at its base and turn about its tip, and hold everything else, so the vehicle
/// pulled follows like a trailer. Fitted askew, its arms slide as the vehicles roll until the triangle is even, then lock for good.
/// Its arms are
/// solid: boxes of the vehicle pulled, so they stop against the other one and what stands around. Costs two constraints in the solver.
/// Allocation-free once fitted, but for the moment its arms lock.
/// </summary>
public sealed class TowBar
{
    private const float LoadSmoothing = 0.2f; // s
    private const float SettleShare = 0.25f; // m the tip comes back towards the middle for each metre rolled.
    private const float SettleSpeed = 0.1f; // m/s. Slower, the vehicles stand: nothing slides.
    private const float ArmRadius = 0.035f; // m, of the boxes.
    private const float TipClearance = 0.25f; // m from the tip where they stop: the ring is free to turn there.
    private const float LeastAlong = 0.2f; // m/s. Pulled nearly sideways, the wheels go to full lock.

    private readonly PhysicsJoint _left;
    private readonly PhysicsJoint _right;
    private readonly Vector3 _tip; // In the space of the vehicle that pulls.
    private readonly Vector3 _leftFoot; // Ends of the base, in that of the vehicle pulled.
    private readonly Vector3 _rightFoot;
    private readonly float _halfBase;
    private float _offset; // Of the tip, m to the right of the middle of the base...
    private float _offsetSpeed; // ...and how fast it changes, m/s.
    private readonly float _steerShare; // Sideways speed of the front wheels for that of the tip.

    internal TowBar(PhysicsWorld world, in TowBarFit fit)
    {
        Fit = fit;
        _tip = Tow.Definition.TowPoints[fit.TowPoint].Hook;
        var towed = Towed.Definition;
        _leftFoot = TowBarFit.Foot(towed, fit.End, -1);
        _rightFoot = TowBarFit.Foot(towed, fit.End, 1);
        _halfBase = TowBarFit.HalfBase(towed);
        _offset = fit.Offset;
        _left = world.CreateRod(TowBody, TowedBody, _tip, _leftFoot, LeftArm);
        _right = world.CreateRod(TowBody, TowedBody, _tip, _rightFoot, RightArm);

        var tipForward = -Vector3.Transform(fit.Tip() - TowedBody.Position, Quaternion.Conjugate(TowedBody.Rotation)).Z;
        var pivot = towed.FixedSteerPivot; // Those wheels do not slide sideways: everything turns about them.
        _steerShare = (towed.Axles[0].Forward - pivot) / (tipForward - pivot);
        PlaceColliders();
        TowBody.Wake();
        TowedBody.Wake();
    }

    /// <summary>What it joins, and how it was fitted.</summary>
    public TowBarFit Fit { get; }

    /// <summary>Length of the arm to the left end of the base now, m.</summary>
    public float LeftArm => Arm(-1f);

    /// <summary>The same to the right end, m.</summary>
    public float RightArm => Arm(1f);

    /// <summary>The triangle is even: its arms are locked.</summary>
    public bool Locked => _offset == 0f;

    /// <summary>The vehicle that pulls.</summary>
    public Vehicle Tow => Fit.Tow;

    /// <summary>The vehicle pulled.</summary>
    public Vehicle Towed => Fit.Towed;

    /// <summary>What it pulls with: the frame its tip is on.</summary>
    private PhysicsBody TowBody => Tow.BodyAt(Tow.Definition.TowPoints[Fit.TowPoint].Side);

    /// <summary>What it pulls: the frame its base is on.</summary>
    private PhysicsBody TowedBody => Towed.BodyAt(End);

    /// <summary>The end of <see cref="Towed"/> it is under.</summary>
    public VehicleSide End => Fit.End;

    /// <summary>Force between the two vehicles, without its quick jolts, for display, N.</summary>
    public float Load { get; private set; }

    /// <summary>The vehicle at the other end.</summary>
    public Vehicle Other(Vehicle vehicle) => vehicle == Tow ? Towed : Tow;

    /// <summary>World position of the tip between the last two steps, as drawn.</summary>
    public Vector3 Tip(float alpha) => Tow.InterpolatePoint(_tip, Tow.Definition.TowPoints[Fit.TowPoint].Side, alpha);

    /// <summary>World position of a foot between the last two steps, as drawn. <paramref name="side"/>: -1 left, 1 right.</summary>
    public Vector3 Foot(int side, float alpha) => Towed.InterpolatePoint(side < 0 ? _leftFoot : _rightFoot, End, alpha);

    /// <summary>What the bar took from the momentum of that vehicle at the last step, N·s, world space.</summary>
    internal Vector3 ImpulseFrom(Vehicle vehicle)
    {
        var towed = _left.Impulse + _right.Impulse;
        return vehicle == Tow ? towed : -towed;
    }

    /// <summary>Before the physics step: slides the arms of a bar fitted askew, as far as the vehicles roll.</summary>
    internal void Settle(float dt)
    {
        _offsetSpeed = 0f;
        var speed = TowBody.LinearVelocity.Length();
        if (Locked || speed < SettleSpeed)
        {
            return;
        }

        var before = _offset;
        _offset -= MathF.CopySign(MathF.Min(MathF.Abs(_offset), SettleShare * speed * dt), _offset);
        _offsetSpeed = (_offset - before) / dt;
        _left.SetRodLength(LeftArm);
        _right.SetRodLength(RightArm);
        if (Locked)
        {
            PlaceColliders(); // Not at each step: they were off by the little the arms had to slide.
        }
    }

    /// <summary>A box along each arm, in the space of the vehicle pulled.</summary>
    private void PlaceColliders()
    {
        var tip = Vector3.Transform(Fit.Tip() - TowedBody.Position, Quaternion.Conjugate(TowedBody.Rotation));
        Towed.SetBarColliders([Box(_leftFoot, tip), Box(_rightFoot, tip)], End);

        static ColliderBox Box(Vector3 foot, Vector3 tip)
        {
            var span = tip - foot;
            var length = span.Length();
            var direction = span / length;
            var half = (length - TipClearance) * 0.5f;
            var turn = Quaternion.CreateFromYawPitchRoll(MathF.Atan2(direction.X, direction.Z), -MathF.Asin(Math.Clamp(direction.Y, -1f, 1f)), 0f); // Z along the arm.
            return new ColliderBox(foot + (direction * half), new Vector3(ArmRadius, ArmRadius, half)) { Rotation = turn };
        }
    }

    /// <summary>To an end of the base (-1 left, 1 right) from the tip, which stays as far from its middle.</summary>
    private float Arm(float side) => MathF.Sqrt((Fit.Length * Fit.Length) + (_halfBase * _halfBase) - (2f * side * _halfBase * _offset));

    /// <summary>After the physics step.</summary>
    internal void Measure(float dt)
    {
        var force = TowBody.IsActive || TowedBody.IsActive ? (_left.Impulse + _right.Impulse).Length() / dt : 0f;
        Load += (force - Load) * MathF.Min(dt / LoadSmoothing, 1f);
    }

    internal void Release(PhysicsWorld world)
    {
        world.DestroyJoint(_left);
        world.DestroyJoint(_right);
        Towed.SetBarColliders([], End);
    }

    /// <summary>
    /// What <see cref="Towed"/> does with nobody at its wheel: its front wheels roll the way the bar takes them, forwards or
    /// backwards, and it brakes along with the vehicle that pulls, like a trailer.
    /// </summary>
    internal TowAssist Assist()
    {
        var steer = Towed.Assist.Steer; // Standing, the wheels do not turn on the spot.
        var velocity = TowBody.PointVelocity(TowBody.Position + Vector3.Transform(_tip, TowBody.Rotation));
        if (velocity.LengthSquared() > TowAssist.SteerFromSpeed * TowAssist.SteerFromSpeed)
        {
            var local = Vector3.Transform(velocity, Quaternion.Conjugate(TowedBody.Rotation));
            var along = MathF.CopySign(MathF.Max(MathF.Abs(local.Z), LeastAlong), -local.Z);
            steer = MathF.Atan((local.X - _offsetSpeed) * _steerShare / along);
        }

        return new TowAssist(true, steer, Tow.Brake);
    }
}

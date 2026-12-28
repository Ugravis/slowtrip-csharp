using System.Numerics;
using Slowtrip.Physics;
using Slowtrip.Vehicles.Definitions;
using Slowtrip.Vehicles.Simulation;

namespace Slowtrip.Vehicles.Winching;

/// <summary>What the driver asks of a winch.</summary>
public enum WinchCommand : byte
{
    Hold,
    ReelIn,
    PayOut,
}

/// <summary>
/// One winch of a vehicle: its cable, what it is hooked to, and how hard it pulls. The cable is a stiff one-way
/// spring: it pulls when longer than what the drum let out, never pushes. It does not break: overloaded, the
/// drum slips and lets cable out, until none is left. Allocation-free.
/// </summary>
public sealed class Winch
{
    /// <summary>Shortest cable the drum leaves out, m: the hook stops short of the fairlead.</summary>
    public const float MinLength = 1f;

    /// <summary>Load the drum's brake holds before slipping, as a multiple of <see cref="WinchDefinition.Pull"/>.</summary>
    public const float HoldRatio = 1.5f;

    private const float EndRatio = 4f; // Hardest a cable all let out may pull, as a multiple of the motor's: it stops a moving vehicle.
    private const float HoldStretch = 0.12f; // m the cable gives under the load the brake holds: sets its stiffness.
    private const float TowGive = 1.6f; // m the cable gives softly between two vehicles, like a tow rope: snapping taut, it does not jolt them...
    private const float TowDampingFrom = 0.3f; // ...m of give over which the damping comes in...
    private const float TowDamping = 0.3f; // ...up to this, of critical...
    private const float TowFrequency = 2.2f; // ...rad/s at which they bounce on it.
    private const float Damping = 0.6f; // Of critical, along the cable.
    private const float HookSlack = 0.4f; // m let out beyond the distance when hooking...
    private const float HookSlackShare = 0.03f; // ...plus this share of it: the cable lies loose.
    private const float SlackSpeed = 3f; // Times faster with nothing on the cable...
    private const float PayOutSpeed = 1.5f; // ...and when letting out under load.
    private const float LoadSlowing = 2f; // How fast the motor slows under load: at a quarter of its pull, half its speed; at full pull, it stalls.
    private const float LoadSmoothing = 0.2f; // s
    private const float ClosingSmoothing = 0.05f; // s
    private const float StuckSpeed = 1.5f; // m/s. Slower, on the throttle, the vehicle gives all it has against the cable.
    private const float StrainFrom = 0.1f; // Share of the pull from which that counts.
    private const float SpinUp = 0.25f; // s for the drum to reach its speed, or stop.

    private bool _fresh; // Hooked since the last step.
    private float _distance; // Way to the target at the last step, m.
    private float _previousSlack; // One step before, for drawing.
    private float _speed; // Of the cable at the drum, m/s, positive coming in.

    internal Winch(Vehicle vehicle, WinchDefinition definition)
    {
        Vehicle = vehicle;
        Definition = definition;
    }

    public Vehicle Vehicle { get; }

    public WinchDefinition Definition { get; }

    public WinchTarget Target { get; private set; }

    public bool Attached => Target.Exists;

    /// <summary>Cable let out, m; 0 when not hooked.</summary>
    public float Length { get; private set; }

    /// <summary>Pull on the cable at the last step, N.</summary>
    public float Tension { get; private set; }

    /// <summary><see cref="Tension"/> without its quick jolts, for display, N.</summary>
    public float Load { get; private set; }

    /// <summary>
    /// How hard it is going, 0..1, smoothed, for display. 1: the motor stalls, or the driver is flat out against the
    /// cable without moving, whatever the tires manage to pull.
    /// </summary>
    public float Effort { get; private set; }

    /// <summary>Way of the cable, over the ground and obstacles, as of the last step.</summary>
    public CablePath Path { get; } = new();

    /// <summary>
    /// Most cable that can be out, m: <see cref="WinchDefinition.CableLength"/>, or a little more when an
    /// anchor within reach needed a detour.
    /// </summary>
    public float Capacity { get; private set; }

    /// <summary>Most the drum ever holds without letting cable out, N.</summary>
    public float HoldLoad => Definition.Pull * HoldRatio;

    /// <summary>Cable let out beyond the way to the target at the last step, m; 0 when taut.</summary>
    public float Slack { get; private set; }

    /// <summary><see cref="Slack"/> between the last two steps, m.</summary>
    public float SlackAt(float alpha) => _previousSlack + ((Slack - _previousSlack) * alpha);

    /// <summary>How fast the way to the target shrinks, smoothed, m/s.</summary>
    public float Closing { get; private set; }

    /// <summary>Kept until changed: set it every frame, or <see cref="WinchCommand.Hold"/> to stop.</summary>
    public WinchCommand Command { get; set; }

    /// <summary>World position of the fairlead now, as the physics has it.</summary>
    public Vector3 Position() => Body.Position + Vector3.Transform(Definition.Position, Body.Rotation);

    /// <summary>What it is fitted on: either frame of an articulated vehicle.</summary>
    private Physics.PhysicsBody Body => Vehicle.BodyAt(Definition.Side);

    /// <summary>Unit world direction out of the side the winch is on.</summary>
    public Vector3 Outward() => Vector3.Transform(Definition.Side.Outward(), Body.Rotation);

    /// <summary>
    /// Hooks the cable, loose. False, and nothing changes, when the target is out of reach, on the
    /// winch's own vehicle or the one that tows it, or on a vehicle strapped to a trailer.
    /// </summary>
    public bool Attach(in WinchTarget target)
    {
        if (!target.Exists || target.Vehicle == Vehicle || (target.Vehicle is { } hooked && (hooked == Vehicle.TowedBy || hooked.StrappedTo != null)))
        {
            return false;
        }

        var distance = Vector3.Distance(Position(), target.Position());
        if (distance > Definition.CableLength)
        {
            return false;
        }

        Detach();
        Target = target;
        Capacity = Definition.CableLength;
        LieLoose(distance);
        _fresh = true;
        return true;
    }

    public void Detach()
    {
        if (!Attached)
        {
            return;
        }

        Vehicle.Body.Wake(); // What the cable held is free to move.
        Target.Vehicle?.Body.Wake();
        Target = default;
        Path.Clear();
        Length = 0f;
        Tension = 0f;
        Load = 0f;
        Effort = 0f;
        Slack = 0f;
        Closing = 0f;
        Command = WinchCommand.Hold;
        _speed = 0f;
    }

    /// <summary>Turns the drum, then pulls both ends of the cable for the coming physics step of <paramref name="dt"/> seconds.</summary>
    internal void Step(PhysicsWorld world, float dt)
    {
        var from = Position();
        var to = Target.Position();
        Path.Update(world, from, to, Target.Clearance, new GroundScope(Vehicle.HasDeck));
        var distance = Path.Length;
        if (_fresh)
        {
            _distance = distance;
            _fresh = false;
            Capacity = MathF.Max(Definition.CableLength, distance);
            LieLoose(distance);
        }

        Closing += (((_distance - distance) / dt) - Closing) * MathF.Min(dt / ClosingSmoothing, 1f);
        _distance = distance;
        Turn(distance, dt);
        _previousSlack = Slack;
        Tension = Pull(from, to, distance, dt);
        var follow = MathF.Min(dt / LoadSmoothing, 1f);
        Load += (Tension - Load) * follow;
        Effort += (Strain() - Effort) * follow;
    }

    private float Strain()
    {
        var load = Math.Clamp(Tension / Definition.Pull, 0f, 1f);
        var forward = Vector3.Transform(-Vector3.UnitZ, Vehicle.Body.Rotation);
        if (Vehicle.Controls.Drive * Vector3.Dot(forward, Path.FromDirection) >= 0f)
        {
            return load; // Off the throttle, or going the cable's way.
        }

        var stuck = Math.Clamp(1f - (MathF.Abs(Vehicle.ForwardSpeed) / StuckSpeed), 0f, 1f);
        return MathF.Max(load, Vehicle.Throttle * stuck * MathF.Min(load / StrainFrom, 1f));
    }

    private void LieLoose(float distance)
    {
        Length = Math.Clamp(distance + HookSlack + (distance * HookSlackShare), MinLength, Capacity);
        Slack = MathF.Max(Length - distance, 0f);
        _previousSlack = Slack;
    }

    /// <summary>The cable is the same tension all along: it slides freely over its bends. Returns it, N.</summary>
    private float Pull(Vector3 from, Vector3 to, float distance, float dt)
    {
        var stretch = distance - Length;
        Slack = MathF.Max(-stretch, 0f);
        if (stretch <= 0f || distance < 1e-3f)
        {
            return 0f;
        }

        var direction = Path.FromDirection;
        var back = Path.ToDirection;
        var body = Body;
        var other = Target.Vehicle?.BodyAt(Target.Side);
        var rate = -Vector3.Dot(body.PointVelocity(from), direction) - (other != null ? Vector3.Dot(other.PointVelocity(to), back) : 0f);
        var mass = 1f / ((1f / body.EffectiveMass(from, direction)) + (other != null ? 1f / other.EffectiveMass(to, back) : 0f));

        // The soft part between vehicles counts as less stretch once it is used up.
        var stiffness = HoldLoad / HoldStretch;
        var give = HoldStretch;
        if (other != null)
        {
            var soft = MathF.Min(mass * TowFrequency * TowFrequency, stiffness);
            var softened = TowGive * (1f - (soft / stiffness));
            give += softened;
            (stretch, stiffness) = stretch > TowGive ? (stretch - softened, stiffness) : (stretch, soft);
        }

        // Implicit spring and damper: stable however light the vehicle is for the cable.
        var damping = 2f * MathF.Sqrt(stiffness * mass) * (other != null ? TowDamping * MathF.Min((distance - Length) / TowDampingFrom, 1f) : Damping);
        var tension = ((stiffness * (stretch + (rate * dt))) + (damping * rate)) / (1f + (dt * (damping + (stiffness * dt)) / mass));
        if (Length < Capacity)
        {
            tension = MathF.Min(tension, HoldLoad);
            Length = MathF.Min(MathF.Max(Length, distance - give), Capacity); // The drum slips.
        }

        tension = Math.Clamp(tension, 0f, Definition.Pull * EndRatio);
        if (tension <= 0f)
        {
            return 0f;
        }

        // A body asleep ignores forces. Awake as long as something pulls on it.
        Hold(body);
        body.AddForce(direction * tension, from);
        if (other != null)
        {
            Hold(other);
            other.AddForce(back * tension, to);
        }

        return tension;
    }

    /// <summary>The motor follows the command, slower under load; it stalls at its full pull.</summary>
    private void Turn(float distance, float dt)
    {
        var taut = distance >= Length;
        var speed = Definition.ReelSpeed;
        var wanted = Command switch
        {
            WinchCommand.ReelIn => speed * (taut ? SpeedUnder(Tension / Definition.Pull) : SlackSpeed),
            WinchCommand.PayOut => -speed * (taut ? PayOutSpeed : SlackSpeed),
            _ => 0f,
        };
        var step = speed * SlackSpeed * dt / SpinUp;
        _speed = Command == WinchCommand.ReelIn && taut ? MathF.Min(_speed + step, wanted) : _speed + Math.Clamp(wanted - _speed, -step, step);
        Length = Math.Clamp(Length - (_speed * dt), MinLength, Capacity);
    }

    /// <summary>Share of its speed the motor keeps under a share of its strongest pull.</summary>
    private static float SpeedUnder(float load) => load >= 1f ? 0f : (1f - load) / (1f + (LoadSlowing * load));

    private static void Hold(PhysicsBody body)
    {
        if (!body.IsActive)
        {
            body.Wake();
        }

        body.ResetSleepTimer();
    }
}

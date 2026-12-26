using Slowtrip.Vehicles.Definitions;

namespace Slowtrip.Vehicles.Simulation;

/// <summary>A motorcycle: a two-wheeler (<c>Vehicle.Balance.cs</c>, <c>Vehicle.Cycle.cs</c>) with the engine of any other vehicle.</summary>
public sealed partial class Vehicle
{
    private const float TractionKept = 0.85f; // Of the grip of the rear tire, the most the engine asks for: more would only spin it.
    private const float LeastTraction = 0.3f; // Share of it left to the engine, however hard the turn.
    private const float EasedInTurn = 0.8f; // Of the throttle, at full steering...
    private const float EasedFrom = 8f; // m/s, from here...
    private const float EasedFull = 18f; // ...and all of it from here.
    private const float SlowCornering = 0.14f; // Of the hardest turn, up to this speed...
    private const float SlowTurn = 2.5f; // ...m/s...
    private const float FullTurn = 12f; // ...and all of it from here.
    private const float SlideResponse = 16f; // rad/s: how lively a drift opens and closes.
    private const float MostSlidePush = 150f; // rad/s²
    private const float HangFrom = 6f; // m/s. The rider moves to the inside of a turn from here...
    private const float HangFull = 14f; // ...and all the way from here.
    private const float HangRate = 2.5f; // 1/s

    /// <summary>A two-wheeler with an engine.</summary>
    public bool IsMotorcycle => Definition.Cycle?.Motor != null;

    /// <summary>
    /// Share of the throttle the rider keeps: full in line, less the harder they steer once it is fast. Otherwise the bike runs wider and wider. Boosting, all of it.
    /// </summary>
    private float ThrottleInTurn => HandbrakeEngaged || Boosting ? 1f
        : 1f - (EasedInTurn * MathF.Abs(_steer) * Math.Clamp((ForwardSpeed - EasedFrom) / (EasedFull - EasedFrom), 0f, 1f));

    /// <summary>
    /// Hardest turn asked for at this speed, share of the hardest of all: at walking pace the bike turns nearly upright and not on the spot, and
    /// leans more and more as it gets faster.
    /// </summary>
    private float CorneringAtSpeed => float.Lerp(SlowCornering, 1f, Math.Clamp((MathF.Abs(ForwardSpeed) - SlowTurn) / (FullTurn - SlowTurn), 0f, 1f));

    /// <summary>Traction control: the torque at the rear wheel the tire can pass on, next to what it does in the turn.</summary>
    private float HoldTraction(float torque)
    {
        const int Rear = 2; // Its first half; the other is the same.
        var most = 2f * _wheels[Rear].Load * Grip(Rear).Friction;
        var turning = Mass * 0.5f * MathF.Abs(ForwardSpeed * Body.AngularVelocity.Y);
        var left = MathF.Sqrt(MathF.Max((most * most) - (turning * turning), most * most * LeastTraction * LeastTraction));
        var held = _wheels[Rear].InContact ? MathF.Min(torque, left * TractionKept * _driveRadius) : torque;
        _powertrain.WheelTorque = held;
        return held;
    }

    /// <summary>How much the slide of a drift has the heading, rather than the line steered, 0 to 1: at once, and until it is over.</summary>
    private float SlideHeld => MathF.Min(_drift * 4f, 1f);

    /// <summary>
    /// Opens the slide of a drift, holds it and closes it, critically damped: most of what turns a leaning bike is its lean, not its tires, and the
    /// assist of a car, which goes by those (<see cref="AssistDrift"/>), would swing it from side to side.
    /// </summary>
    private void HoldSlide(System.Numerics.Vector3 up, int contacts)
    {
        if (_drift <= 0f || contacts == 0 || ForwardSpeed <= 1f)
        {
            return;
        }

        var wanted = -_steer * _drift * Definition.Handling.DriftAngle * (MathF.PI / 180f);
        var push = (SlideResponse * SlideResponse * (wanted - _slide)) - (2f * SlideResponse * _slideRate);
        var inertia = 1f / System.Numerics.Vector3.Dot(up, System.Numerics.Vector3.TransformNormal(up, Body.InverseInertia));
        Body.AddTorque(up * (inertia * SlideHeld * Math.Clamp(push, -MostSlidePush, MostSlidePush)));
    }

    /// <summary>Of a motorcycle's rider: how they sit follows the speed, the boost and the turn.</summary>
    private void UpdateMotorcyclePosture(MotorcycleDefinition motor, float dt)
    {
        const float FastestSitting = 20f; // m/s. They bend down with the speed, from here...
        const float FastestAt = 45f; // ...to here on the road...
        const float FastestOffRoad = 28f; // ...or here off it.
        var attack = motor.Stance == RidingStance.Attack;
        var airborne = !_wheels[0].InContact && !_wheels[2].InContact;
        var fast = Brake > 0f ? 0f : Math.Clamp((ForwardSpeed - (FastestSitting * (attack ? 0.5f : 1f))) / ((attack ? FastestOffRoad : FastestAt) - (FastestSitting * (attack ? 0.5f : 1f))), 0f, 1f);
        var cycle = Definition.Cycle!;
        var lean = MathF.Asin(Math.Clamp(-System.Numerics.Vector3.Transform(System.Numerics.Vector3.UnitX, Body.Rotation).Y, -1f, 1f));
        var hang = Frozen || airborne ? 0f
            : Math.Clamp(lean / (cycle.MaxLean * (MathF.PI / 180f)), -1f, 1f) * Math.Clamp((ForwardSpeed - HangFrom) / (HangFull - HangFrom), 0f, 1f);
        var step = PostureRate * dt;
        Posture = new RiderPosture(
            FootDown,
            Approach(Posture.Standing, attack && !Frozen && (Boosting || airborne) ? 1f : 0f, step),
            Approach(Posture.Low, !attack && Boosting ? 1f : 0f, step),
            0f,
            _lift,
            -_squat,
            Approach(Posture.Fast, fast, step),
            Approach(Posture.Hang, hang, HangRate * dt));
    }
}

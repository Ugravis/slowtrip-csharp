using System.Numerics;
using Slowtrip.Physics;
using Slowtrip.Vehicles.Definitions;

namespace Slowtrip.Vehicles.Simulation;

/// <summary>
/// Riding a bicycle. It goes through the same step as other vehicles (two wheel casts, springs, tires); its balance is that of any two-wheeler
/// (<see cref="Balance"/>). Here: the rider's legs in place of an engine, and how they sit on it.
/// </summary>
public sealed partial class Vehicle
{
    private const float FootFrom = 1.6f; // m/s. No foot goes out any faster.
    private const float FootRate = 4f; // 1/s: how fast it goes.
    private const float BackwardsSpeed = 1.8f; // m/s, pushing with the feet...
    private const float BackwardsForce = 140f; // ...at most this hard, N.
    private const float WalkingPush = 1.4f; // m/s²: a motorcycle takes more, by its mass.
    private const float HoldBrakes = 0.5f;
    private const float PostureRate = 3f; // 1/s: how fast the rider sits up, stands or lies down.
    private const float SteepClimb = 0.1f; // Sine of a slope climbed standing...
    private const float SlowClimb = 4.5f; // ...below this speed, m/s.
    private const float FastFrom = 5.5f; // m/s. Without extensions, the rider bends down with the speed, from here...
    private const float FastAt = 9.5f; // ...to here.
    private const float AeroKept = 0.85f; // Of the speed the rider lies down at: they stay down to there.
    private const float AeroDrag = 0.2f; // Share of the drag it saves.
    private const float SlideSteer = 0.6f; // With Shift: steering past it slides the tail, off the pedals or braking; pedalling, it sprints.

    private PedalState _pedals;
    private float _crankPose; // At the last step and the one before.
    private float _previousCrankPose;

    /// <summary>A two-wheeler, bicycle or motorcycle.</summary>
    public bool IsCycle => Definition.Cycle != null;

    /// <summary>A bicycle.</summary>
    public bool IsPedalled => Definition.Cycle?.Pedals != null;

    /// <summary>Turns of the cranks per minute, 0 while freewheeling.</summary>
    public float Cadence => _pedals.Speed * (30f / MathF.PI);

    /// <summary>Gear of a bicycle, 1 the easiest.</summary>
    public int CycleGear => _pedals.Gear + 1;

    /// <summary>How much the rider stands on a foot, 0 riding to 1 stopped.</summary>
    public float FootDown { get; private set; } = 1f;

    /// <summary>How the rider holds themselves.</summary>
    public RiderPosture Posture { get; private set; } = new(1f, 0f, 0f, 0f, 0f, 0f, 0f);

    /// <summary>Standing on the pedals, all out.</summary>
    public bool Sprinting { get; private set; }

    /// <summary>Angle of the cranks between the last two steps, radians.</summary>
    public float InterpolateCranks(float alpha) => float.Lerp(_previousCrankPose, _crankPose, alpha);

    private void SnapshotCranks()
    {
        if (_pedals.Angle > MathF.Tau)
        {
            _pedals.Angle -= MathF.Tau;
            _previousCrankPose -= MathF.Tau;
        }
        else if (_pedals.Angle < 0f)
        {
            _pedals.Angle += MathF.Tau;
            _previousCrankPose += MathF.Tau;
        }

        _crankPose = _pedals.Angle;
    }

    /// <summary>Forwards pedals, or opens the throttle; backwards brakes, then pushes the bike back with the feet.</summary>
    private void UpdateRider(float drive, float dt)
    {
        if (drive != 0f || HandbrakeEngaged)
        {
            ResetCoast();
        }

        var brake = Frozen || HandbrakeEngaged ? 0f
            : drive == 0f ? MathF.Max(CoastBrake(dt), Assist.Brake)
            : drive < 0f && ForwardSpeed > ReverseSwitchSpeed ? -drive
            : drive > 0f && ForwardSpeed < -ReverseSwitchSpeed ? drive
            : 0f;
        if (Frozen && MathF.Abs(ForwardSpeed) > EmergencyFrom)
        {
            brake = HoldBrakes; // Left while rolling.
        }

        // An engine revs under the handbrake, its clutch open.
        var throttle = Frozen || (IsPedalled ? HandbrakeEngaged : !EngineRunning) ? 0f : MathF.Max(drive, 0f) * (brake > 0f ? 0f : 1f);
        throttle *= IsMotorcycle ? ThrottleInTurn : 1f;
        Throttle = Approach(Throttle, throttle, (throttle > Throttle ? ThrottleRise : ThrottleFall) * dt);
        Brake = Approach(Brake, brake, BrakeRate * dt);
        UpdateKick(throttle, dt);
        UpdateFoot(throttle, dt);
        UpdateStride(dt);
        UpdateWalk(drive, dt);
        UpdateLift(dt);
        if (Definition.Cycle!.Motor is { } motor)
        {
            UpdateMotorcyclePosture(motor, dt);
            return;
        }

        UpdateHop(dt);
        UpdatePosture(throttle, dt);
    }

    private void UpdatePosture(float throttle, float dt)
    {
        var climb = -Vector3.Transform(Vector3.UnitZ, Body.Rotation).Y;
        var bar = Definition.Cycle!.Handlebar;
        Sprinting = Controls.Sprint && throttle > 0f && !Frozen;
        var standing = !_kicking && (Sprinting || (throttle > 0f && climb > SteepClimb && ForwardSpeed < SlowClimb));
        var lean = LeanAngle;
        UpdateInside(lean);
        var hang = throttle > 0f || Frozen || Airborne || ForwardSpeed < StopFrom ? 0f
            : _inside * Math.Clamp(MathF.Max(MathF.Abs(lean) / (Definition.Cycle.MaxLean * (MathF.PI / 180f)), MathF.Abs(Controls.Steer)), 0f, 1f);
        var slide = Definition.Cycle.Frame.SuspensionFork && !Frozen ? _drift * MathF.Sign(_steer) : 0f; // A mountain bike's.
        var lying = Posture.Aero > 0f ? AeroKept : 1f;
        var aero = bar.AeroSpeed > 0f && !standing && Brake <= 0f && _lift == 0f && !Hopping && ForwardSpeed > bar.AeroSpeed * lying;
        var fast = bar.AeroSpeed > 0f || Brake > 0f ? 0f : Math.Clamp((ForwardSpeed - FastFrom) / (FastAt - FastFrom), 0f, 1f);
        var step = PostureRate * dt;
        Posture = new RiderPosture(
            FootDown,
            Approach(Posture.Standing, standing || Hopping ? 1f : 0f, Hopping ? HopRate * dt : _hop < 0f ? SettleRate * dt : step), // Off the saddle at once to hop, back on it as the legs unbend.
            Approach(Posture.Low, Sprinting ? 1f : 0f, step),
            Approach(Posture.Aero, aero ? 1f : 0f, step),
            _lift,
            _squat > 0f ? MathF.Min(_hop, -_squat) : _hop,
            Approach(Posture.Fast, fast, step),
            Approach(Posture.Hang, hang, TurnRate * dt),
            _stride,
            _walk,
            _walked,
            NextGaze(dt),
            Approach(Posture.Slide, slide, TurnRate * dt));
    }

    /// <summary>Drag area with the rider as they are, m².</summary>
    private float DragArea => Definition.Chassis.DragArea * (1f - (AeroDrag * (IsMotorcycle ? Posture.Low : Posture.Aero)));

    /// <summary>Torque at the rear wheel of a rider walking the bike back, N·m, 0 the rest of the time.</summary>
    private float PushBack(float wheelSpeed)
    {
        if (Controls.Drive >= 0f || HandbrakeEngaged || ForwardSpeed > ReverseSwitchSpeed)
        {
            return 0f;
        }

        var speed = -wheelSpeed * _driveRadius;
        return MathF.Max(BackwardsForce, IsMotorcycle ? Mass * WalkingPush : 0f) * _driveRadius * -Controls.Drive * Math.Clamp((BackwardsSpeed - speed) / BackwardsSpeed, 0f, 1f);
    }

    /// <summary>The frame between the wheels, and the handlebar. The rider goes through things.</summary>
    private static DynamicBodyDesc CycleBodyDesc(VehicleDefinition d, CycleDefinition cycle, ColliderBox[] wheels)
    {
        const float BarHalfHeight = 0.05f;
        var half = cycle.Motor != null ? 0.12f : 0.06f; // Of the frame.
        var c = d.Chassis;
        var frame = cycle.Frame;
        var bar = cycle.Handlebar;
        var front = frame.HeadBottom.Forward;
        var rear = frame.Saddle.Forward;
        ColliderBox[] boxes =
        [
            new(new Vector3(0f, (c.CollisionBottom + c.BeltHeight) * 0.5f, -(front + rear) * 0.5f), new Vector3(half, (c.BeltHeight - c.CollisionBottom) * 0.5f, (front - rear) * 0.5f)),
            new(bar.Position, new Vector3(bar.HalfWidth, BarHalfHeight, BarHalfHeight)),
            .. Array.ConvertAll(d.Axles, WallBox),
            new(new Vector3(0f, (c.BeltHeight + frame.Saddle.Height) * 0.5f, -rear), new Vector3(half, (frame.Saddle.Height - c.BeltHeight) * 0.5f, 0.12f)),
        ];
        return new DynamicBodyDesc(
            Boxes: boxes,
            WheelBoxes: wheels,
            CenterOfMass: c.CenterOfMass,
            Mass: d.RunningMass,
            InertiaBoxSize: cycle.Motor != null ? new Vector3(0.5f, 1.1f, 1.5f) : new Vector3(0.45f, 1.3f, 0.9f), // Of a rider crouched over the bike, about.
            Friction: 0.6f,
            Thin: true);

        // Of a wheel, what meets walls: cast downwards, it never sees one. From the hub up, clear of the kerbs, rocks and slopes it rolls over.
        static ColliderBox WallBox(AxleDefinition axle)
        {
            const float Height = 0.12f;
            var wheel = axle.Wheel;
            return new ColliderBox(new Vector3(0f, wheel.Radius + (Height * 0.5f), -axle.Forward), new Vector3(wheel.Width * 0.5f, Height * 0.5f, wheel.Radius * 0.96f));
        }
    }
}

/// <summary>How a rider holds themselves on a two-wheeler, each 0 to 1 but <paramref name="Lift"/>, <paramref name="Hop"/> and <paramref name="Hang"/>, -1 to 1.</summary>
/// <param name="FootDown">Stopped, a foot on the ground.</param>
/// <param name="Standing">On the pedals, off the saddle.</param>
/// <param name="Low">Crouched in a sprint, hands down on the drops of a road bar; lying on the tank of a motorcycle.</param>
/// <param name="Aero">Lying on the extensions of a road bar.</param>
/// <param name="Hop">Legs and arms bent, -1, to stretched, 1.</param>
/// <param name="Lift">Weight thrown forwards, -1, to back, 1.</param>
/// <param name="Fast">Bent down over a bar without extensions, at speed.</param>
/// <param name="Hang">Moved to the inside of a turn, -1 to the left, 1 to the right; on a bicycle, only the knee, off the pedals.</param>
/// <param name="Stride">m from the hips back to the foot on the ground, negative ahead of them.</param>
/// <param name="Walk">Both feet on the ground, walking the bike back.</param>
/// <param name="Step">Where they are in it: 0 to 1 is a step of each foot.</param>
/// <param name="Gaze">The head turned to where the bike goes, -1 to the left, 1 to the right.</param>
/// <param name="Slide">A foot off its pedal, over the ground inside a slide, -1 the left one, 1 the right one.</param>
public readonly record struct RiderPosture(float FootDown, float Standing, float Low, float Aero, float Lift, float Hop, float Fast, float Hang = 0f, float Stride = 0f, float Walk = 0f, float Step = 0f, float Gaze = 0f, float Slide = 0f)
{
    /// <summary>Of a foot walking the bike back, m.</summary>
    public const float StepLength = 0.45f;

    private const float FullPush = 0.3f; // m behind the hips.

    /// <summary>How far the foot on the ground is into its push, 0 to 1: the bike straight under the rider, who is up on their toes.</summary>
    public float Pushing => Math.Clamp(Stride / FullPush, 0f, 1f);
}

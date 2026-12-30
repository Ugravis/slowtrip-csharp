using System.Numerics;

namespace Slowtrip.Vehicles.Simulation;

/// <summary>
/// The feet of a rider: the one on the ground pushes a bicycle off, or trails behind a motorcycle until it rolls, and lands ahead to stop;
/// off the pedals, the cranks rest where the legs want them.
/// </summary>
public sealed partial class Vehicle
{
    private const float KickTime = 0.5f; // s of a push on the ground.
    private const float KickForce = 320f; // N at its strongest, on the flat...
    private const float HardestKick = 600f; // ...and at most, uphill.
    private const float LeastKick = 0.5f; // Share of it, however little is asked for.
    private const float KickFrom = 0.9f; // How much of the foot has to be down to push.
    private const float LongestKick = 0.45f; // m the foot stays behind on the ground.
    private const float TrailTime = 1f; // s, and...
    private const float LongestTrail = 0.35f; // ...m the foot of a motorcycle's rider does, before it goes up on its peg.
    private const float LandingAhead = 0.3f; // m ahead of the hips, at most, to stop: the foot is under them as the bike does.
    private const float DraggedAt = 0.1f; // m behind them: a foot goes no further back unless it pushes.
    private const float FootTime = 0.3f; // s to a stop when the foot goes out, all in one go however slowly the bike does...
    private const float FootOutAt = 0.3f; // ...m/s, or this slow...
    private const float FootBackAt = 1.2f; // ...and back up, rolling again this fast.
    private const float FastestWalk = 2.2f; // m/s backwards: faster, the feet stay up...
    private const float WalkAgain = 1.9f; // ...until it is this slow.
    private const float OffGround = 0.1f; // s in the air before a foot leaves the ground: a bump is no jump.
    private const float SlowingTime = 0.08f; // s over which braking is felt.
    private const float WalkRate = 5f; // 1/s: how fast the other foot comes down to walk.
    private const float WalkFrom = 0.2f; // m/s backwards.
    private const float FirstStep = 0.25f; // The left foot under the hips, the right one on its way.

    private const float ReadyAngle = MathF.PI * 0.25f; // Of the cranks, stopped: the right pedal up and ahead, to press on.
    private const float StopAngle = MathF.PI; // About to stop: the weight on the right pedal, down.
    private const float SplitAngle = (MathF.PI * 0.5f) + 0.5f; // Straight on: a foot ahead and lower, the other leg more bent.
    private const float StopFrom = 3f; // m/s
    private const float QuickCranks = 14f; // rad/s, riding...
    private const float SlowCranks = 7f; // ...and stopping.
    private const float TurnRate = 6f; // 1/s: how fast a knee or a foot goes out.
    private const float GazeRate = 5f; // 1/s: the eyes go first.
    private const float SteerFelt = 0.2f; // Share of the steering asked for that is a turn already, before the bike leans.
    private const float InsideFrom = 6f * (MathF.PI / 180f); // Lean from which the pedal inside the turn comes up...
    private const float InsideTo = 3f * (MathF.PI / 180f); // ...and to which it stays there.

    private const float StillCranks = 0.05f; // rad/s. Faster, they keep the bike awake.

    private float _kick; // s since the foot began to push; 0 before.
    private bool _kicking;
    private float _stride; // m from the hips back to the foot on the ground.
    private bool _footOut = true;
    private float _slowing; // m/s²
    private float _speedBefore;
    private float _walk;
    private float _walked;
    private int _inside; // Side of the turn, -1 left, 1 right, 0 straight on.

    /// <summary>The foot still on the ground as the bike moves off: pushing a bicycle, trailing on a motorcycle.</summary>
    public bool Kicking => _kicking;

    /// <summary>Lean to the right, radians, whatever the pitch.</summary>
    private float LeanAngle => MathF.Asin(Math.Clamp(-Vector3.Transform(Vector3.UnitX, Body.Rotation).Y, -1f, 1f));

    private bool Airborne => !_wheels[0].InContact && !_wheels[2].InContact;

    /// <summary>How much the bike leans on the foot, 0 to 1: up at once to move off, it would turn otherwise. In the air, there is nothing to lean on.</summary>
    private float LeaningOnFoot => Airborne ? 0f : FootDown * MathF.Max(1f - (_kick * FootRate), 0f) * (1f - _walk);

    /// <summary>One push each time the rider moves off from a foot. Before <see cref="FootDown"/> follows.</summary>
    private void UpdateKick(float throttle, float dt)
    {
        _kicking = false;
        if (throttle <= 0f || HandbrakeEngaged || _airborneFor > OffGround)
        {
            _kick = 0f;
            return;
        }

        if (_kick == 0f && (FootDown < KickFrom || MathF.Abs(ForwardSpeed) > FootFrom))
        {
            return; // Rolling already.
        }

        var (time, longest) = IsPedalled ? (KickTime, LongestKick) : (TrailTime, LongestTrail);
        _kick += dt;
        _kicking = _kick < time && _stride < longest;
        _kick = _kicking ? _kick : time; // Over until the next start.
    }

    /// <summary>The foot goes out in time for the stop, at its own pace, and stays down until the bike rolls again.</summary>
    private void UpdateFoot(float throttle, float dt)
    {
        var speed = MathF.Abs(ForwardSpeed);
        _slowing += (((_speedBefore - speed) / dt) - _slowing) * MathF.Min(dt / SlowingTime, 1f);
        _speedBefore = speed;
        var rolling = throttle > 0f && !HandbrakeEngaged;
        if (!Frozen) // Left on its stand, whatever happens to it.
        {
            // In a flip the bike goes backwards, or nowhere, without any ground to put a foot on.
            _footOut = _kicking || (!rolling && (_footOut
                ? _airborneFor <= OffGround && speed < (ForwardSpeed < 0f ? FastestWalk : FootBackAt)
                : !Airborne && (speed < FootOutAt || (speed < FootFrom && speed < _slowing * FootTime) || (Controls.Drive < 0f && ForwardSpeed is < 0f and > -WalkAgain))));
        }

        FootDown = Approach(FootDown, _footOut ? 1f : 0f, FootRate * dt);
    }

    /// <summary>The foot stays where it is on the ground while the bike moves over it. After <see cref="FootDown"/>.</summary>
    private void UpdateStride(float dt)
    {
        if (FootDown <= 0f || Frozen)
        {
            _stride = 0f;
        }
        else if (_kicking)
        {
            _stride = MathF.Max(_stride + (ForwardSpeed * dt), -LandingAhead);
        }
        else if (_kick == 0f && _footOut)
        {
            var speed = MathF.Max(ForwardSpeed, 0f);
            _stride = FootDown < 1f
                ? -MathF.Min(speed * speed / (2f * MathF.Max(_slowing, 1f)), LandingAhead) // On its way: as far ahead as the bike has yet to roll.
                : Math.Clamp(_stride + (speed * dt), -LandingAhead, MathF.Max(_stride, DraggedAt));
        }
    }

    /// <summary>Back on foot: one step, then the other, as long as the bike goes.</summary>
    private void UpdateWalk(float drive, float dt)
    {
        var walking = !Frozen && !HandbrakeEngaged && _footOut && FootDown >= 1f && (ForwardSpeed < -WalkFrom || (drive < 0f && ForwardSpeed < WalkFrom));
        _walk = Approach(_walk, walking ? 1f : 0f, WalkRate * dt);
        _walked = _walk > 0f ? (_walked > 0f ? _walked : FirstStep) + (MathF.Max(-ForwardSpeed, 0f) * dt / (2f * RiderPosture.StepLength)) : 0f;
        _walked -= _walked > 1f ? 1f : 0f;
    }

    private float NextGaze(float dt) => Approach(Posture.Gaze, Frozen || (!Airborne && ForwardSpeed < 1f) ? 0f : Math.Clamp(Controls.Steer, -1f, 1f), GazeRate * dt);

    /// <summary>Torque at the rear wheel of a bicycle that stands for the push of the foot, N·m.</summary>
    private float KickTorque()
    {
        if (!_kicking || Frozen)
        {
            return 0f;
        }

        var climb = MathF.Max(-Vector3.Transform(Vector3.UnitZ, Body.Rotation).Y, 0f);
        var push = KickForce * Math.Clamp(Controls.Drive, LeastKick, 1f) * MathF.Sin(MathF.PI * _kick / KickTime);
        return MathF.Min(push + (Mass * Gravity * climb), HardestKick) * _driveRadius;
    }

    /// <summary>Which side the turn is on: the rider knows as they steer, before the bike leans.</summary>
    private void UpdateInside(float lean)
    {
        _inside = MathF.Abs(Controls.Steer) > SteerFelt ? MathF.Sign(Controls.Steer) : MathF.Abs(lean) > InsideFrom ? MathF.Sign(lean) : MathF.Abs(lean) < InsideTo ? 0 : _inside;
    }

    /// <summary>Where the cranks rest off the pedals, radians.</summary>
    private float RestAngle()
    {
        var speed = MathF.Abs(ForwardSpeed);
        if (_kicking || (FootDown >= 1f && speed < FootOutAt) || _walk > 0f)
        {
            return ReadyAngle;
        }

        if (Hopping || Airborne)
        {
            return Nearest(MathF.PI * 0.5f); // Level, to stand on both.
        }

        if (speed < StopFrom)
        {
            return StopAngle;
        }

        return _inside != 0 ? (_inside > 0 ? 0f : MathF.PI) : Nearest(SplitAngle); // The pedal inside the turn up, clear of the ground.

        // Either foot ahead, whichever is closer to it.
        float Nearest(float angle) => MathF.Cos(angle - _pedals.Angle) >= 0f ? angle : angle + MathF.PI;
    }
}

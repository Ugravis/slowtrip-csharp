using System.Numerics;

namespace Slowtrip.Vehicles.Simulation;

/// <summary>
/// Drifting on demand: the fixed axles lose grip and a yaw torque holds the slide at the angle the
/// steering asks for, so it neither dies out nor turns into a spin.
/// </summary>
public sealed partial class Vehicle
{
    private const float DriftFrom = 4f; // m/s. No drift below it...
    private const float DriftFull = 7f; // ...a full one from here on.
    private const float DriftRise = 0.2f; // Seconds for the drift to set in...
    private const float DriftFall = 0.5f; // ...and for the grip to come back.
    private const float DriftGain = 3f; // 1/s, how fast the slide closes on its target angle.
    private const float DriftResponse = 0.1f; // Seconds for the yaw rate to follow.
    private const float DriftTorque = 0.6f; // Most yaw torque, as a share of what the tires' whole grip could do on half the wheelbase.

    private float _drift; // 0..1, how far the drift has set in.
    private float _slideRate; // rad/s
    private float _slide; // Angle from the heading to the travel, radians, positive to the right.

    /// <summary>How far a drift has set in, 0 to 1.</summary>
    public float DriftAmount => _drift;

    /// <summary>Angle from the heading to the travel, in radians, positive to the right. 0 when slow or backing up.</summary>
    public float SlideAngle => _slide;

    private void UpdateDrift(Vector3 velocity, Vector3 forward, Vector3 right, float dt)
    {
        var slide = _slide;
        _slide = ForwardSpeed > 1f ? MathF.Atan2(Vector3.Dot(velocity, right), ForwardSpeed) : 0f;
        _slideRate = ForwardSpeed > 1f ? (_slide - slide) / dt : 0f;
        var target = 0f;
        if (Controls.Drift && (!IsCycle || (Controls.Drive <= 0f && MathF.Abs(_steer) > SlideSteer)) && Definition.Handling.DriftAngle > 0f)
        {
            target = Math.Clamp((Vector3.Dot(velocity, forward) - DriftFrom) / (DriftFull - DriftFrom), 0f, 1f);
        }

        _drift = Approach(_drift, target, dt / (target > _drift ? DriftRise : DriftFall));
    }

    /// <summary>Yaw torque towards the slide angle asked for, limited by what the grounded tires could give.</summary>
    private void AssistDrift(Vector3 velocity, Vector3 up, int contacts)
    {
        if (IsMotorcycle)
        {
            HoldSlide(up, contacts);
            return;
        }

        var speedSquared = velocity.LengthSquared();
        if (_drift <= 0f || contacts == 0 || speedSquared < 1f)
        {
            return;
        }

        var force = Vector3.Zero;
        foreach (var f in _tireForce)
        {
            force += f;
        }

        // Yaw rates, positive to the left. Travel itself turns under the tires; the heading must turn as
        // fast to hold the slide, faster to open it. Steering right swings the tail out to the left.
        var mass = Mass;
        var travel = Vector3.Dot(Vector3.Cross(velocity, force), up) / (mass * speedSquared);
        var wanted = -_steer * Definition.Handling.DriftAngle * (MathF.PI / 180f);
        var rate = travel + (DriftGain * (wanted - _slide));
        var inertia = 1f / Vector3.Dot(up, Vector3.TransformNormal(up, Body.InverseInertia));
        var torque = inertia * (rate - Vector3.Dot(Body.AngularVelocity, up)) / DriftResponse;
        var limit = DriftTorque * Definition.Tire.Friction * mass * Gravity * Definition.Wheelbase * 0.5f * contacts / _wheels.Length;
        Body.AddTorque(up * (_drift * Math.Clamp(torque, -limit, limit)));
    }
}

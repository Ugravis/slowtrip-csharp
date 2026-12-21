using System.Numerics;
using Slowtrip.Render;

namespace Slowtrip.Input;

/// <summary>
/// First-person view from a vehicle's driver's seat. The head turns with the mouse inside the cab
/// (yaw and pitch limited to what a seated, belted driver can do) and the view follows the vehicle's
/// full orientation, roll included. Like the chase view, the head swings back to the road after
/// <see cref="ChaseCameraLogic.RecenterDelay"/> without looking around, while the vehicle moves.
/// Allocation-free.
/// </summary>
public sealed class CockpitCameraLogic
{
    /// <summary>Head turn either side, radians (160°: well over the shoulder, through the rear window).</summary>
    public const float MaxHeadYaw = 160f * MathF.PI / 180f;

    /// <summary>Head tilt down, radians (75°: the dashboard and pedals).</summary>
    public const float MaxHeadPitchDown = 75f * MathF.PI / 180f;

    /// <summary>Head tilt up, radians (65°).</summary>
    public const float MaxHeadPitchUp = 65f * MathF.PI / 180f;

    private float _idle;

    /// <summary>Head yaw relative to the vehicle, radians; positive turns left.</summary>
    public float HeadYaw { get; private set; }

    /// <summary>Head pitch relative to the vehicle, radians; positive looks up.</summary>
    public float HeadPitch { get; private set; }

    /// <summary>Looks straight ahead again.</summary>
    public void Reset()
    {
        HeadYaw = 0f;
        HeadPitch = 0f;
    }

    /// <summary>Turns the head by mouse motion, in pixels.</summary>
    public void Look(Vector2 delta)
    {
        HeadYaw = Math.Clamp(HeadYaw - (delta.X * FreeCameraLogic.LookSensitivity), -MaxHeadYaw, MaxHeadYaw);
        HeadPitch = Math.Clamp(HeadPitch - (delta.Y * FreeCameraLogic.LookSensitivity), -MaxHeadPitchDown, MaxHeadPitchUp);
        if (delta != Vector2.Zero)
        {
            _idle = 0f;
        }
    }

    /// <param name="eye">Driver's eye, world space.</param>
    /// <param name="vehicleRotation">Vehicle orientation; vehicle space looks along -Z with +Y up.</param>
    /// <param name="speed">Vehicle speed, m/s: the head only swings back while it moves.</param>
    public void Update(ref Camera camera, Vector3 eye, Quaternion vehicleRotation, float speed, float dt)
    {
        _idle += dt;
        if (_idle > ChaseCameraLogic.RecenterDelay && MathF.Abs(speed) > ChaseCameraLogic.RecenterMinSpeed)
        {
            var keep = MathF.Exp(-ChaseCameraLogic.RecenterRate * dt);
            HeadYaw *= keep;
            HeadPitch *= keep;
        }

        var (sy, cy) = MathF.SinCos(HeadYaw);
        var (sp, cp) = MathF.SinCos(HeadPitch);
        var forward = new Vector3(-sy * cp, sp, -cy * cp); // Same convention as Camera.Forward.
        var up = new Vector3(sy * sp, cp, cy * sp); // Perpendicular to forward, no roll in the cab.
        camera.Position = eye;
        camera.LookAlong(Vector3.Transform(forward, vehicleRotation), Vector3.Transform(up, vehicleRotation));
    }
}

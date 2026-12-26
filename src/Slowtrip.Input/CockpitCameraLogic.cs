using System.Numerics;
using Slowtrip.Render;

namespace Slowtrip.Input;

/// <summary>
/// First-person view from a vehicle's driver's seat. The head turns with the mouse inside the cab
/// (yaw and pitch limited to what a seated, belted driver can do) and the view follows the vehicle's
/// full orientation, roll included. The eyes swing about the neck, and the driver leans to see farther: out of
/// the window on the left, over the right shoulder, towards the steering wheel when looking down. Like the chase view, the head swings back to the road after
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

    /// <summary>How far out of the window the eyes go when looking back on the left, m.</summary>
    public const float WindowOverhang = 0.2f;

    /// <summary>Near plane, m: the driver's own body is close.</summary>
    public const float NearPlane = 0.04f;

    private const float NeckPitchShare = 0.5f; // Looking down, the neck bends this much and the eyes do the rest: they stay clear of the chest.

    private const float LeftLeanStart = 1.4f; // Head yaw either side where the lean starts and is complete, radians.
    private const float LeftLeanEnd = 2.5f;
    private const float RightLeanStart = 1.2f;
    private const float RightLeanEnd = 2.7f;
    private const float TiltUntil = 0.5f; // Head yaw from which HeadMount.Tilt fades...
    private const float TiltGone = 1.5f; // ...and is gone.
    private const float DownLeanStart = 0.35f; // Head pitch, downwards.
    private const float DownLeanEnd = 1.1f;

    // Leans complete, in vehicle space: X right, Y up, -Z forward. The left one's X comes from the window.
    private static readonly Vector3 LeftLean = new(0f, -0.04f, -0.08f);
    private static readonly Vector3 RightLean = new(0.26f, 0.03f, 0.05f);
    private static readonly Vector3 DownLean = new(0f, -0.03f, -0.07f);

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

    /// <summary>The eyes in vehicle space, for the way the head is turned.</summary>
    public Vector3 EyePosition(in HeadMount head)
    {
        // Pitch about the head's own X axis, then yaw.
        var turn = Matrix4x4.CreateRotationX(HeadPitch < 0f ? HeadPitch * NeckPitchShare : HeadPitch) * Matrix4x4.CreateRotationY(HeadYaw);
        var eye = head.Neck + Vector3.Transform(head.Eye - head.Neck, turn);
        var left = SmoothStep(LeftLeanStart, LeftLeanEnd, HeadYaw);
        var right = SmoothStep(RightLeanStart, RightLeanEnd, -HeadYaw);
        var down = SmoothStep(DownLeanStart, DownLeanEnd, -HeadPitch) * (1f - left - right); // The wheel is ahead: not while looking back.
        eye.X = float.Lerp(eye.X, head.WindowX - WindowOverhang, left);
        return eye + (LeftLean * left) + (RightLean * right) + (DownLean * down);
    }

    /// <param name="head">The driver's head in the vehicle.</param>
    /// <param name="vehiclePosition">Origin of vehicle space, world space.</param>
    /// <param name="vehicleRotation">Vehicle orientation; vehicle space looks along -Z with +Y up.</param>
    /// <param name="speed">Vehicle speed, m/s: the head only swings back while it moves.</param>
    public void Update(ref Camera camera, in HeadMount head, Vector3 vehiclePosition, Quaternion vehicleRotation, float speed, float dt)
    {
        _idle += dt;
        if (_idle > ChaseCameraLogic.RecenterDelay && MathF.Abs(speed) > ChaseCameraLogic.RecenterMinSpeed)
        {
            var keep = MathF.Exp(-ChaseCameraLogic.RecenterRate * dt);
            HeadYaw *= keep;
            HeadPitch *= keep;
        }

        var (sy, cy) = MathF.SinCos(HeadYaw);
        var ahead = 1f - SmoothStep(TiltUntil, TiltGone, MathF.Abs(HeadYaw));
        var (sp, cp) = MathF.SinCos(MathF.Max(HeadPitch + (head.Tilt * ahead), -MaxHeadPitchDown));
        var forward = new Vector3(-sy * cp, sp, -cy * cp); // Same convention as Camera.Forward.
        var up = new Vector3(sy * sp, cp, cy * sp); // Perpendicular to forward, no roll in the cab.
        camera.Near = NearPlane;
        camera.Position = vehiclePosition + Vector3.Transform(EyePosition(head), vehicleRotation);
        camera.LookAlong(Vector3.Transform(forward, vehicleRotation), Vector3.Transform(up, vehicleRotation));
    }

    /// <summary>0 up to <paramref name="start"/>, 1 from <paramref name="end"/> on, eased in between.</summary>
    private static float SmoothStep(float start, float end, float value)
    {
        var t = Math.Clamp((value - start) / (end - start), 0f, 1f);
        return t * t * (3f - (2f * t));
    }
}

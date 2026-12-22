using System.Numerics;
using Slowtrip.Render;

namespace Slowtrip.Input;

/// <summary>
/// Platform-free third-person camera behind a vehicle. Follows the vehicle's heading with some lag;
/// mouse motion orbits around it, and while the vehicle moves the view swings back behind once the
/// mouse rests. The wheel zooms. Kept above the ground. Allocation-free.
/// </summary>
public sealed class ChaseCameraLogic
{
    public const float LookSensitivity = FreeCameraLogic.LookSensitivity;
    public const float MinDistance = 4f;
    public const float MaxDistance = 30f;
    public const float DefaultDistance = 9f;
    public const float DefaultPitch = -0.22f;
    public const float MinPitch = -1.3f;
    public const float MaxPitch = 0.5f;
    public const float TargetHeight = 1.4f; // Look-at point above the vehicle origin.
    public const float GroundClearance = 0.5f;
    public const float HeadingFollowRate = 3f; // 1/s
    public const float RecenterDelay = 2f; // Seconds without orbiting before the view swings back.
    public const float RecenterRate = 1.5f; // 1/s
    public const float RecenterMinSpeed = 1f; // m/s: a parked vehicle keeps the orbit where it was left.
    public const float WheelZoomFactor = 1.15f;

    private float _heading = float.NaN; // Smoothed vehicle yaw.
    private float _orbitYaw;
    private float _idle;

    public float Distance { get; set; } = DefaultDistance;

    /// <summary>Added to <see cref="Distance"/> for vehicles longer than a pickup, m: the zoom is kept from one to the next.</summary>
    public float Setback { get; set; }

    public float Pitch { get; set; } = DefaultPitch;

    /// <summary>Terrain height at a world XZ position; null for no ground clamp.</summary>
    public Func<float, float, float>? GroundHeight { get; set; }

    /// <summary>Mouse motion while orbiting, in pixels.</summary>
    public void Orbit(Vector2 delta)
    {
        _orbitYaw = WrapAngle(_orbitYaw - (delta.X * LookSensitivity)); // Recentring takes the short way back.
        Pitch = Math.Clamp(Pitch - (delta.Y * LookSensitivity), MinPitch, MaxPitch);
        _idle = 0f;
    }

    /// <summary>Wheel notches: positive zooms in.</summary>
    public void Zoom(float notches) =>
        Distance = Math.Clamp(Distance / MathF.Pow(WheelZoomFactor, notches), MinDistance, MaxDistance);

    /// <summary>Snaps behind the vehicle on the next update (e.g. after switching vehicle).</summary>
    public void Reset()
    {
        _heading = float.NaN;
        _orbitYaw = 0f;
        Pitch = DefaultPitch;
    }

    /// <param name="target">Vehicle origin, world space.</param>
    /// <param name="forward">Vehicle heading, world space.</param>
    /// <param name="speed">Vehicle speed, m/s: the view only swings back behind while it moves.</param>
    public void Update(ref Camera camera, Vector3 target, Vector3 forward, float speed, float dt)
    {
        var flat = new Vector2(forward.X, forward.Z);
        if (flat.LengthSquared() > 1e-4f)
        {
            var heading = MathF.Atan2(-flat.X, -flat.Y); // Camera yaw looking along the heading.
            _heading = float.IsNaN(_heading) ? heading : _heading + (WrapAngle(heading - _heading) * (1f - MathF.Exp(-HeadingFollowRate * dt)));
        }

        _heading = float.IsNaN(_heading) ? 0f : WrapAngle(_heading);
        _idle += dt;
        if (_idle > RecenterDelay && MathF.Abs(speed) > RecenterMinSpeed)
        {
            _orbitYaw *= MathF.Exp(-RecenterRate * dt);
        }

        var focus = target + new Vector3(0f, TargetHeight, 0f);
        var look = Camera.Create(focus, _heading + _orbitYaw, Pitch);
        var position = focus - (look.Forward * (Distance + Setback));
        if (GroundHeight is { } ground)
        {
            position.Y = MathF.Max(position.Y, ground(position.X, position.Z) + GroundClearance);
        }

        // Look at the focus from wherever the clamp left the camera.
        var toFocus = Vector3.Normalize(focus - position);
        camera.Position = position;
        camera.Yaw = MathF.Atan2(-toFocus.X, -toFocus.Z);
        camera.Pitch = MathF.Asin(Math.Clamp(toFocus.Y, -1f, 1f));
    }

    private static float WrapAngle(float a) => a - (MathF.Tau * MathF.Round(a / MathF.Tau));
}

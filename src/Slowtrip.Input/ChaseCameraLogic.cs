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
    public const float BodyClearance = 0.6f; // Around the bodies to stay out of.
    public const float LiftRate = 6f; // 1/s

    private float _heading = float.NaN; // Smoothed vehicle yaw.
    private float _orbitYaw;
    private float _idle;
    private readonly Body[] _bodies = new Body[2];
    private int _bodyCount;
    private float _lift; // Over a body, m.

    public float Distance { get; set; } = DefaultDistance;

    /// <summary>Added to <see cref="Distance"/> for vehicles longer than a pickup, m: the zoom is kept from one to the next.</summary>
    public float Setback { get; set; }

    /// <summary>Part of <see cref="Setback"/> that zooming in cannot take back, m: the length of what it looks at itself.</summary>
    public float LeastSetback { get; set; }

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
        Distance = Math.Clamp((Distance + Setback) / MathF.Pow(WheelZoomFactor, notches), MinDistance + LeastSetback, MaxDistance + Setback) - Setback;

    /// <summary>A body the view must stay out of this frame, in the same order each frame; forgotten after <see cref="Update"/>.</summary>
    /// <param name="center">World space.</param>
    /// <param name="over">Passes over it rather than behind it: it may be long.</param>
    public void Avoid(Vector3 center, Quaternion rotation, Vector3 halfExtents, bool over)
    {
        if (_bodyCount < _bodies.Length)
        {
            _bodies[_bodyCount++] = new Body(center, rotation, halfExtents + new Vector3(BodyClearance), over);
        }
    }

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
        var distance = MathF.Max(Distance + Setback, MinDistance + LeastSetback);
        foreach (ref readonly var body in _bodies.AsSpan(0, _bodyCount))
        {
            distance = body.Over ? distance : body.Beyond(focus, -look.Forward, distance);
        }

        var position = focus - (look.Forward * distance);
        var lift = 0f;
        foreach (ref readonly var body in _bodies.AsSpan(0, _bodyCount))
        {
            lift = body.Over ? MathF.Max(lift, body.Above(position)) : lift;
        }

        _bodyCount = 0;
        _lift = float.Lerp(lift, _lift, MathF.Exp(-LiftRate * dt)); // It comes in by the sides too.
        position.Y += _lift;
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

    private readonly record struct Body(Vector3 Center, Quaternion Rotation, Vector3 Half, bool Over)
    {
        /// <summary><paramref name="distance"/>, or where a ray leaves the body if that is inside.</summary>
        public float Beyond(Vector3 from, Vector3 direction, float distance)
        {
            var back = Quaternion.Conjugate(Rotation);
            var origin = Vector3.Transform(from - Center, back);
            var along = Vector3.Transform(direction, back);
            var enter = float.NegativeInfinity;
            var leave = float.PositiveInfinity;
            for (var i = 0; i < 3; i++)
            {
                if (MathF.Abs(along[i]) < 1e-6f)
                {
                    if (MathF.Abs(origin[i]) > Half[i])
                    {
                        return distance;
                    }

                    continue;
                }

                var middle = -origin[i] / along[i];
                var half = MathF.Abs(Half[i] / along[i]);
                enter = MathF.Max(enter, middle - half);
                leave = MathF.Min(leave, middle + half);
            }

            return enter < distance && distance < leave ? leave : distance;
        }

        /// <summary>How far up a point has to go to be over the body; 0 when it is not in it.</summary>
        public float Above(Vector3 point)
        {
            var at = Vector3.Transform(point - Center, Quaternion.Conjugate(Rotation));
            return MathF.Abs(at.X) < Half.X && MathF.Abs(at.Z) < Half.Z && MathF.Abs(at.Y) < Half.Y ? Half.Y - at.Y : 0f;
        }
    }

    private static float WrapAngle(float a) => a - (MathF.Tau * MathF.Round(a / MathF.Tau));
}

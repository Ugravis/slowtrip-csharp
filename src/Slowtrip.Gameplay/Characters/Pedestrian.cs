using System.Numerics;
using Slowtrip.Gameplay.Geometry;

namespace Slowtrip.Gameplay.Characters;

/// <summary>
/// Movement wanted for the next steps. <see cref="Move"/>: X right, Y forward, length up to 1.
/// <see cref="Jump"/> held jumps again on every landing.
/// </summary>
public readonly record struct PedestrianInput(Vector2 Move, float Yaw, bool Run, bool Crouch, bool Jump = false);

/// <summary>
/// A person on foot, kinematic: walks, runs, crouches and jumps over a height field, and is pushed
/// out of obstacle boxes (vehicles) as a vertical capsule against their full oriented box, tilt
/// included, standing on any face flat enough (a roof, a tipped-over side). Fixed-step simulation with poses kept
/// for interpolation, like the vehicles. Allocation-free.
/// </summary>
public sealed class Pedestrian
{
    private const float VerticalEpsilon = 0.01f;
    private const float OnTop = 0.9f; // Cosine: a contact on the top face of stairs, not on their edges.
    private const float SteepestStairs = 0.35f; // Upright share of their normal.

    private Vector3 _previousPosition;
    private float _previousHeight;
    private bool _jumpRequested;
    private Vector3 _carried;

    public Pedestrian(PedestrianSettings settings)
    {
        Settings = settings;
        Height = settings.Height;
        _previousHeight = Height;
    }

    public PedestrianSettings Settings { get; }

    /// <summary>Ground point between the feet.</summary>
    public Vector3 Position { get; private set; }

    public Vector3 Velocity { get; private set; }

    public bool Grounded { get; private set; }

    /// <summary>Current height: <see cref="PedestrianSettings.Height"/> standing, less while crouched.</summary>
    public float Height { get; private set; }

    /// <summary>Movement used by the next steps; set every frame.</summary>
    public PedestrianInput Input { get; set; }

    public float EyeHeight => Height - Settings.EyeBelowTop;

    /// <summary>Their flashlight is in hand, switched on. Kept while they drive, when it lights nothing.</summary>
    public bool FlashlightOn { get; set; }

    /// <summary>No height to stand up where they are: crouched whatever the <see cref="Input"/>.</summary>
    public bool KeepLow { get; set; }

    /// <summary>World XZ rectangle they cannot leave, corner to corner; null for none.</summary>
    public (Vector2 Min, Vector2 Max)? Area { get; set; }

    /// <summary>Puts the feet at <paramref name="feet"/>, at rest and standing, or <see cref="KeepLow"/>; falls from there if in the air.</summary>
    public void Place(Vector3 feet, bool low = false)
    {
        KeepLow = low;
        Position = _previousPosition = KeepIn(feet);
        Velocity = Vector3.Zero;
        Height = _previousHeight = low ? Settings.CrouchHeight : Settings.Height;
        Grounded = false;
        _jumpRequested = false;
        _carried = Vector3.Zero;
    }

    /// <summary>What they stand in moved by <paramref name="displacement"/>: the next step takes them along.</summary>
    public void Carry(Vector3 displacement) => _carried += displacement;

    /// <summary>Jumps on the next step, if standing on something then.</summary>
    public void RequestJump() => _jumpRequested = true;

    /// <summary>Eye position between the last two steps; <paramref name="alpha"/> in [0, 1].</summary>
    public Vector3 InterpolatedEye(float alpha)
    {
        var feet = Vector3.Lerp(_previousPosition, Position, alpha);
        var height = float.Lerp(_previousHeight, Height, alpha);
        return feet + new Vector3(0f, height - Settings.EyeBelowTop, 0f);
    }

    /// <summary>One fixed step.</summary>
    /// <param name="groundHeight">Terrain height at a world XZ position.</param>
    /// <param name="obstacles">Boxes the body cannot walk through.</param>
    public void Step(float dt, Func<float, float, float> groundHeight, ReadOnlySpan<OrientedBox> obstacles)
    {
        var s = Settings;
        _previousPosition = Position;
        _previousHeight = Height;
        Position += _carried;
        _carried = Vector3.Zero;
        var input = Input;
        input = input with { Crouch = input.Crouch || KeepLow };

        Height = MoveTowards(Height, input.Crouch ? s.CrouchHeight : s.Height, s.CrouchRate * dt);

        // Horizontal: accelerate towards the wanted velocity.
        var move = input.Move;
        if (move.LengthSquared() > 1f)
        {
            move = Vector2.Normalize(move);
        }

        var (sin, cos) = MathF.SinCos(input.Yaw);
        var forward = new Vector2(-sin, -cos); // XZ; yaw 0 faces -Z, like the camera.
        var right = new Vector2(cos, -sin);
        var speed = input.Crouch ? s.CrouchSpeed : input.Run ? s.RunSpeed : s.WalkSpeed;
        var wanted = ((right * move.X) + (forward * move.Y)) * speed;
        var velocity = Velocity;
        // No inertia: keys set the velocity at once, on the ground and in the air. Only releasing
        // them leaves a short glide, not a dead stop.
        var horizontal = wanted;
        if (wanted == Vector2.Zero)
        {
            horizontal = new Vector2(velocity.X, velocity.Z) * MathF.Exp(-s.StopDamping * dt);
            if (horizontal.LengthSquared() < s.StopSpeed * s.StopSpeed)
            {
                horizontal = Vector2.Zero;
            }
        }
        var vertical = velocity.Y;

        var wasGrounded = Grounded;
        if ((_jumpRequested || input.Jump) && Grounded && !input.Crouch)
        {
            vertical = MathF.Sqrt(2f * s.Gravity * s.JumpHeight);
            wasGrounded = false;
        }
        else
        {
            // Always: standing, it presses the feet onto what holds them, which puts them back.
            vertical = MathF.Max(vertical - (s.Gravity * dt), -s.MaxFallSpeed);
        }

        _jumpRequested = false;

        // Terrain too steep, or a ledge too high to step on: no headway this step.
        var position = Position;
        var start = new Vector2(position.X, position.Z);
        var next = start + (horizontal * dt);
        if (wasGrounded && groundHeight(next.X, next.Y) - position.Y > s.StepHeight + (MathF.Tan(s.MaxSlope) * (horizontal.Length() * dt)))
        {
            next = start;
            horizontal = Vector2.Zero;
        }

        var feet = new Vector3(next.X, position.Y + (vertical * dt), next.Y);
        var velocity3 = new Vector3(horizontal.X, vertical, horizontal.Y);
        var grounded = PushOut(ref feet, ref velocity3, obstacles);

        feet = KeepIn(feet);

        // Terrain last: it always wins. Feet stay glued to it walking downhill.
        var terrain = groundHeight(feet.X, feet.Z);
        var snaps = wasGrounded && !grounded && velocity3.Y <= 0f && feet.Y - terrain <= s.StepHeight;
        if (feet.Y <= terrain + VerticalEpsilon || snaps)
        {
            feet.Y = terrain;
            velocity3.Y = 0f;
            grounded = true;
        }

        Grounded = grounded;
        Position = feet;
        Velocity = velocity3;
    }

    /// <summary>The nearest point of <see cref="Area"/>, at the same height.</summary>
    public Vector3 KeepIn(Vector3 feet) => Area is not { } area ? feet
        : new Vector3(Math.Clamp(feet.X, area.Min.X, area.Max.X), feet.Y, Math.Clamp(feet.Z, area.Min.Y, area.Max.Y));

    /// <summary>
    /// Moves the body (a vertical capsule) out of every box it overlaps, and removes the velocity into
    /// them. Two passes, for corners between boxes. Returns true when a face pushed it up, flat enough
    /// to stand on (<see cref="PedestrianSettings.MaxSlope"/>).
    /// </summary>
    private bool PushOut(ref Vector3 feet, ref Vector3 velocity, ReadOnlySpan<OrientedBox> obstacles)
    {
        var radius = Settings.Radius;
        var segment = MathF.Max(Height - (2f * radius), 0f);
        var minUp = MathF.Cos(Settings.MaxSlope);
        var supported = false;
        for (var pass = 0; pass < 2; pass++)
        {
            foreach (var box in obstacles)
            {
                var bottom = feet + new Vector3(0f, radius, 0f);
                var top = bottom + new Vector3(0f, segment, 0f);
                var reach = box.HalfExtents.Length() + (segment * 0.5f) + radius;
                if (Vector3.DistanceSquared(box.Center, (bottom + top) * 0.5f) > reach * reach)
                {
                    continue;
                }

                if (!Contact(box, bottom, top, radius, out var normal, out var depth))
                {
                    continue;
                }

                var into = Vector3.Dot(velocity, normal);
                if (normal.Y >= (box.Stairs && Vector3.Dot(normal, box.Axis(1)) > OnTop ? SteepestStairs : minUp))
                {
                    // Something to stand on: it holds them up, and never makes them slide.
                    feet.Y += depth / normal.Y;
                    velocity.Y = into < 0f ? MathF.Min(velocity.Y - (into / normal.Y), 0f) : velocity.Y;
                    supported = true;
                    continue;
                }

                feet += normal * depth;
                if (into < 0f)
                {
                    velocity -= normal * into;
                }
            }
        }

        return supported;
    }

    /// <summary>
    /// Overlap of a capsule (segment <paramref name="a"/>-<paramref name="b"/>, <paramref name="radius"/>)
    /// with a box: the direction and distance that separate them. Closest points by alternating
    /// projection (converges in a few rounds for a box); when the segment itself enters the box, out
    /// through the box face needing the shortest move.
    /// </summary>
    private static bool Contact(in OrientedBox box, Vector3 a, Vector3 b, float radius, out Vector3 normal, out float depth)
    {
        var onSegment = ClosestOnSegment(a, b, box.Center);
        var onBox = box.ClosestPoint(onSegment);
        for (var i = 0; i < 4; i++)
        {
            onSegment = ClosestOnSegment(a, b, onBox);
            onBox = box.ClosestPoint(onSegment);
        }

        var gap = onSegment - onBox;
        var distanceSquared = gap.LengthSquared();
        if (distanceSquared >= radius * radius)
        {
            normal = default;
            depth = 0f;
            return false;
        }

        if (distanceSquared > 1e-10f)
        {
            var distance = MathF.Sqrt(distanceSquared);
            normal = gap / distance;
            depth = radius - distance;
            return true;
        }

        // Segment inside: separate along the box axis with the least travel.
        var la = box.ToLocal(a);
        var lb = box.ToLocal(b);
        depth = float.MaxValue;
        normal = Vector3.UnitY;
        for (var axis = 0; axis < 3; axis++)
        {
            var half = box.HalfExtents[axis];
            var low = MathF.Min(la[axis], lb[axis]) - radius;
            var high = MathF.Max(la[axis], lb[axis]) + radius;
            var direction = box.Axis(axis);
            if (half - low < depth)
            {
                depth = half - low;
                normal = direction;
            }

            if (high + half < depth)
            {
                depth = high + half;
                normal = -direction;
            }
        }

        return true;
    }

    private static Vector3 ClosestOnSegment(Vector3 a, Vector3 b, Vector3 point)
    {
        var ab = b - a;
        var lengthSquared = ab.LengthSquared();
        return lengthSquared < 1e-12f ? a : a + (ab * Math.Clamp(Vector3.Dot(point - a, ab) / lengthSquared, 0f, 1f));
    }

    private static float MoveTowards(float value, float target, float maxDelta) =>
        MathF.Abs(target - value) <= maxDelta ? target : value + (MathF.Sign(target - value) * maxDelta);

    private static Vector2 MoveTowards(Vector2 value, Vector2 target, float maxDelta)
    {
        var delta = target - value;
        var length = delta.Length();
        return length <= maxDelta || length < 1e-6f ? target : value + (delta * (maxDelta / length));
    }
}

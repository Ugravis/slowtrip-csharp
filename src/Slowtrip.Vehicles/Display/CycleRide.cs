using System.Numerics;
using Slowtrip.Vehicles.Definitions;

namespace Slowtrip.Vehicles.Display;

/// <summary>
/// A bicycle that rides a <see cref="CycleTrack"/> by itself, for show. Its wheels come rolling alone and the rest finds its place on them; it takes the
/// turns, the rollers and the loop, does a trick over the jump, a wheelie, then comes apart and leaves its wheels rolling on. All of it follows from
/// the time alone: any moment can be gone to at once. Allocates only when created.
/// </summary>
public sealed class CycleRide
{
    /// <summary>It is whole from this place on.</summary>
    public const float Whole = 15f;

    private const float Cruise = 6.8f; // m/s.
    private const float TableStep = 0.25f; // m.
    private const float TrickFrom = 0.06f; // Shares of the flight.
    private const float TrickTo = 0.92f;
    private const float WheelieAngle = 0.62f; // rad.
    private const float RockAngle = 0.13f; // rad, from side to side in the last sprint.
    private const float SteerShown = 1.8f; // Times what the turn asks for: it would hardly show.

    private readonly float[] _times = new float[(int)(CycleTrack.Length / TableStep) + 1]; // s at each step of the track.
    private readonly float _wheelbase;
    private readonly float _radius;
    private readonly Vector3 _rearHub;
    private readonly Vector3 _head; // A point of the steering axis...
    private readonly Vector3 _headAxis; // ...and its way, up.
    private readonly float _landed;
    private readonly bool _flips;

    /// <param name="blueprint">Of a cycle.</param>
    public CycleRide(VehicleBlueprint blueprint)
    {
        var d = blueprint.Definition;
        var frame = d.Cycle!.Frame;
        Body = new RideBody(blueprint);
        _flips = frame.SuspensionFork; // A mountain bike goes over backwards and whips its tail; a road bike turns round flat.
        Track = _flips ? new CycleTrack(17f, 34f) : new CycleTrack(10f, 28f);
        _radius = d.Axles[0].Wheel.Radius;
        _rearHub = blueprint.Wheels[2].Center;
        _wheelbase = _rearHub.Z - blueprint.Wheels[0].Center.Z;
        _head = frame.HeadBottom.Position;
        _headAxis = Vector3.Normalize(frame.HeadTop.Position - _head);
        for (var i = 1; i < _times.Length; i++)
        {
            _times[i] = _times[i - 1] + (TableStep / Speed((i - 0.5f) * TableStep));
        }

        Duration = _times[^1];
        _landed = TimeAt(CycleTrack.Landing);
        Seek(0f);
    }

    public CycleTrack Track { get; }

    public RideBody Body { get; }

    /// <summary>What it rides on, without its tricks: vehicle space to that of the track.</summary>
    public Matrix4x4 Carriage { get; private set; }

    /// <summary>s, up to <see cref="Duration"/>.</summary>
    public float Time { get; private set; }

    public float Duration { get; }

    /// <summary>Along the track, m.</summary>
    public float Place { get; private set; }

    /// <summary>Through the jump, 0 before to 1 after.</summary>
    public float Flight => Math.Clamp((Place - CycleTrack.Lip) / (CycleTrack.Landing - CycleTrack.Lip), 0f, 1f);

    /// <summary>s; negative before it.</summary>
    public float SinceLanding => Time - _landed;

    /// <summary>Goes to a moment, s; clamped to the ride.</summary>
    public void Seek(float time)
    {
        Time = Math.Clamp(time, 0f, Duration);
        var found = Array.BinarySearch(_times, Time);
        var i = Math.Clamp(found >= 0 ? found : ~found - 1, 0, _times.Length - 2);
        Place = (i + ((Time - _times[i]) / (_times[i + 1] - _times[i]))) * TableStep;
        Arrange();
    }

    /// <summary>When it gets to a place, s.</summary>
    public float TimeAt(float place)
    {
        var at = Math.Clamp(place / TableStep, 0f, _times.Length - 1.001f);
        return float.Lerp(_times[(int)at], _times[(int)at + 1], at - (int)at);
    }

    /// <summary>m/s: slow to the eye over the top of the loop, in the air and as it comes apart.</summary>
    private static float Speed(float place)
    {
        return Cruise * Dip(3f, 14f, 0.45f) * Dip(CycleTrack.Loop - 1f, 9f, 1.35f) * Dip((CycleTrack.Loop + CycleTrack.LoopEnd) * 0.5f, 9f, 0.4f)
            * Dip((CycleTrack.Lip + CycleTrack.Landing) * 0.5f, 6f, 0.2f) * Dip(CycleTrack.Finale, 6f, 1.2f) * Dip(CycleTrack.Length, 10f, 0.4f);

        float Dip(float middle, float reach, float factor) => 1f + ((factor - 1f) * CycleTrack.Ease(2f * (1f - (MathF.Abs(place - middle) / reach))));
    }

    private void Arrange()
    {
        Carriage = OnTrack(Place - (_wheelbase * 0.5f));
        var trick = CycleTrack.Ease((Flight - TrickFrom) / (TrickTo - TrickFrom)) * MathF.Tau;
        var turning = trick > 0f && trick < MathF.Tau;
        var wheelie = Bell(CycleTrack.Wheelie, CycleTrack.Finale - 0.5f) * WheelieAngle;
        var sprint = Bell(CycleTrack.Finale - 1f, CycleTrack.Finale + 5f);
        Body.WheelAngle = Place / _radius;
        var body = Matrix4x4.CreateRotationZ(MathF.Sin(Place * 1.9f) * RockAngle * sprint) * Matrix4x4.CreateRotationX(wheelie, _rearHub);
        if (turning)
        {
            var center = Body.Blueprint.Definition.Chassis.CenterOfMass with { Y = _head.Y * 0.75f };
            body *= _flips ? Matrix4x4.CreateRotationX(trick, center) : Matrix4x4.CreateRotationY(trick, center);
        }

        body *= Carriage;
        var steer = -MathF.Atan(CycleTrack.Curvature(Place + (_wheelbase * 0.5f)) * _wheelbase) * SteerShown;
        steer += MathF.Sin(Place * 2.6f) * 0.12f * wheelie / WheelieAngle;
        var whip = 0f;
        if (turning && _flips)
        {
            whip = -CycleTrack.Ease((Flight - 0.2f) / 0.6f) * MathF.Tau;
        }
        else if (turning)
        {
            steer += MathF.Sin(trick) * 0.8f;
        }

        var front = AboutHead(steer);
        var rear = AboutHead(whip);
        Body.Set(body);
        var parts = Body.Blueprint.Parts;
        for (var i = 0; i < parts.Length; i++)
        {
            ref readonly var part = ref parts[i];
            var turns = part.Kind is BlueprintPartKind.Fork or BlueprintPartKind.Handlebar or BlueprintPartKind.Headlamps
                || (part.Kind is BlueprintPartKind.Wheel or BlueprintPartKind.Tire && part.Index == 0);
            Body.Place(i, Arrive(part) * Leave(part, i) * (turns ? front : rear) * body);
        }

        float Bell(float from, float to) => CycleTrack.Ease((Place - from) / 2.5f) * CycleTrack.Ease((to - Place) / 2.5f);
    }

    private Matrix4x4 AboutHead(float angle) =>
        Matrix4x4.CreateTranslation(-_head) * Matrix4x4.CreateFromAxisAngle(_headAxis, angle) * Matrix4x4.CreateTranslation(_head);

    /// <summary>Both wheels touching the track, however it bends: the front one is looked for a wheelbase away from the rear one.</summary>
    private Matrix4x4 OnTrack(float rearAt)
    {
        var frame = Track.At(rearAt);
        var rear = frame.Position + (frame.Up * _radius);
        var frontAt = rearAt + _wheelbase;
        var (front, up) = (rear, frame.Up);
        for (var i = 0; i < 6; i++)
        {
            var ahead = Track.At(frontAt);
            (front, up) = (ahead.Position + (ahead.Up * _radius), ahead.Up);
            frontAt += _wheelbase - Vector3.Distance(front, rear);
        }

        var forward = Vector3.Normalize(front - rear);
        up += frame.Up;
        up = Vector3.Normalize(up - (forward * Vector3.Dot(up, forward)));
        var right = Vector3.Cross(forward, up);
        var turned = new Matrix4x4(right.X, right.Y, right.Z, 0f, up.X, up.Y, up.Z, 0f, -forward.X, -forward.Y, -forward.Z, 0f, 0f, 0f, 0f, 1f);
        return turned * Matrix4x4.CreateTranslation(rear - Vector3.TransformNormal(_rearHub, turned));
    }

    /// <summary>On its way to its place: the wheels roll in, the frame drops between them, the bar screws itself in, the rest follows.</summary>
    private Matrix4x4 Arrive(in BlueprintPart part)
    {
        if (Place >= Whole)
        {
            return Matrix4x4.Identity;
        }

        switch (part.Kind)
        {
            case BlueprintPartKind.Wheel or BlueprintPartKind.Tire:
                var away = Left(0f, 7.5f);
                var along = part.Index == 0 ? -3.5f * away : 6f * away;
                var rolled = Spun(part.Center, Vector3.UnitX, along / _radius); // As far as it has yet to roll.
                var hop = part.Index == 0 ? MathF.Abs(MathF.Sin(away * MathF.PI * 3f)) * away * 0.9f : 0f;
                var aside = part.Kind == BlueprintPartKind.Tire ? 0f : Left(1f, 8.5f) * (part.Index == 0 ? -1.4f : 1.4f); // The rims slide into the tires.
                return rolled * Matrix4x4.CreateTranslation(aside, hop, along);
            case BlueprintPartKind.Frame:
                return Spun(part.Center, Vector3.UnitZ, Left(4f, 9f) * MathF.Tau) * Matrix4x4.CreateTranslation(0f, Left(4f, 9f) * 3.5f, 0f);
            case BlueprintPartKind.Fork:
                return Spun(part.Center, Vector3.UnitX, Left(5f, 10f) * -4f) * Matrix4x4.CreateTranslation(0f, Left(5f, 10f) * 2.4f, Left(5f, 10f) * -3f);
            case BlueprintPartKind.Handlebar:
                return AboutHead(Left(6.5f, 12.5f) * 14f) * Matrix4x4.CreateTranslation(_headAxis * (Left(6.5f, 12.5f) * 2.6f));
            case BlueprintPartKind.Seat:
                return Matrix4x4.CreateTranslation(0f, MathF.Abs(MathF.Cos(Left(7.5f, 12f) * 9f)) * Left(7.5f, 12f) * 3f, 0f);
            case BlueprintPartKind.Cranks:
                return Spun(part.Center, Vector3.UnitX, Left(8f, 13f) * 12f) * Matrix4x4.CreateTranslation(Left(8f, 13f) * 3f, 0f, 0f);
            case BlueprintPartKind.Chain:
                return Spun(part.Center, Vector3.UnitY, Left(9f, 14f) * 5f) * Matrix4x4.CreateTranslation(Left(9f, 14f) * 3f, Left(9f, 14f), 0f);
            default:
                var late = Left(10f, Whole);
                return Matrix4x4.CreateTranslation(0f, late * 1.5f, part.Kind == BlueprintPartKind.Headlamps ? late * -4f : late * 4f);
        }

        // 1 far away to 0 there, slower and slower.
        float Left(float from, float to)
        {
            var left = 1f - Math.Clamp((Place - from) / (to - from), 0f, 1f);
            return left * left * left;
        }
    }

    /// <summary>In the end the wheels roll on, side by side, and the wind takes the rest.</summary>
    private Matrix4x4 Leave(in BlueprintPart part, int index)
    {
        var gone = MathF.Max(Place - CycleTrack.Finale - 5f, 0f) / (CycleTrack.Length - CycleTrack.Finale - 5f);
        if (gone == 0f)
        {
            return Matrix4x4.Identity;
        }

        gone *= gone;
        if (part.Kind is BlueprintPartKind.Wheel or BlueprintPartKind.Tire)
        {
            var front = part.Index == 0;
            var ahead = gone * (front ? 3.6f : 4.6f);
            return Spun(part.Center, -Vector3.UnitX, ahead / _radius) * Matrix4x4.CreateTranslation(gone * (front ? -0.3f : 0.3f), 0f, -ahead);
        }

        var way = index * 2.4f; // Golden angle: each its own.
        var axis = Vector3.Normalize(new Vector3(MathF.Sin(way), 0.6f, MathF.Cos(way)));
        return Spun(part.Center, axis, gone * 5f) * Matrix4x4.CreateTranslation(new Vector3(MathF.Cos(way) * 1.6f, 1.6f + MathF.Sin(way), 3.2f) * gone);
    }

    private static Matrix4x4 Spun(Vector3 center, Vector3 axis, float angle) =>
        Matrix4x4.CreateTranslation(-center) * Matrix4x4.CreateFromAxisAngle(axis, angle) * Matrix4x4.CreateTranslation(center);
}

using System.Numerics;
using Slowtrip.Vehicles.Definitions;

namespace Slowtrip.Vehicles.Display;

/// <summary>
/// The trailer of a <see cref="BlueprintRide"/>: it turns about the hitch that carries its front, nose up or down and to a side, on the springs of its own
/// wheels. It follows; what tows it feels nothing of it.
/// </summary>
internal sealed class RideTrailer
{
    private const float Gravity = 9.81f;
    private const float SagShare = 0.4f; // As the vehicle's.
    private const float DampingRatio = 0.45f;
    private const float StopStiffness = 8f;
    private const float FollowRate = 40f;
    private const float Spread = 0.3f; // Of the mass about its middle, share of the length.
    private const float MostJolt = 25f; // m/s², of the hitch.
    private const float Rad = MathF.PI / 180f;

    private readonly BlueprintRig _rig;
    private readonly float[] _springs; // Per wheel: 1/s².
    private readonly float[] _sags;
    private readonly float _level; // Pitch at rest on the hitch, rad.
    private readonly float _massArm; // m from the coupler back to the centre of mass.
    private readonly float _pitchInertia; // m².
    private readonly float _rollInertia;
    private State _state;
    private Vector3 _at; // Its coupler.

    /// <summary>What it takes to go on from a moment, with its wheels.</summary>
    internal record struct State
    {
        public float Pitch; // Nose up, rad.
        public float PitchRate;
        public float Roll;
        public float RollRate;
        public float Height; // Of the hitch, m.
        public float Climb;
        public Vector3 At;
    }

    public RideTrailer(BlueprintRig rig)
    {
        _rig = rig;
        Shape = new RideBody(rig.Trailer);
        var d = rig.Trailer.Definition;
        var wheels = rig.Trailer.Wheels;
        Contacts = new float[wheels.Length];
        _springs = new float[wheels.Length];
        _sags = new float[wheels.Length];
        _level = MathF.Asin(rig.Lift / rig.AxlesBehind);
        _massArm = d.Chassis.CenterOfMass.Z - rig.Coupler.Z;
        var length = rig.Trailer.Size.Z * Spread;
        _pitchInertia = (_massArm * _massArm) + (length * length);
        for (var i = 0; i < wheels.Length; i++)
        {
            _sags[i] = d.Axles[i / 2].Suspension.Travel * SagShare;
            _springs[i] = Gravity * _massArm / (rig.AxlesBehind * _sags[i]);
            _rollInertia += wheels[i].Center.X * wheels[i].Center.X / wheels.Length;
        }
    }

    public RideBody Shape { get; }

    /// <summary>As the lifts of its wheels, last step, not smoothed.</summary>
    public float[] Contacts { get; }

    /// <summary>All its wheels are off the ground.</summary>
    public bool Airborne { get; private set; }

    /// <summary>Those of its first axle are.</summary>
    public bool NoseUp => Contacts[0] <= -_sags[0] && Contacts[1] <= -_sags[1];

    /// <summary>Of the middle of its body over the ground it stands on at rest, m.</summary>
    public float Height => _state.Pitch == 0f && _at == _rig.HitchPoint ? 0f : Vector3.Transform(_rig.Trailer.Middle, _rig.Place(_at, _state.Pitch, _state.Roll)).Y;

    public State Now => _state with { At = _at };

    public void Restart()
    {
        _state = default;
        _at = _rig.HitchPoint;
        Array.Clear(Shape.Lifts);
        Array.Clear(Contacts);
        Airborne = false;
    }

    /// <param name="wheels">Its lifts, then its contacts.</param>
    public void Restore(in State state, ReadOnlySpan<float> wheels)
    {
        _state = state;
        _at = state.At;
        var count = Contacts.Length;
        wheels[..count].CopyTo(Shape.Lifts);
        wheels.Slice(count, count).CopyTo(Contacts);
    }

    /// <param name="hitch">Where the hitch is now...</param>
    /// <param name="pitch">...and how its vehicle leans, rad.</param>
    /// <param name="coupled">0 it stands on its legs, 1 the hitch has it.</param>
    public void Step(BlueprintRide ride, Vector3 hitch, float pitch, float roll, float coupled, float step)
    {
        _at = hitch;
        var height = hitch.Y - _rig.HitchPoint.Y;
        if (coupled < 1f)
        {
            _state = new State { Pitch = _level * coupled, Height = height };
            return;
        }

        var climb = (height - _state.Height) / step;
        var jolt = Math.Clamp((climb - _state.Climb) / step, -Gravity, MostJolt);
        (_state.Height, _state.Climb) = (height, climb);

        var wheels = _rig.Trailer.Wheels;
        var axles = _rig.Trailer.Definition.Axles;
        var pitching = (Gravity + jolt) * _massArm;
        var rolling = 0f;
        Airborne = true;
        var (sin, cos) = MathF.SinCos(_state.Pitch);
        for (var i = 0; i < wheels.Length; i++)
        {
            var center = wheels[i].Center;
            var arm = center - _rig.Coupler;
            var hull = height + _rig.Lift - (arm.Z * sin) + (arm.X * MathF.Sin(_state.Roll)) + (arm.Y * (cos - 1f));
            var up = (ride.Ground(center.X, hitch.Z + (arm.Z * cos) + (arm.Y * sin), center.Y) - hull) * cos;
            var push = 0f;
            if (up > -_sags[i])
            {
                Airborne = false;
                var stop = axles[i / 2].Suspension.Travel - _sags[i];
                var damping = 2f * DampingRatio * MathF.Sqrt(_springs[i]);
                push = (_springs[i] * (up + _sags[i] + (MathF.Max(up - stop, 0f) * StopStiffness))) + (damping * (up - Contacts[i]) / step);
                push = MathF.Max(push, 0f);
            }

            Contacts[i] = up = MathF.Max(up, -_sags[i]);
            Shape.Lifts[i] = MathF.Max(up, Shape.Lifts[i] + ((up - Shape.Lifts[i]) * FollowRate * step));
            pitching -= push * arm.Z / wheels.Length;
            rolling += push * arm.X / wheels.Length;
        }

        _state.PitchRate += ((pitching / _pitchInertia) - (_state.PitchRate * 0.4f)) * step;
        _state.RollRate += ((rolling / _rollInertia) - (_state.RollRate * 0.4f)) * step;
        var (_, mostPitch, mostRoll) = _rig.Trailer.Definition.Trailer!.Coupling.Freedom();
        Turn(ref _state.Pitch, ref _state.PitchRate, pitch + _level, mostPitch * Rad, step);
        Turn(ref _state.Roll, ref _state.RollRate, roll, mostRoll * Rad, step);
    }

    /// <summary>Goes on turning, as far as the hitch allows.</summary>
    private static void Turn(ref float angle, ref float rate, float middle, float most, float step)
    {
        angle += rate * step;
        var held = Math.Clamp(angle, middle - most, middle + most);
        rate = held == angle ? rate : 0f;
        angle = held;
    }

    /// <summary>Places its body and every part.</summary>
    /// <param name="tow">Body of what tows it.</param>
    /// <param name="away">How far the hitch is from it while it waits, m.</param>
    /// <param name="waits">The vehicle has not driven off yet.</param>
    public void Arrange(in Matrix4x4 tow, float away, bool waits, float gathered)
    {
        Shape.WheelAngle = waits ? 0f : away / _rig.Trailer.Wheels[0].Center.Y;
        var at = Vector3.Transform(_rig.HitchPoint, tow);
        if (waits)
        {
            // Its coupler at its own height until the hitch has it.
            var level = _level != 0f ? _state.Pitch / _level : 1f;
            at = new Vector3(0f, float.Lerp(_rig.Coupler.Y, at.Y, level), _rig.HitchPoint.Z + away);
        }

        Shape.Arrange(_rig.Place(at, _state.Pitch, _state.Roll), gathered);
    }
}

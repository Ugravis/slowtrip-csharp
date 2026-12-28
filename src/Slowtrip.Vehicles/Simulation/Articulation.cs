using System.Numerics;
using Slowtrip.Vehicles.Definitions;

namespace Slowtrip.Vehicles.Simulation;

/// <summary>
/// Folding state of an <see cref="ArticulationDefinition"/>: how far the driver has folded the vehicle, which straightens as it rolls once they no longer steer, and how fast its
/// rams have to go to get there. Standing, or without the engine, it stays as it is. Knows nothing of the bodies: what carries it measures the angle and turns the hinge. Angles in radians, positive
/// to steer right. The hinged frame may also roll on its bearing (<see cref="ArticulationDefinition.MaxRoll"/>): nothing drives that, it is only told where it is. Allocation-free.
/// </summary>
public sealed class Articulation(ArticulationDefinition definition)
{
    private const float Lead = 0.04f; // rad the oil goes ahead of the frames at most: held by something, they do not wind up.
    private const float Response = 15f; // 1/s at which the frames catch up.
    private const float SlowingSpeed = 6f; // m/s at which they fold half as fast as standing.
    private const float Still = 1e-4f; // rad
    private const float StraightenFrom = 0.3f; // m/s. Slower, it stands: it stays folded...
    private const float StraightenFull = 1.5f; // ...and from there on it straightens as fast as it can.

    private float _previous;
    private float _previousRoll;
    private float _rate; // rad/s
    private float _held; // Where the rams are.

    public ArticulationDefinition Definition { get; } = definition;

    /// <summary>As measured at the last step.</summary>
    public float Angle { get; private set; }

    /// <summary>How far the hinged frame rolls from the main one, as measured at the last step, radians: positive when its right side is the higher.</summary>
    public float Roll { get; private set; }

    /// <summary>The rams are at work.</summary>
    public bool Steering => _rate != 0f;

    public bool Moving => _rate != 0f || MathF.Abs(_previous - Angle) > Still;

    /// <summary>One step of the rams.</summary>
    /// <param name="steer">-1 (left) to 1 (right); 0 straightens it as it rolls.</param>
    /// <param name="powered">The engine runs: nothing else turns the pump. The oil stays locked in without it.</param>
    /// <param name="furthest">It does not go on folding past this at this speed.</param>
    /// <param name="speed">Of the vehicle, m/s.</param>
    /// <returns>How fast the hinge has to turn, rad/s.</returns>
    public float Step(float steer, bool powered, float furthest, float speed, float dt)
    {
        const float Radians = MathF.PI / 180f;
        var most = Definition.Most;
        var push = Definition.Acceleration * Radians * dt;
        var wanted = Math.Clamp(steer, -1f, 1f) * Definition.Rate * Radians * SlowingSpeed / (SlowingSpeed + MathF.Abs(speed));
        if (steer == 0f)
        {
            // Slows down as it gets there, not to swing past.
            var left = MathF.Abs(_held);
            var fastest = MathF.Min(Definition.ReturnRate * Radians, MathF.Min(MathF.Sqrt(2f * Definition.Acceleration * Radians * left), left / dt));
            wanted = -MathF.CopySign(fastest, _held) * Math.Clamp((MathF.Abs(speed) - StraightenFrom) / (StraightenFull - StraightenFrom), 0f, 1f);
        }
        else if (steer * _held < 0f)
        {
            wanted = steer * Definition.ReturnRate * Radians;
        }

        if (wanted * _held > 0f && MathF.Abs(_held) >= MathF.Min(furthest, most))
        {
            wanted = 0f;
        }

        _rate = powered ? _rate + Math.Clamp(wanted - _rate, -push, push) : 0f;
        var next = Math.Clamp(_held + (_rate * dt), -most, most);
        next = steer == 0f && (next * _held < 0f || MathF.Abs(next) < Still) && _rate != 0f ? 0f : next; // Straight, exactly.
        if (next == _held)
        {
            _rate = 0f;
        }

        if (_rate != 0f)
        {
            _held = Math.Clamp(next, Angle - Lead, Angle + Lead);
            _rate = steer == 0f && _held == 0f ? 0f : _rate;
        }

        return _rate + ((_held - Angle) * Response);
    }

    /// <summary>Where the frames are after the physics step.</summary>
    public void Measure(float angle, float roll)
    {
        _previous = Angle;
        _previousRoll = Roll;
        Angle = angle;
        Roll = roll;
    }

    /// <summary>Put there by hand, both frames level.</summary>
    public void Set(float angle)
    {
        _rate = 0f;
        _held = Angle = _previous = angle;
        Roll = _previousRoll = 0f;
    }

    /// <summary>Stops there, for good.</summary>
    public void Settle()
    {
        _rate = 0f;
        _previous = Angle;
        _previousRoll = Roll;
    }

    /// <summary>Between the last two steps.</summary>
    public float Interpolate(float alpha) => float.Lerp(_previous, Angle, alpha);

    /// <summary>The same for the roll.</summary>
    public float InterpolateRoll(float alpha) => float.Lerp(_previousRoll, Roll, alpha);

    /// <summary>As a share of the furthest, -1 (left) to 1.</summary>
    public float Share => Angle / Definition.Most;
}

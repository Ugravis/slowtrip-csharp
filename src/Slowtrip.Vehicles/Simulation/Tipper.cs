using System.Numerics;
using Slowtrip.Vehicles.Definitions;

namespace Slowtrip.Vehicles.Simulation;

/// <summary>
/// Moving state of a <see cref="TipperDefinition"/>: how far its rams are out, the angle that gives the bed, its tailgate. Without oil it stays where it is.
/// Knows nothing of what carries it, which steps it, tells it what is in the way and draws it. Angles in radians, 0 lowered. Allocation-free.
/// </summary>
public sealed class Tipper
{
    private const float StartTime = 0.55f; // s for the rams to reach their speed, and to ease up to their ends...
    private const float StopTime = 0.35f; // ...and to stop once released: the bed is heavy, the oil gives a little.
    private const float Near = 0.001f; // m
    private readonly RamLinkage _linkage;
    private readonly float _shut; // m, of the first ram: all the way in...
    private readonly float _out; // ...and out.
    private float _length;
    private float _rate; // m/s
    private float _previous;

    public Tipper(TipperDefinition definition)
    {
        Definition = definition;
        _linkage = new RamLinkage(definition.Rams[0], definition.Pivot);
        _length = _shut = _linkage.LengthAt(0f);
        _out = _linkage.LengthAt(definition.Highest);
        Gate = definition.Tailgate is { } gate ? new Tailgate(gate, 2f * definition.Gate.HalfExtents.Y) : null;
    }

    /// <summary>Whether nothing stops it at an angle: asked before each move.</summary>
    public delegate bool Clear(float angle);

    public TipperDefinition Definition { get; }

    /// <summary>Null for an open bed.</summary>
    public Tailgate? Gate { get; }

    public float Angle { get; private set; }

    /// <summary>All the way down.</summary>
    public bool Lowered => Angle == 0f;

    /// <summary>The bed moves; its tailgate may go on after it.</summary>
    public bool BedMoving => _rate != 0f || _previous != Angle;

    public bool Moving => BedMoving || Gate is { Moving: true };

    /// <summary>The rams push it up, against its weight.</summary>
    public bool Lifting => _rate > 0f;

    public void Reset()
    {
        _length = _shut;
        _rate = 0f;
        Angle = _previous = 0f;
        Gate?.Reset();
    }

    /// <summary>At once to a <paramref name="share"/> of its highest angle, 0 to 1; its tailgate follows by itself.</summary>
    public void Raise(float share)
    {
        Angle = _previous = Math.Clamp(share, 0f, 1f) * Definition.Highest;
        _length = _linkage.LengthAt(Angle);
        _rate = 0f;
    }

    /// <summary>One step up or down.</summary>
    /// <param name="tip">1 up, -1 down, 0 to stay there.</param>
    /// <param name="weight">What pulls on the tailgate, m/s², in the space of what carries it: gravity, and its jolts the other way.</param>
    /// <returns>Whether the bed moved.</returns>
    public bool Step(float tip, Vector3 weight, Clear clear, float dt)
    {
        _previous = Angle;
        if (tip != 0f || _rate != 0f)
        {
            Extend(tip, clear, dt);
        }

        if (Gate != null)
        {
            var pull = Vector3.TransformNormal(weight, Matrix4x4.CreateRotationX(-Angle));
            Gate.Step(Angle, new Vector2(pull.Z, pull.Y), dt);
        }

        return _previous != Angle;
    }

    private void Extend(float tip, Clear clear, float dt)
    {
        var length = _length;
        if (tip != 0f)
        {
            var (end, fastest) = tip > 0f ? (_out, Definition.RaiseSpeed) : (_shut, Definition.LowerSpeed);
            SwingMotion.Drive(ref length, ref _rate, end, fastest * MathF.Min(MathF.Abs(tip), 1f), fastest / (2f * StartTime), Near, dt);
        }
        else
        {
            var stop = MathF.Max(Definition.RaiseSpeed, Definition.LowerSpeed) / StopTime * dt;
            _rate -= Math.Clamp(_rate, -stop, stop);
            length += _rate * dt;
        }

        if (length <= _shut || length >= _out)
        {
            length = Math.Clamp(length, _shut, _out);
            _rate = 0f;
        }

        var angle = length == _shut ? 0f : MathF.Max(_linkage.AngleAt(length), 0f);
        if (angle != Angle && !clear(angle))
        {
            _rate = 0f;
            return;
        }

        _length = length;
        Angle = angle;
    }

    /// <summary>Between the last two steps.</summary>
    public float Interpolate(float alpha) => float.Lerp(_previous, Angle, alpha);
}

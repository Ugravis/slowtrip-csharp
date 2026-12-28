using System.Numerics;
using Slowtrip.Vehicles.Definitions;

namespace Slowtrip.Vehicles.Simulation;

/// <summary>
/// A gate that swings freely from hinges along its top, latched by what it closes: it unlocks as the bed leaves its rest, hangs plumb, and the latch
/// draws it shut again over the last degrees. Thick steel on greased pins: it follows the bed late, sways a few times, and does not bounce. Angle in radians, 0 shut. Pure arithmetic.
/// </summary>
public sealed class Tailgate(TailgateDefinition definition, float height)
{
    private const float DampingRatio = 0.3f; // Of the hinges, 1 for no sway at all.
    private const float Heaviness = 1f; // Pull of its weight over its inertia, times its height: 1.5 for an even board, less for one weighted at its lower edge.
    private const float MostJolt = 8f; // m/s² of the bed it gives way to.
    private const float LatchRatio = 4f; // It opens so many times the angle of the bed at most: near the end, the latch holds it closer and closer.
    private const float Gravity = 9.81f;
    private const float StillRate = 0.01f; // rad/s, and...
    private const float StillPush = 0.05f; // ...rad/s², under which it hangs still.

    private readonly float _damping = 2f * DampingRatio * MathF.Sqrt(Heaviness * Gravity / height); // 1/s
    private readonly float _widest = definition.MaxAngle * (MathF.PI / 180f);
    private float _rate; // rad/s
    private float _limit;
    private float _previous;

    public float Angle { get; private set; }

    /// <summary>Held shut: the bed is down.</summary>
    public bool Locked { get; private set; } = true;

    public bool Moving => _rate != 0f || _previous != Angle;

    public void Reset()
    {
        Angle = _previous = _rate = _limit = 0f;
        Locked = true;
    }

    /// <summary>What it feels of the jolts of the bed, m/s²: a part, as much as its hinges take.</summary>
    public static Vector3 Felt(Vector3 jolt) => jolt * MathF.Min(MostJolt / MathF.Max(jolt.Length(), 1e-3f), 1f);

    /// <param name="bed">Angle of the bed: 0 locks the gate.</param>
    /// <param name="pull">Weight in the space of the bed, m/s²: X to the rear, Y up.</param>
    public void Step(float bed, Vector2 pull, float dt)
    {
        _previous = Angle;
        Locked = bed <= 0f;
        if (Locked)
        {
            Angle = _rate = _limit = 0f;
            return;
        }

        var limit = MathF.Min(bed * LatchRatio, _widest);
        var limitRate = (limit - _limit) / dt;
        _limit = limit;
        var (sin, cos) = MathF.SinCos(Angle);
        var push = Heaviness / height * ((pull.Y * sin) + (pull.X * cos));
        if (MathF.Abs(push) < StillPush && MathF.Abs(_rate) < StillRate && Angle <= limit)
        {
            _rate = 0f;
            return;
        }

        _rate += (push - (_damping * _rate)) * dt;
        Angle += _rate * dt;
        if (Angle <= 0f)
        {
            Angle = 0f;
            _rate = MathF.Max(_rate, 0f);
        }
        else if (Angle >= limit)
        {
            Angle = limit;
            _rate = MathF.Min(_rate, limitRate);
        }
    }

    /// <summary>Between the last two steps.</summary>
    public float Interpolate(float alpha) => float.Lerp(_previous, Angle, alpha);
}

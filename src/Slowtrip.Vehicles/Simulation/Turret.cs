using System.Numerics;
using Slowtrip.Vehicles.Definitions;

namespace Slowtrip.Vehicles.Simulation;

/// <summary>
/// Turning state of a <see cref="TurretDefinition"/>: where it points, how fast it turns, what is asked of it. Knows nothing of what carries it, which
/// steps it, tells it what is in the way and draws it. Angles in radians, from straight ahead, positive to the right. Allocation-free.
/// </summary>
public sealed class Turret(TurretDefinition definition)
{
    private const float Near = 0.002f; // rad
    private float _previous;
    private float _rate; // rad/s

    /// <summary>Whether nothing stops it at an angle: asked before each move.</summary>
    public delegate bool Clear(float angle);

    public TurretDefinition Definition { get; } = definition;

    /// <summary>All the way round.</summary>
    private bool Turns => Definition.MaxAngle >= 180f;

    private float Most => Definition.MaxAngle * (MathF.PI / 180f);

    /// <summary>Within half a turn either way.</summary>
    public float Angle { get; private set; }

    public bool Moving => _rate != 0f || _previous != Angle;

    /// <summary><see cref="TurretMode.View"/>: held where it is on the vehicle.</summary>
    public bool Locked { get; private set; } = definition.LockedAtFirst;

    /// <summary><see cref="TurretMode.Work"/>: the keys turn it.</summary>
    public bool Working { get; private set; }

    /// <summary>Goes to work or back, or locks and unlocks, whichever it has.</summary>
    public void Toggle()
    {
        if (Definition.Mode == TurretMode.Work)
        {
            Working = !Working;
        }
        else
        {
            Locked = !Locked;
        }
    }

    /// <summary>The driver is gone: it stops there, out of work mode.</summary>
    public void Leave()
    {
        Working = false;
        _rate = 0f;
        _previous = Angle;
    }

    public void Reset()
    {
        Leave();
        Locked = Definition.LockedAtFirst;
        Angle = _previous = 0f;
    }

    /// <summary>One step towards <paramref name="view"/>, or the way <paramref name="swing"/> says.</summary>
    /// <param name="view">Where the driver looks, from straight ahead of the vehicle; null for nowhere.</param>
    /// <param name="swing">-1 (left) to 1 (right).</param>
    /// <returns>Whether it turned.</returns>
    public bool Step(float? view, float swing, Clear clear, float dt)
    {
        _previous = Angle;
        var fastest = Definition.Rate * (MathF.PI / 180f);
        var push = Definition.Acceleration * (MathF.PI / 180f);
        var angle = Angle;
        var aim = Definition.Mode == TurretMode.View && !Locked ? view : null;
        if (aim is { } at)
        {
            var target = Turns ? angle + MathF.IEEERemainder(at - angle, MathF.Tau) // The short way round.
                : Math.Clamp(MathF.IEEERemainder(at, MathF.Tau), -Most, Most);
            SwingMotion.Drive(ref angle, ref _rate, target, fastest, push, Near, dt);
        }
        else
        {
            var wanted = Working ? Math.Clamp(swing, -1f, 1f) * fastest : 0f;
            _rate += Math.Clamp(wanted - _rate, -push * dt, push * dt);
            angle += _rate * dt;
            if (!Turns && MathF.Abs(angle) > Most)
            {
                angle = MathF.CopySign(Most, angle);
                _rate = 0f;
            }
        }

        if (angle == Angle)
        {
            return false;
        }

        if (!clear(angle))
        {
            _rate = 0f;
            return false;
        }

        Angle = MathF.IEEERemainder(angle, MathF.Tau);
        _previous += Angle - angle; // Past straight behind: no whole turn between two steps.
        return true;
    }

    /// <summary>Between the last two steps.</summary>
    public float Interpolate(float alpha) => float.Lerp(_previous, Angle, alpha);

    /// <summary>Takes what turns with it from where it is as it points straight ahead to where it is at <paramref name="angle"/>, in vehicle space.</summary>
    public Matrix4x4 Turn(float angle) => Matrix4x4.CreateRotationY(-angle, new Vector3(0f, 0f, -Definition.Forward));
}

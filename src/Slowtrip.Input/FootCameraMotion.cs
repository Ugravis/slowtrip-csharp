using System.Numerics;
using Slowtrip.Render;

namespace Slowtrip.Input;

/// <summary>
/// What walking does to the eyes of someone on foot: a slight sway in step with the distance covered, a dip on landing, and a wider view running.
/// Only for the camera shown: aim with the steady one. Frame-rate independent, allocation-free.
/// </summary>
public struct FootCameraMotion
{
    // Per m/s of pace: crouching sways less than walking, running more.
    private const float RisePerPace = 0.0028f; // m. About 1 cm walking, 2 cm running.
    private const float SwayPerPace = 0.0016f; // m.
    private const float RollPerPace = 0.02f * (MathF.PI / 180f);

    private const float StepAtRest = 0.7f; // m: length of a step, longer with the pace.
    private const float StepPerPace = 0.24f; // s.
    private const float PaceSeconds = 0.12f; // Time constant.
    private const float StillPace = 0.01f; // m/s.

    private const float SoftLanding = 2f; // m/s: slower ones, off a kerb, leave no trace.
    private const float DipPerSpeed = 0.006f; // m per m/s.
    private const float DeepestDip = 0.06f; // m.
    private const float DipRate = 14f; // 1/s, critically damped: deepest after 1 / DipRate.

    internal const float WidestView = 4f * (MathF.PI / 180f); // Added to the vertical field of view at full run.
    private const float WidensFrom = 4f; // m/s: more than a walk.
    private const float WidestAt = 8f; // m/s.
    private const float WidenSeconds = 0.2f; // Time constant.

    private float _widened; // 0 to 1.
    private float _fallSpeed; // m/s, positive down, last seen in the air.
    private float _dipSpeed;

    /// <summary>Smoothed ground speed, m/s: 0 at rest and in the air.</summary>
    public float Pace { get; private set; }

    /// <summary>Radians, a turn every two steps.</summary>
    public float Stride { get; private set; }

    /// <summary>How far the last landing still lowers the eyes, m.</summary>
    public float Dip { get; private set; }

    /// <summary>Once per frame, after the simulation steps.</summary>
    public void Update(Vector3 velocity, bool grounded, float dt)
    {
        var along = new Vector2(velocity.X, velocity.Z).Length();
        var rush = Math.Clamp((along - WidensFrom) / (WidestAt - WidensFrom), 0f, 1f); // In the air too: no pumping when jumping along.
        _widened += (rush - _widened) * (1f - MathF.Exp(-dt / WidenSeconds));
        var speed = grounded ? along : 0f;
        Pace += (speed - Pace) * (1f - MathF.Exp(-dt / PaceSeconds));
        if (speed == 0f && Pace < StillPace)
        {
            Pace = 0f;
            Stride = 0f; // Always sets off on the same foot.
        }

        Stride = (Stride + (MathF.PI * Pace * dt / (StepAtRest + (StepPerPace * Pace)))) % MathF.Tau;

        // Going up counts too: a held jump may leave the ground again between two frames.
        if (_fallSpeed > SoftLanding && (grounded || velocity.Y > 0f))
        {
            _dipSpeed += MathF.Min(_fallSpeed * DipPerSpeed, DeepestDip) * DipRate * MathF.E;
        }

        _fallSpeed = grounded ? 0f : MathF.Max(-velocity.Y, 0f);

        var decay = MathF.Exp(-DipRate * dt);
        var pull = _dipSpeed + (DipRate * Dip);
        Dip = (Dip + (pull * dt)) * decay;
        _dipSpeed = (_dipSpeed - (DipRate * pull * dt)) * decay;
    }

    /// <summary>The view of <paramref name="steady"/> in motion. <paramref name="strength"/>: 0 none, 1 full.</summary>
    public readonly Camera Apply(in Camera steady, float strength)
    {
        var side = MathF.Sin(Stride);
        var rise = -MathF.Cos(2f * Stride); // Lowest between two steps, highest over each foot.
        var view = steady;
        view.Position += steady.Right * (side * SwayPerPace * Pace * strength);
        view.Position += new Vector3(0f, ((rise * RisePerPace * Pace) - Dip) * strength, 0f);
        view.FovY += WidestView * _widened * strength;
        view.Roll += side * RollPerPace * Pace * strength;
        return view;
    }
}

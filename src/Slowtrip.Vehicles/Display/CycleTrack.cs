using System.Numerics;

namespace Slowtrip.Vehicles.Display;

/// <summary>A place on a <see cref="CycleTrack"/>: a point of its middle line and the way it goes there, unit vectors.</summary>
public readonly record struct TrackFrame(Vector3 Position, Vector3 Forward, Vector3 Up)
{
    public Vector3 Right => Vector3.Cross(Forward, Up);
}

/// <summary>
/// The ribbon a bicycle rides in its film: banked turns, rollers, a loop, a jump, then flat to the end. A curve through space, by distance along
/// it. Allocates only when created.
/// </summary>
public sealed class CycleTrack
{
    /// <summary>Distances along it, m: where things begin.</summary>
    public const float Turns = 18f;
    public const float Rollers = 51f;
    public const float Straight = 67f;
    public const float Loop = 77f;
    public const float LoopEnd = 101f;
    public const float Lip = 111f;
    public const float Landing = 121f;
    public const float Wheelie = 127f;
    public const float Finale = 137f;
    public const float Length = 147f;

    /// <summary>It goes on this far before its start and after its end.</summary>
    public const float Margin = 14f;

    private const float Step = 0.05f; // m between two samples.
    private const float RollerLength = 5f;
    private const float RampLength = 4f;
    private const float LoopShift = 1.6f; // m aside, so that it comes out beside where it went in.
    private const float BankSpeed = 7.5f; // m/s it is banked for.
    private const float Rad = MathF.PI / 180f;

    private readonly TrackFrame[] _samples = new TrackFrame[(int)((Length + (2f * Margin)) / Step) + 2];

    /// <param name="rollers">How steep the rollers get, degrees.</param>
    /// <param name="ramp">The same of the ramp.</param>
    public CycleTrack(float rollers, float ramp)
    {
        var line = new Vector3(0f, 0f, Margin);
        for (var i = 0; i < _samples.Length; i++)
        {
            var at = (i * Step) - Margin;
            var middle = at + (Step * 0.5f);
            var (sin, cos) = MathF.SinCos(Heading(at));
            var (climb, level) = MathF.SinCos(Pitch(at, rollers, ramp));
            var forward = new Vector3(sin * level, climb, -cos * level);
            var right = new Vector3(cos, 0f, sin);
            var (lean, upright) = MathF.SinCos(Bank(at));
            var up = (Vector3.Cross(right, forward) * upright) + (right * lean);
            _samples[i] = new TrackFrame(line + (right * (LoopShift * Ease((at - Loop) / (LoopEnd - Loop)))), forward, up);

            (sin, cos) = MathF.SinCos(Heading(middle));
            (climb, level) = MathF.SinCos(Pitch(middle, rollers, ramp));
            line += new Vector3(sin * level, climb, -cos * level) * Step;
        }
    }

    /// <summary>Between the lip and the landing there is nothing to ride on.</summary>
    public static bool IsGap(float at) => at is > Lip and < Landing;

    public TrackFrame At(float distance)
    {
        var at = Math.Clamp((distance + Margin) / Step, 0f, _samples.Length - 1.001f);
        var i = (int)at;
        ref readonly var a = ref _samples[i];
        ref readonly var b = ref _samples[i + 1];
        var forward = Vector3.Normalize(Vector3.Lerp(a.Forward, b.Forward, at - i));
        var up = Vector3.Lerp(a.Up, b.Up, at - i);
        return new TrackFrame(Vector3.Lerp(a.Position, b.Position, at - i), forward, Vector3.Normalize(up - (forward * Vector3.Dot(up, forward))));
    }

    /// <summary>How tight it turns, 1/m, positive to the right.</summary>
    public static float Curvature(float at) => (Heading(at + 0.1f) - Heading(at - 0.1f)) / 0.2f;

    private static float Heading(float at) =>
        ((55f * Ease((at - Turns) / 9f)) - (110f * Ease((at - Turns - 9f) / 14f)) + (55f * Ease((at - Turns - 23f) / 9f))) * Rad;

    private static float Bank(float at) => 0.85f * MathF.Atan(Curvature(at) * BankSpeed * BankSpeed / 9.81f);

    private static float Pitch(float at, float rollers, float ramp)
    {
        var along = at - Rollers;
        var waves = Ease(along / 2.5f) * Ease((Straight - 1f - at) / 2.5f) * MathF.Sin(along * MathF.Tau / RollerLength) * rollers;
        var jump = Ease((at - Lip + RampLength) / RampLength) - (2f * Ease((at - Lip) / (Landing - Lip))) + Ease((at - Landing) / RampLength);
        return ((waves + (jump * ramp)) * Rad) + (MathF.Tau * Ease((at - Loop) / (LoopEnd - Loop)));
    }

    internal static float Ease(float t)
    {
        t = Math.Clamp(t, 0f, 1f);
        return t * t * (3f - (2f * t));
    }
}

using System.Numerics;
using Slowtrip.Vehicles.Definitions;

namespace Slowtrip.Vehicles.Display;

/// <summary>
/// Ground of <see cref="BlueprintRide"/>: two laps that close on themselves, to the size of one vehicle. Low waves, moguls
/// that cross its axles, then a jump off a plateau, between banks; at the end of the first lap, for a vehicle with a winch
/// ahead, a hill too steep to drive up. Lengths along it are in units of <see cref="Scale"/> metres.
/// </summary>
public sealed class RideTrack
{
    /// <summary>Of a lap without the hill, units.</summary>
    public const float Lap = 120f;

    /// <summary>Where the ramp ends, units.</summary>
    public const float Lip = 72f;

    /// <summary>Where the hill begins and is climbed, units.</summary>
    public const float HillFoot = 108f;
    public const float HillTop = 118f;

    private const float HillLap = 160f; // Every wave fits in a quarter of it, and in a third of the other.
    private const float HillHeight = 5.5f; // Units.
    private const float RampLength = 6f;
    private const float Plateau = 0.6f; // Height before the ramp, units...
    private const float LandingSlope = 0.35f; // ...and right after the drop, down to nothing.
    private const float MogulsFrom = 27f;
    private const float MogulsTo = 53f;
    private const float Lane = 2.4f; // Half of it, units: flat across, but for the moguls.

    private readonly float _travel;
    private readonly float _mogulLength; // m.
    private readonly float _ramp; // m high.

    public RideTrack(VehicleDefinition definition)
    {
        FirstLap = definition.Winches.Any(w => w.Side == VehicleSide.Front) ? HillLap : Lap;
        Scale = Math.Clamp(definition.Wheelbase / 3.2f, 0.8f, 2.1f);
        var travel = float.MaxValue;
        foreach (var axle in definition.Axles)
        {
            travel = MathF.Min(travel, axle.Suspension.Travel);
        }

        _travel = MathF.Min(travel, 0.35f);
        _mogulLength = 2f * definition.Wheelbase; // One end up on the left while the other is on the right.
        _ramp = 0.85f * Scale;
    }

    /// <summary>Metres per unit of length.</summary>
    public float Scale { get; }

    /// <summary>Length of the first lap, units: longer with the hill.</summary>
    public float FirstLap { get; }

    public bool HasHill => FirstLap > Lap;

    /// <summary>Of both laps, units.</summary>
    public float Round => FirstLap + Lap;

    /// <summary>Of both laps, m.</summary>
    public float Length => Round * Scale;

    /// <summary>Height of the ground, m.</summary>
    /// <param name="x">Right of the middle, m.</param>
    /// <param name="along">From the start, m; any number of rounds.</param>
    public float Height(float x, float along)
    {
        var n = along / Scale;
        n -= Round * MathF.Floor(n / Round);
        var first = n < FirstLap;
        n -= first ? 0f : FirstLap;
        var turn = MathF.Tau * n / Lap;
        var calm = 1f - Window(n, 56f, 62f, 84f, 92f); // Flat round the jump...
        var hill = 0f;
        if (first && HasHill)
        {
            calm -= Window(n, 98f, 105f, 124f, 134f); // ...and the hill.
            hill = HillHeight * Scale * (Smooth((n - HillFoot) / (HillTop - HillFoot)) - Smooth((n - 128f) / 30f));
        }

        var height = calm * _travel * ((0.45f * MathF.Sin(turn * 9f)) + (0.7f * MathF.Sin((turn * 3f) + 1f))) + hill;

        var moguls = Window(n, MogulsFrom, MogulsFrom + 4f, MogulsTo - 4f, MogulsTo);
        height += moguls > 0f ? moguls * _travel * 0.85f * MathF.Tanh(x * 2f) * MathF.Sin(MathF.Tau * n * Scale / _mogulLength) : 0f;

        var ramp = (n - (Lip - RampLength)) / RampLength;
        height += ramp is > 0f and <= 1f ? _ramp * ramp * ramp : 0f;
        height += n <= Lip ? Plateau * Scale * Smooth((n - 54f) / 10f) : LandingSlope * Scale * (1f - Smooth((n - Lip) / 13f));

        var bank = MathF.Max((MathF.Abs(x) / Scale) - Lane, 0f);
        return bank == 0f ? height : height + (bank * bank * Scale * (0.07f + (0.035f * MathF.Sin((turn * 6f) + (MathF.Sign(x) * 1.7f)))));
    }

    /// <summary>0 outside, 1 between the middle two, smooth in between.</summary>
    private static float Window(float at, float from, float full, float fading, float to) =>
        Smooth((at - from) / (full - from)) * (1f - Smooth((at - fading) / (to - fading)));

    internal static float Smooth(float t)
    {
        t = Math.Clamp(t, 0f, 1f);
        return t * t * (3f - (2f * t));
    }
}

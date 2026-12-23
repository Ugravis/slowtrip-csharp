namespace Slowtrip.Vehicles.Simulation;

/// <summary>
/// Turns the speed that hits take away, step after step, into damage points. One hit may last several
/// steps: its speed adds up, and only its growth costs points, so that neither the step's length nor how
/// a hit is spread over it matters. Steady pushes (weight, traction) fade as fast as they come. Allocation-free.
/// </summary>
public struct ImpactMeter
{
    /// <summary>m/s² a hit fades by: a vehicle lying on its roof (1 g) or pushing on a rock takes no damage.</summary>
    public const float Fade = 15f;

    private float _speed; // m/s lost to the current hit.
    private float _peak; // The most it was: already paid for.

    /// <summary>One step of <paramref name="dt"/> seconds. Returns the points it costs.</summary>
    /// <param name="lost">Speed taken away by contacts during the step, m/s.</param>
    /// <param name="free">Hits up to this speed cost nothing, m/s.</param>
    /// <param name="points">Cost of a hit 1 m/s above it; four times that at 2 m/s.</param>
    public float Step(float lost, float free, float points, float dt)
    {
        _speed = MathF.Max(_speed + lost - (Fade * dt), 0f);
        if (_speed == 0f)
        {
            _peak = 0f; // Over: the next one starts anew.
            return 0f;
        }

        if (_speed <= _peak)
        {
            return 0f;
        }

        var cost = Cost(_speed, free, points) - Cost(_peak, free, points);
        _peak = _speed;
        return cost;
    }

    /// <summary>What a whole hit of <paramref name="speed"/> costs: like its energy, the square of the speed above the free one.</summary>
    public static float Cost(float speed, float free, float points)
    {
        var over = MathF.Max(speed - free, 0f);
        return points * over * over;
    }
}

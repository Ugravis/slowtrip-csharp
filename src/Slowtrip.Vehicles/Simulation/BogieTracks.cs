using Slowtrip.Vehicles.Definitions;

namespace Slowtrip.Vehicles.Simulation;

/// <summary>
/// Laying and taking off of <see cref="BogieTracksDefinition"/>: how far it is, and whether they are on. Knows nothing of what carries them, which holds still
/// meanwhile, weighs them and takes their grip. The vehicle rises off the ground, then every track grows round its wheels at once, from under the middle of the bogie up
/// both ways to the top. Taking them off is the same backwards. Allocation-free.
/// </summary>
public sealed class BogieTracks(BogieTracksDefinition definition)
{
    private const float LiftTime = 0.8f; // s.

    private float _previous;

    public BogieTracksDefinition Definition { get; } = definition;

    /// <summary>What the driver asked for.</summary>
    public bool Wanted { get; private set; }

    /// <summary>0 none, 1 all of them round their wheels and closed.</summary>
    public float Laid { get; private set; }

    /// <summary>Closed round their wheels: they grip and weigh.</summary>
    public bool On => Laid == 1f;

    /// <summary>On their way, either way.</summary>
    public bool Moving => Laid != (Wanted ? 1f : 0f) || _previous != Laid;

    public void Toggle() => Wanted = !Wanted;

    /// <summary>One step.</summary>
    /// <returns>Whether they have just closed, or opened.</returns>
    public bool Step(float dt)
    {
        var before = On;
        _previous = Laid;
        var by = dt / (LiftTime + Definition.FitTime);
        Laid = Wanted ? MathF.Min(Laid + by, 1f) : MathF.Max(Laid - by, 0f);
        return On != before;
    }

    /// <summary>How high the wheels are off the ground, for them to go under, 1 for as much as they are thick.</summary>
    /// <param name="laid"><see cref="Laid"/>, or between two steps.</param>
    public float Lifted(float laid)
    {
        var t = Math.Clamp(laid * (LiftTime + Definition.FitTime) / LiftTime, 0f, 1f);
        return t * t * (3f - (2f * t));
    }

    /// <summary>How much of each of them is there, 0 to 1 from the middle of its lower run to the top: fast at first, then slower.</summary>
    public float Grown(float laid)
    {
        var left = 1f - Math.Clamp(((laid * (LiftTime + Definition.FitTime)) - LiftTime) / Definition.FitTime, 0f, 1f);
        return 1f - (left * left);
    }

    /// <summary>At once, for good.</summary>
    public void Set(bool on)
    {
        Wanted = on;
        Laid = _previous = on ? 1f : 0f;
    }

    /// <summary>Between the last two steps.</summary>
    public float Interpolate(float alpha) => float.Lerp(_previous, Laid, alpha);
}

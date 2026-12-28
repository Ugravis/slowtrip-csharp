using System.Numerics;
using Slowtrip.Vehicles.Definitions;

namespace Slowtrip.Vehicles.Simulation;

/// <summary>
/// State of a <see cref="LevelingDefinition"/>: how far the cab is tilted on its frame to stay close to level. It follows with a lag, which is what takes the shocks.
/// The cab is light: its tilt does not change the balance of the vehicle. Radians, allocation-free.
/// </summary>
public sealed class CabLeveling(LevelingDefinition definition)
{
    private const float Response = 4f; // 1/s, short of its fastest.
    private const float Still = 1e-5f; // rad a step.
    private const float Radians = MathF.PI / 180f;

    private float _previousPitch;
    private float _previousRoll;

    public LevelingDefinition Definition { get; } = definition;

    /// <summary>Nose up from its frame.</summary>
    public float Pitch { get; private set; }

    /// <summary>Right side up from its frame.</summary>
    public float Roll { get; private set; }

    public bool Moving => _previousPitch != Pitch || _previousRoll != Roll;

    /// <summary>One step.</summary>
    /// <param name="pitch">Of its frame against gravity, positive nose up.</param>
    /// <param name="roll">The same across, positive right side up.</param>
    /// <param name="powered">The engine runs: nothing else turns the pump. The oil stays locked in without it.</param>
    public void Step(float pitch, float roll, bool powered, float dt)
    {
        (_previousPitch, _previousRoll) = (Pitch, Roll);
        if (powered)
        {
            Pitch = Follow(Pitch, -pitch, Definition.MaxPitch, dt);
            Roll = Follow(Roll, -roll, Definition.MaxRoll, dt);
        }
    }

    /// <summary>Stops there.</summary>
    public void Settle() => (_previousPitch, _previousRoll) = (Pitch, Roll);

    public void Reset() => Pitch = Roll = _previousPitch = _previousRoll = 0f;

    /// <summary>Tilt of its plate between the last two steps, from the frame.</summary>
    public Quaternion Interpolate(float alpha) =>
        Quaternion.CreateFromAxisAngle(Vector3.UnitZ, float.Lerp(_previousRoll, Roll, alpha)) * Quaternion.CreateFromAxisAngle(Vector3.UnitX, float.Lerp(_previousPitch, Pitch, alpha));

    private float Follow(float now, float wanted, float most, float dt)
    {
        var fastest = Definition.Rate * Radians * dt;
        var step = Math.Clamp((Math.Clamp(wanted, -most * Radians, most * Radians) - now) * MathF.Min(Response * dt, 1f), -fastest, fastest);
        return MathF.Abs(step) < Still ? now : now + step;
    }
}

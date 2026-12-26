namespace Slowtrip.Vehicles.Simulation;

/// <summary>More torque for as long as the driver insists, on any vehicle with a <see cref="Definitions.BoostDefinition"/>.</summary>
public sealed partial class Vehicle
{
    /// <summary>How much of its boost the engine gives, 0 to 1.</summary>
    public float Boost { get; private set; }

    /// <summary>The driver asks for it, and the engine drives.</summary>
    public bool Boosting => Definition.Boost != null && Controls.Boost && Controls.Drive > 0f && EngineRunning && !HandbrakeEngaged && !Frozen;

    private void UpdateBoost(float dt)
    {
        if (Definition.Boost is { } boost)
        {
            Boost = Approach(Boost, Boosting ? 1f : 0f, dt / boost.Rise);
            _powertrain.Boost = Boost * (boost.Torque - 1f);
        }
    }
}

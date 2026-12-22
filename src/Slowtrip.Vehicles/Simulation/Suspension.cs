using Slowtrip.Vehicles.Definitions;

namespace Slowtrip.Vehicles.Simulation;

/// <summary>Spring, damper and bump-stop forces, plus solid-axle kinematics. Allocation-free.</summary>
public static class Suspension
{
    public const float BumpStopStart = 0.9f; // Fraction of travel where the bump stop engages.
    private const float BumpStopFactor = 15f; // Bump-stop rate, in spring rates.
    private const float LeafFrictionVelocity = 0.03f; // m/s over which leaf friction builds up.

    /// <summary>
    /// Force pushing the body up at the spring seat, never pulling. <paramref name="compression"/> may
    /// exceed travel: the bump stop then takes over.
    /// </summary>
    public static float SpringForce(SuspensionDefinition s, float compression, float compressionRate)
    {
        var spring = s.Stiffness * MathF.Max(compression, 0f);
        var force = spring + (s.Damping * compressionRate);
        if (s.Spring == SpringKind.Leaf)
        {
            force += s.LeafFriction * spring * Math.Clamp(compressionRate / LeafFrictionVelocity, -1f, 1f);
        }

        var bump = compression - (BumpStopStart * s.Travel);
        if (bump > 0f)
        {
            force += BumpStopFactor * s.Stiffness * bump * (1f + (bump / s.Travel));
        }

        return MathF.Max(force, 0f);
    }

    /// <summary>
    /// Where a wheel nothing holds is after <paramref name="dt"/>: its spring pushes it from
    /// <paramref name="compression"/> towards <paramref name="droop"/> as fast as its damper lets it.
    /// </summary>
    public static float Fall(SuspensionDefinition s, float compression, float droop, float dt) =>
        droop + ((compression - droop) * s.Damping / (s.Damping + (s.Stiffness * dt)));

    /// <summary>
    /// Solid axle: compression a hanging wheel reaches when the other is at <paramref name="other"/>,
    /// i.e. where its spring reaches full extension. Negative: the wheel hangs past its own droop.
    /// <paramref name="springRatio"/> is spring track / wheel track.
    /// </summary>
    public static float SolidAxleDroop(float other, float springRatio) =>
        -other * (1f - springRatio) / (1f + springRatio);

    /// <summary>Solid axle: spring compressions at the two seats from the two wheel compressions.</summary>
    public static void SolidAxleSprings(float left, float right, float springRatio, out float springLeft, out float springRight)
    {
        var mean = (left + right) * 0.5f;
        var half = springRatio * (left - right) * 0.5f;
        springLeft = mean + half;
        springRight = mean - half;
    }
}

using Slowtrip.Vehicles.Definitions;

namespace Slowtrip.Vehicles.Simulation;

/// <summary>Spring, damper and bump-stop forces, plus solid-axle kinematics. Allocation-free.</summary>
public static class Suspension
{
    public const float BumpStopStart = 0.9f; // Fraction of travel where the bump stop engages.
    private const float BumpStopFactor = 15f; // Bump-stop rate, in spring rates.
    internal const float BogieDroopStop = 0.25f; // Fraction of travel a bogie's axle hangs below its unloaded height, the other one up.
    private const float FrictionVelocity = 0.03f; // m/s over which a spring's own friction builds up.

    /// <summary>
    /// Force pushing the body up at the spring seat, never pulling. <paramref name="compression"/> may
    /// exceed travel: the bump stop then takes over.
    /// </summary>
    public static float SpringForce(SuspensionDefinition s, float compression, float compressionRate) =>
        SpringForce(s, compression, compressionRate, compression);

    /// <summary>
    /// The same for a spring bent by <paramref name="flex"/> while its seat is at <paramref name="compression"/>.
    /// They differ on a bogie, whose pack rocks: it bends by the mean of its two ends (see <see cref="BogieFlex"/>).
    /// </summary>
    public static float SpringForce(SuspensionDefinition s, float compression, float compressionRate, float flex)
    {
        var spring = StaticForce(s, flex);
        var force = spring + (s.Damping * compressionRate) + (s.Friction * spring * Math.Clamp(compressionRate / FrictionVelocity, -1f, 1f));
        return MathF.Max(force + BumpStopForce(s, compression), 0f);
    }

    /// <summary>What the spring alone holds when bent by <paramref name="flex"/>, still.</summary>
    public static float StaticForce(SuspensionDefinition s, float flex)
    {
        var bent = MathF.Max(flex, 0f);
        var share = bent / s.Travel;
        return s.Stiffness * bent * (1f + (s.Progression * share * share));
    }

    /// <summary>How much the spring bends under <paramref name="load"/>: the inverse of <see cref="StaticForce"/>.</summary>
    public static float StaticFlex(SuspensionDefinition s, float load)
    {
        var flex = load / s.Stiffness;
        if (s.Progression > 0f)
        {
            for (var i = 0; i < 8; i++) // Newton, from above on a convex curve: it converges without overshooting.
            {
                var share = flex / s.Travel;
                flex -= (StaticForce(s, flex) - load) / (s.Stiffness * (1f + (3f * s.Progression * share * share)));
            }
        }

        return flex;
    }

    /// <summary>Part of <see cref="SpringForce(SuspensionDefinition, float, float)"/> that comes from the bump stop.</summary>
    public static float BumpStopForce(SuspensionDefinition s, float compression)
    {
        var bump = compression - (BumpStopStart * s.Travel);
        return bump > 0f ? BumpStopFactor * s.Stiffness * bump * (1f + (bump / s.Travel)) : 0f;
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

    /// <summary>How much a bogie's leaf pack bends, from the seat compressions at its two ends: rocking alone does not bend it.</summary>
    public static float BogieFlex(float end, float otherEnd) => (end + otherEnd) * 0.5f;

    /// <summary>
    /// Bogie: where a seat with no load goes when the pack's other end is at <paramref name="otherEnd"/>. The
    /// pack rocks and pushes it down, as far as its droop stop.
    /// </summary>
    public static float BogieDroop(SuspensionDefinition s, float otherEnd) =>
        -Math.Clamp(otherEnd, 0f, BogieDroopStop * s.Travel);

    /// <summary>Beam axle: compression of a hanging wheel whose seat hangs at <paramref name="seat"/>, the other wheel at <paramref name="other"/>.</summary>
    public static float BeamDroop(float other, float springRatio, float seat) =>
        SolidAxleDroop(other, springRatio) + (2f * seat / (1f + springRatio));

    /// <summary>
    /// Beam axle: what its anti-roll bar pushes up at the left seat and pulls down at the right one. Clamped to the beam, it
    /// does pull, unlike the springs: it holds the body until the axle itself lifts a wheel, all the load on the other.
    /// </summary>
    /// <param name="asked">What the bar's twist gives.</param>
    /// <param name="total">Load on the axle, N.</param>
    /// <param name="difference">Load of the left wheel less the right one's without the bar.</param>
    /// <param name="springRatio">Spring track / wheel track.</param>
    public static float BeamAntiRoll(float asked, float total, float difference, float springRatio)
    {
        var most = MathF.Max(total - difference, 0f) / (2f * springRatio);
        var least = MathF.Min(-total - difference, 0f) / (2f * springRatio);
        return Math.Clamp(asked, least, most);
    }

    /// <summary>
    /// Oscillating axle: compression of a hanging wheel, the other one at <paramref name="other"/>. The beam rocks about its middle, which stays where
    /// it is, up to its stop.
    /// </summary>
    public static float SwingDroop(SuspensionDefinition s, float track, float other) => MathF.Max(-other, other - s.SwingTravel(track));

    /// <summary>
    /// Oscillating axle: what a stop pushes up at the left one and holds down at the right one, before <see cref="BeamAntiRoll"/> keeps it to what the
    /// load allows. Nothing while it rocks freely; on one wheel, all that the load on it asks for.
    /// </summary>
    /// <param name="asked">On a stop: load of the left wheel less the right one's that the tires ask for, beyond what is there without it, N.</param>
    public static float SwingStop(bool stopped, float asked, float springRatio, bool leftTouches, bool rightTouches) =>
        leftTouches != rightTouches ? (leftTouches ? float.MaxValue : float.MinValue)
        : stopped ? asked / (2f * springRatio) : 0f;

    /// <summary>Solid axle: spring compressions at the two seats from the two wheel compressions.</summary>
    public static void SolidAxleSprings(float left, float right, float springRatio, out float springLeft, out float springRight)
    {
        var mean = (left + right) * 0.5f;
        var half = springRatio * (left - right) * 0.5f;
        springLeft = mean + half;
        springRight = mean - half;
    }
}

using System.Numerics;
using Slowtrip.Physics;
using Slowtrip.Sim.Terrain;
using Slowtrip.Vehicles.Definitions;

namespace Slowtrip.Vehicles.Simulation;

/// <summary>
/// What one tire meets and how it gives, along the suspension axis. One height, where the unsquashed
/// tire first touches: it is continuous over any ground, so the wheel never jumps. How firm the ground
/// is there depends on how much of the patch it fills: <see cref="Gap"/>, eased from step to step.
/// Heights are hub positions in metres of suspension compression.
/// </summary>
public struct TireContact
{
    /// <summary>Hub position at which the unsquashed tire just touches; negative infinity when there is nothing.</summary>
    public float Height;

    public Vector3 Point;

    /// <summary>Eased like <see cref="Gap"/>: which of two equal contacts the sweep reports is a toss-up.</summary>
    public Vector3 Normal;

    public SurfaceKind Surface;

    /// <summary>What it belongs to, null for the static world.</summary>
    public Platform? Platform;

    /// <summary>Upward part of <see cref="Normal"/>: the tire squashes along the normal, the hub moves along the suspension.</summary>
    public float Up;

    /// <summary>How much further the hub comes down before the whole patch carries, m: 0 on even ground, large on a lone edge.</summary>
    public float Gap;

    /// <summary>Spring rate of the whole patch, N/m.</summary>
    public float Rate;

    /// <summary>Spring rate of an edge alone, N/m, along its normal. Part of <see cref="Rate"/>.</summary>
    public float EdgeRate;

    /// <summary>N·s/m.</summary>
    public float Damping;

    /// <summary>Squash at which the rim meets the ground, m: rigid past it.</summary>
    public float RimDeflection;

    /// <summary>The same on an edge, m: further where the edge is beside the wheel, and stops it rather than lifts it.</summary>
    public float EdgeRimDeflection;

    /// <summary>Upward push of the tread rubbing up a wall or a lip, N.</summary>
    public float Climb;

    /// <summary>Squash at the last step, m.</summary>
    public float PreviousDeflection;

    public readonly bool Touches => Height > float.NegativeInfinity;

    /// <summary>
    /// Highest the rim, rigid, can have been pushed since the last step: as far as the wheel closed on the
    /// ground. The sweep may find ground much higher all at once (the top of a rock the wheel is
    /// beside): putting the hub there would throw the vehicle in the air.
    /// </summary>
    public float RimReach;

    /// <summary>Hub position at which the rim meets the ground.</summary>
    public readonly float Lowest => MathF.Min(MathF.Max(Height - (EdgeRimDeflection / Up), Height - Gap - RimDeflection), RimReach);

    public readonly float Squash(float hub) => MathF.Max(EdgeSquash(hub), PatchSquash(hub));

    private readonly float EdgeSquash(float hub) => MathF.Max(Height - hub, 0f) * Up;

    private readonly float PatchSquash(float hub) => MathF.Max(Height - Gap - hub, 0f);

    /// <summary>Tire's push on the hub along the suspension, N.</summary>
    public readonly float Force(float hub, float dt)
    {
        var edge = EdgeSquash(hub);
        var patch = PatchSquash(hub);
        var spring = (EdgeRate * edge * Up) + ((Rate - EdgeRate) * patch);
        var damping = Damping * (MathF.Max(edge, patch) - PreviousDeflection) / dt * (patch >= edge ? 1f : Up);
        return MathF.Max(spring + damping + Climb, 0f);
    }

    /// <summary>
    /// Hub position where the suspension and the tire push equally: the wheel is taken as massless.
    /// Both are evaluated at the end of the step (implicit), so the pair is stable at any stiffness,
    /// and a sudden bump squashes the tire within the same step instead of hitting the damper first.
    /// The suspension rises with compression and the tire falls: one root, bracketed.
    /// </summary>
    /// <param name="previousHub">Hub position at the last step.</param>
    /// <param name="offset">Load the rest of the axle adds to this wheel (anti-roll, weight transfer), N.</param>
    public readonly float Balance(SuspensionDefinition s, float previousHub, float offset, float dt)
    {
        var low = Lowest;
        var high = Height;
        if (Excess(s, low, previousHub, offset, dt) >= 0f)
        {
            return low; // On the rim: the suspension takes the rest.
        }

        // Illinois: false position that halves a stagnant end. Exact at once where both are linear.
        var atLow = Excess(s, low, previousHub, offset, dt);
        var atHigh = Excess(s, high, previousHub, offset, dt);
        if (atHigh <= 0f)
        {
            return high; // The spring does not push the wheel down hard enough to squash anything.
        }

        var hub = high;
        var side = 0;
        for (var i = 0; i < MaxIterations; i++)
        {
            hub = ((low * atHigh) - (high * atLow)) / (atHigh - atLow);
            var at = Excess(s, hub, previousHub, offset, dt);
            if (MathF.Abs(at) < Tolerance || high - low < 1e-6f)
            {
                break;
            }

            if (at > 0f)
            {
                high = hub;
                atHigh = at;
                atLow *= side == 1 ? 0.5f : 1f;
                side = 1;
            }
            else
            {
                low = hub;
                atLow = at;
                atHigh *= side == -1 ? 0.5f : 1f;
                side = -1;
            }
        }

        return hub;
    }

    private const int MaxIterations = 16;
    private const float Tolerance = 0.5f; // N.

    /// <summary>Suspension push minus tire push with the hub at <paramref name="hub"/>, N.</summary>
    private readonly float Excess(SuspensionDefinition s, float hub, float previousHub, float offset, float dt)
    {
        var rate = (MathF.Min(hub, s.Travel) - MathF.Min(previousHub, s.Travel)) / dt;
        var spring = Suspension.SpringForce(s, hub, rate) + offset + (s.AntiRoll * (hub - previousHub));
        return MathF.Max(spring, 0f) - Force(hub, dt);
    }
}

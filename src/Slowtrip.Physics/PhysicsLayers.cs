using JoltPhysicsSharp;

namespace Slowtrip.Physics;

/// <summary>Object and broad-phase layers. Static never collides with static.</summary>
public static class PhysicsLayers
{
    /// <summary>Terrain and other immovable geometry.</summary>
    public static readonly ObjectLayer Static = new(0);

    /// <summary>Dynamic bodies: vehicle chassis, props.</summary>
    public static readonly ObjectLayer Moving = new(1);

    public const uint ObjectLayerCount = 2;

    internal static readonly BroadPhaseLayer StaticBroadPhase = new(0);
    internal static readonly BroadPhaseLayer MovingBroadPhase = new(1);

    internal const uint BroadPhaseLayerCount = 2;
}

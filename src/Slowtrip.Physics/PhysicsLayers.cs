using JoltPhysicsSharp;

namespace Slowtrip.Physics;

/// <summary>Object and broad-phase layers. Static never collides with static.</summary>
public static class PhysicsLayers
{
    /// <summary>Terrain and other immovable geometry.</summary>
    public static readonly ObjectLayer Static = new(0);

    /// <summary>Dynamic bodies: vehicle chassis.</summary>
    public static readonly ObjectLayer Moving = new(1);

    /// <summary>Loose props (cones): hit by everything, wheel proxies included.</summary>
    public static readonly ObjectLayer Props = new(2);

    /// <summary>
    /// Kinematic stand-ins of a vehicle's wheels (wheels are rays): they push loose props, and
    /// touch nothing else.
    /// </summary>
    public static readonly ObjectLayer WheelProxies = new(3);

    /// <summary>Ground carried by a moving body (<see cref="Platform"/>): collides with nothing, only met by casts that ask for it.</summary>
    public static readonly ObjectLayer Platforms = new(4);

    public const uint ObjectLayerCount = 5;

    internal static readonly BroadPhaseLayer StaticBroadPhase = new(0);
    internal static readonly BroadPhaseLayer MovingBroadPhase = new(1);

    internal const uint BroadPhaseLayerCount = 2;
}

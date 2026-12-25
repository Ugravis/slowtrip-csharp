using System.Numerics;
using Slowtrip.Physics;
using Slowtrip.Sim.Terrain;

namespace Slowtrip.Vehicles.Simulation;

/// <summary>Constant per-wheel geometry, derived once from the definition. Vehicle space.</summary>
public readonly struct WheelLayout
{
    /// <summary>Wheel centre at full bump: the top of the suspension ray.</summary>
    public Vector3 Mount { get; init; }

    /// <summary>-1 left, +1 right.</summary>
    public float Side { get; init; }

    public int Axle { get; init; }

    /// <summary>Ray length: travel, extra droop (solid axles articulate past their spring droop), radius.</summary>
    public float Reach { get; init; }

    /// <summary>Most negative compression the wheel can hang to.</summary>
    public float MinCompression { get; init; }

    /// <summary>Compression under static load: nominal ride height.</summary>
    public float StaticCompression { get; init; }

    /// <summary>Normal load on the tire when the vehicle stands level, N.</summary>
    public float StaticLoad { get; init; }

    /// <summary>Tire spring rate at the reference pressure, N/m: <see cref="StaticLoad"/> over the rated deflection.</summary>
    public float TireRate { get; init; }

    /// <summary>Tire deflection at which the rim meets the ground, m: the contact turns rigid there.</summary>
    public float RimDeflection { get; init; }
}

/// <summary>Mutable state of one wheel, updated every step.</summary>
public struct WheelState
{
    /// <summary>Wheel travel from full droop: 0 at droop, travel at full bump; negative on an articulating solid axle.</summary>
    public float Compression;

    /// <summary><see cref="Compression"/> at the last step.</summary>
    public float PreviousCompression;

    /// <summary>Compression of this wheel's spring (at the spring seat for a solid axle).</summary>
    public float SpringCompression;

    public float PreviousSpringCompression;

    /// <summary>What the bump stop of this wheel's spring pushes with, N: 0 until the suspension bottoms out.</summary>
    public float BumpForce;

    public bool InContact;

    public Vector3 ContactPoint;

    public Vector3 ContactNormal;

    /// <summary>Normal load on the tire, N.</summary>
    public float Load;

    /// <summary>What the tire would carry more if nothing under the axle held it up, N.</summary>
    public float Relief;

    /// <summary>Spin rate, rad/s; positive rolls forwards.</summary>
    public float AngularVelocity;

    /// <summary>Accumulated spin, radians.</summary>
    public float SpinAngle;

    /// <summary>Steering angle, radians; positive turns right.</summary>
    public float Steer;

    /// <summary>Tilt about the vehicle's forward axis, radians (solid axles), positive when the right side is higher.</summary>
    public float Camber;

    /// <summary>Contact patch deflections (static friction at low speed), meters.</summary>
    public float DeflectionX;

    public float DeflectionY;

    /// <summary>Longitudinal slip velocity, m/s (wheel surface minus ground). Diagnostic.</summary>
    public float SlipVelocity;

    /// <summary>How far the tire is squashed towards its hub, m: 0 unloaded, up to the rim contact.</summary>
    public float TireDeflection;

    /// <summary>How far the ground is from filling the contact patch, m (see <see cref="TireContact.Gap"/>).</summary>
    public float TireGap;

    /// <summary>Hub position along the suspension that balances spring and tire, m of compression: past the travel on the bump stop.</summary>
    public float HubCompression;

    /// <summary>Speed of <see cref="HubCompression"/> at the last step, m/s.</summary>
    public float HubRate;

    /// <summary>Whether the tire bears mostly on an edge (a rock, a step's lip) rather than on the ground under the hub.</summary>
    public bool OnEdge;

    /// <summary>Kind of ground under the contact.</summary>
    public SurfaceKind Surface;

    /// <summary>What the contact is on when it is not the static world: the floor or a ramp of a trailer.</summary>
    public Platform? Platform;

    /// <summary>The same for the face the tire is against.</summary>
    public Platform? WallPlatform;

    /// <summary>A face too steep to ride on (a tall step) against the tire, if any: its normal, zero when none.</summary>
    public Vector3 WallNormal;

    public Vector3 WallPoint;

    /// <summary>How far the hub stands above it, m, when it is only a lip the wheel is climbing, else 0.</summary>
    public float WallRise;

    /// <summary>Upward push of the tread rubbing against that wall, N; negative downwards.</summary>
    public float Climb;

    /// <summary>How far the tire is squashed against that wall, m, up to the rim.</summary>
    public float WallSquash;
}

/// <summary>Wheel pose for rendering, in vehicle space.</summary>
public struct WheelPose
{
    public Vector3 Center;
    public float Steer;
    public float Spin;
    public float Camber;
    public float SpringCompression;

    /// <summary>Normal load on the tire, N.</summary>
    public float Load;

    public bool InContact;
}

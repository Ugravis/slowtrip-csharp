using System.Numerics;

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
}

/// <summary>Mutable state of one wheel, updated every step.</summary>
public struct WheelState
{
    /// <summary>Wheel travel from full droop: 0 at droop, travel at full bump; negative on an articulating solid axle.</summary>
    public float Compression;

    /// <summary>Compression of this wheel's spring (at the spring seat for a solid axle).</summary>
    public float SpringCompression;

    public float PreviousSpringCompression;

    public bool InContact;

    public Vector3 ContactPoint;

    public Vector3 ContactNormal;

    /// <summary>Normal load on the tire, N.</summary>
    public float Load;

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

using System.Numerics;
using Slowtrip.Vehicles.Definitions;

namespace Slowtrip.Vehicles.Display;

/// <summary>Where the steering wheel is, and where hands hold it: at nine and three o'clock at rest (<see cref="SteeringMotion"/> moves them).</summary>
public static class SteeringGrip
{
    /// <summary>Farthest a hand goes up the rim from its rest, radians: near the top, so the hands never cross.</summary>
    public const float MaxUp = 85f * Rad;

    /// <summary>Farthest it goes down, clear of the thighs.</summary>
    public const float MaxDown = 40f * Rad;

    private const float Lift = 0.05f; // m off the rim at most, on the way to a new grip.
    private const float Rad = MathF.PI / 180f;

    /// <summary>Half the height of a <see cref="SteeringWheelShape.Flattened"/> wheel, as a share of its radius.</summary>
    private const float FlatShare = 0.72f;

    /// <summary>
    /// Wheel at rest to vehicle space: X right, Y up along the rim's plane, Z towards the driver, origin at its
    /// centre. Turned by an angle: <c>Matrix4x4.CreateRotationZ(-angle)</c> first.
    /// </summary>
    public static Matrix4x4 WheelToVehicle(DriverDefinition driver)
    {
        var wheel = driver.Wheel;
        return Matrix4x4.CreateRotationX(-wheel.Tilt * Rad) * Matrix4x4.CreateTranslation(-driver.Offset, wheel.Height, -wheel.Forward);
    }

    /// <summary>Middle of the rim at <paramref name="angle"/> clockwise from its top, in the wheel's plane.</summary>
    public static Vector3 Rim(SteeringWheelDefinition wheel, float angle)
    {
        var (sin, cos) = MathF.SinCos(angle);
        var flat = wheel.Shape == SteeringWheelShape.Flattened ? FlatShare : 1f;
        return new Vector3(sin, Math.Clamp(cos, -flat, flat), 0f) * wheel.Radius;
    }

    /// <summary>Middle of a hand in vehicle space. <paramref name="side"/>: -1 left, 1 right.</summary>
    /// <param name="wheelAngle">Turn of the wheel, radians; positive clockwise for the driver.</param>
    public static Vector3 Hand(DriverDefinition driver, float wheelAngle, HandPose hand, float side)
    {
        var angle = (side * MathF.PI * 0.5f) + hand.Turn; // Clockwise from the vertical.
        var onRim = Vector3.Transform(Rim(driver.Wheel, angle - wheelAngle), Matrix4x4.CreateRotationZ(-wheelAngle));
        onRim.Z += hand.Lift * Lift;
        return Vector3.Transform(onRim, WheelToVehicle(driver));
    }
}

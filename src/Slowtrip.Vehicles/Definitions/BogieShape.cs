using System.Numerics;

namespace Slowtrip.Vehicles.Definitions;

/// <summary>Sizes of a <see cref="SuspensionKind.WheelBogie"/>: a case across the frame, and on each side a beam inside of its two wheels, with the gears that drive them. They collide and show as they are.</summary>
public static class BogieShape
{
    public const float CaseRadius = 0.17f;
    public const float BeamHalfHeight = 0.14f;
    public const float BeamHalfWidth = 0.075f;

    private const float Gap = 0.1f; // To the wheels: room for the tires, and for the guides of the tracks.
    private const float PastHubs = 0.12f;

    /// <summary>Middle of the bogie of an axle, where its beams pivot, in vehicle space.</summary>
    public static Vector3 Pivot(VehicleDefinition d, int axle) => new(0f, d.Axles[axle].Wheel.Radius, -d.SupportForward(axle));

    /// <summary>From the centreline to the middle of a beam.</summary>
    public static float BeamOffset(AxleDefinition axle) => ((axle.Track - axle.Wheel.Width) * 0.5f) - Gap - BeamHalfWidth;

    public static Vector3 BeamHalf(VehicleDefinition d, int axle) => new(BeamHalfWidth, BeamHalfHeight, (d.BogieSpan(axle) * 0.5f) + PastHubs);
}

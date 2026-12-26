namespace Slowtrip.Vehicles.Definitions;

/// <summary>
/// Liquid at rest in an oval tank lying along a vehicle, from the share of the volume it takes. The tank is a circle flattened to fit a
/// box: shares of heights and areas are those of the circle.
/// </summary>
public static class OvalTank
{
    /// <summary>Volume of the tank over that of the box around it.</summary>
    public const float ShareOfBox = MathF.PI * 0.25f;

    /// <summary>Depth of the liquid, as a share of the tank's height.</summary>
    public static float Level(float volumeShare) => (1f - MathF.Cos(SurfaceAngle(volumeShare))) * 0.5f;

    /// <summary>Height of the liquid's centre of mass over the bottom, as a share of the tank's height.</summary>
    public static float CenterOfMass(float volumeShare)
    {
        var angle = SurfaceAngle(volumeShare);
        var (sin, cos) = MathF.SinCos(angle);
        var area = angle - (sin * cos);
        return area > 1e-4f ? (1f - (2f / 3f * sin * sin * sin / area)) * 0.5f : 0f;
    }

    /// <summary>Half the angle the wetted wall spans seen from the tank's axis, radians: found by halves.</summary>
    private static float SurfaceAngle(float volumeShare)
    {
        var low = 0f;
        var high = MathF.PI;
        for (var i = 0; i < 24; i++)
        {
            var angle = (low + high) * 0.5f;
            var (sin, cos) = MathF.SinCos(angle);
            (low, high) = (angle - (sin * cos)) / MathF.PI < volumeShare ? (angle, high) : (low, angle);
        }

        return (low + high) * 0.5f;
    }
}

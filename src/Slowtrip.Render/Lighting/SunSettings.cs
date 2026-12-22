using System.Numerics;

namespace Slowtrip.Render.Lighting;

/// <summary>
/// The sun and the ambient sky light, both plain shader constants: no cost. There are no cast shadows;
/// "shade" is the side of things turned away from the sun, lit by <see cref="Ambient"/> and the sun's
/// wrap-around share (half-Lambert).
/// </summary>
public sealed class SunSettings
{
    /// <summary>Heading towards the sun degrees from +Z towards +X.</summary>
    public float Azimuth { get; set; } = 233f;

    /// <summary>Degrees above the horizon.</summary>
    public float Elevation { get; set; } = 60f;

    public float Intensity { get; set; } = 0.6f;

    /// <summary>Sky light reaching every face, sunlit or not.</summary>
    public float Ambient { get; set; } = 0.65f;

    /// <summary>Unit vector towards the sun.</summary>
    public Vector3 Direction
    {
        get
        {
            var (sinHeading, cosHeading) = MathF.SinCos(Azimuth * MathF.PI / 180f);
            var (sin, cos) = MathF.SinCos(Elevation * MathF.PI / 180f);
            return new Vector3(sinHeading * cos, sin, cosHeading * cos);
        }
    }
}

using System.Numerics;

namespace Slowtrip.Vehicles.Definitions;

/// <summary>Where the vehicle carries goods: a box, whose size gives the volume it holds, and the weight it takes.</summary>
public sealed record CargoDefinition
{
    /// <summary>Most goods it carries, kg.</summary>
    public required int MaxWeight { get; init; }

    public required float Length { get; init; }

    public required float Width { get; init; }

    /// <summary>Height of its floor above the ground.</summary>
    public required float Bottom { get; init; }

    /// <summary>Height of its top above the ground.</summary>
    public required float Top { get; init; }

    /// <summary>Distance of its centre ahead of the origin (negative behind).</summary>
    public required float Forward { get; init; }

    /// <summary>Sideways offset of its centre, positive to the right.</summary>
    public float Offset { get; init; }

    /// <summary>Most goods it carries, litres.</summary>
    public int MaxVolume => (int)MathF.Round(Length * Width * (Top - Bottom) * 1000f);

    /// <summary>Its centre, in vehicle space.</summary>
    public Vector3 Center => new(Offset, (Bottom + Top) * 0.5f, -Forward);

    public Vector3 HalfExtents => new(Width * 0.5f, (Top - Bottom) * 0.5f, Length * 0.5f);

    /// <summary>The goods inside when it is filled up to <paramref name="share"/> of its volume (0..1): they lie on its floor.</summary>
    public (Vector3 Center, Vector3 HalfExtents) Filled(float share)
    {
        var height = (Top - Bottom) * share;
        return (Center with { Y = Bottom + (height * 0.5f) }, HalfExtents with { Y = height * 0.5f });
    }
}

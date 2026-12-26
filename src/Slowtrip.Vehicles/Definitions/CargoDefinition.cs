using System.Numerics;
using Slowtrip.Sim.Cargo;

namespace Slowtrip.Vehicles.Definitions;

/// <summary>Where the vehicle carries goods: a box, whose size gives the volume it holds, and the weight it takes.</summary>
public sealed record CargoDefinition
{
    /// <summary>Carries nothing.</summary>
    public static readonly CargoDefinition None = new() { MaxWeight = 0, Length = 0f, Width = 0f, Bottom = 0f, Top = 0f, Forward = 0f };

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

    /// <summary>It is an oval tank (<see cref="OvalTank"/>) as large as the box, for this liquid only; null for a box of goods.</summary>
    public CargoKind? Liquid { get; init; }

    /// <summary>Tanks only: what is on board at the start, L.</summary>
    public int Litres { get; init; }

    /// <summary>Most goods it carries, litres.</summary>
    public int MaxVolume => (int)MathF.Round(Length * Width * (Top - Bottom) * 1000f * (Liquid != null ? OvalTank.ShareOfBox : 1f));

    /// <summary>Its centre, in vehicle space.</summary>
    public Vector3 Center => new(Offset, (Bottom + Top) * 0.5f, -Forward);

    public Vector3 HalfExtents => new(Width * 0.5f, (Top - Bottom) * 0.5f, Length * 0.5f);

    /// <summary>The goods inside when it is filled up to <paramref name="share"/> of its volume (0..1): they lie on its floor. The centre is that of their mass.</summary>
    public (Vector3 Center, Vector3 HalfExtents) Filled(float share)
    {
        if (Liquid != null)
        {
            var tank = Top - Bottom;
            return (Center with { Y = Bottom + (tank * OvalTank.CenterOfMass(share)) }, HalfExtents with { Y = tank * OvalTank.Level(share) * 0.5f });
        }

        var height = (Top - Bottom) * share;
        return (Center with { Y = Bottom + (height * 0.5f) }, HalfExtents with { Y = height * 0.5f });
    }
}

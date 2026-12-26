using System.Numerics;

namespace Slowtrip.Vehicles.Definitions;

/// <summary>Fuel system: what the engine burns, and the tanks it comes from. Rates are those of the real engine (see <see cref="Simulation.FuelConsumption.Pace"/>).</summary>
public sealed record FuelDefinition
{
    /// <summary>That of a trailer.</summary>
    public static readonly FuelDefinition None = new() { Capacity = 0f, IdleRate = 0f, PerKilowattHour = 0f, Tanks = [], Filler = new() { Offset = 0f, Height = 0f, Forward = 0f } };

    /// <summary>Usable fuel of all the tanks together, litres.</summary>
    public required float Capacity { get; init; }

    /// <summary>Burnt by the engine idling, litres per hour.</summary>
    public required float IdleRate { get; init; }

    /// <summary>Burnt per unit of work at the crankshaft, litres per kWh: about 0.25 for a diesel, 0.35 for a petrol engine.</summary>
    public required float PerKilowattHour { get; init; }

    /// <summary>At least one.</summary>
    public required FuelTankDefinition[] Tanks { get; init; }

    /// <summary>Where the vehicle is filled from, on the body. Several tanks share it.</summary>
    public required FuelFillerDefinition Filler { get; init; }

    /// <summary>Where the filler's neck enters the tank nearest to it, in vehicle space.</summary>
    public Vector3 NeckEnd
    {
        get
        {
            var from = Filler.Position;
            var best = Tanks[0].ClosestPoint(from);
            foreach (var tank in Tanks)
            {
                var point = tank.ClosestPoint(from);
                if (Vector3.DistanceSquared(point, from) < Vector3.DistanceSquared(best, from))
                {
                    best = point;
                }
            }

            return best;
        }
    }

    /// <summary>Volume of the tanks' shapes, litres: a little more than <see cref="Capacity"/> (walls, air).</summary>
    public float ShapeVolume
    {
        get
        {
            var volume = 0f;
            foreach (var tank in Tanks)
            {
                volume += tank.Volume;
            }

            return volume;
        }
    }
}

public enum FuelTankShape
{
    Box,

    /// <summary>Lying along the vehicle, as wide as it is high.</summary>
    Cylinder,
}

/// <summary>One tank, at ride height.</summary>
public sealed record FuelTankDefinition
{
    public FuelTankShape Shape { get; set; } = FuelTankShape.Box;

    /// <summary>Distance of the centre from the centreline, positive on the right.</summary>
    public float Offset { get; init; }

    /// <summary>Height of the centre above the ground.</summary>
    public required float Height { get; init; }

    /// <summary>Distance of the centre ahead of the origin (negative behind).</summary>
    public required float Forward { get; init; }

    /// <summary>Size along the vehicle.</summary>
    public required float Length { get; init; }

    /// <summary>Size across the vehicle; the diameter of a cylinder.</summary>
    public required float Width { get; init; }

    /// <summary>Size upwards; ignored for a cylinder.</summary>
    public float Thickness { get; init; }

    /// <summary>Centre in vehicle space (X right, Y up, -Z forward).</summary>
    public Vector3 Position => new(Offset, Height, -Forward);

    /// <summary>Half sizes in vehicle space.</summary>
    public Vector3 HalfExtents => new Vector3(Width, Shape == FuelTankShape.Cylinder ? Width : Thickness, Length) * 0.5f;

    /// <summary>Litres.</summary>
    public float Volume => 1000f * Length * Width * (Shape == FuelTankShape.Cylinder ? MathF.PI * 0.25f * Width : Thickness);

    /// <summary>Point of the tank closest to <paramref name="point"/>, in vehicle space.</summary>
    public Vector3 ClosestPoint(Vector3 point)
    {
        var half = HalfExtents;
        var local = point - Position;
        if (Shape != FuelTankShape.Cylinder)
        {
            return Position + Vector3.Clamp(local, -half, half);
        }

        var across = new Vector2(local.X, local.Y);
        across *= MathF.Min(1f, half.X / MathF.Max(across.Length(), 1e-6f));
        return Position + new Vector3(across, Math.Clamp(local.Z, -half.Z, half.Z));
    }

    /// <summary>Depth of fuel in the tank, in meters, when it fills <paramref name="share"/> (0..1) of its volume.</summary>
    public float FuelHeight(float share)
    {
        share = Math.Clamp(share, 0f, 1f);
        var height = 2f * HalfExtents.Y;
        if (Shape != FuelTankShape.Cylinder)
        {
            return share * height;
        }

        // Share of a disc below a level, by bisection on the half angle of its surface: a - sin a cos a = pi share.
        float low = 0f, high = MathF.PI;
        for (var i = 0; i < 16; i++)
        {
            var a = (low + high) * 0.5f;
            var (sin, cos) = MathF.SinCos(a);
            if (a - (sin * cos) < MathF.PI * share)
            {
                low = a;
            }
            else
            {
                high = a;
            }
        }

        return height * 0.5f * (1f - MathF.Cos((low + high) * 0.5f));
    }
}

/// <summary>Fuel flap on the lower body: on a side, or on top. Same axes as the tanks.</summary>
public sealed record FuelFillerDefinition
{
    /// <summary>Edge of the square flap.</summary>
    public const float Size = 0.17f;

    private const float HalfDepth = 0.012f;

    /// <summary>How far a flap may lie from the body's surface.</summary>
    private const float Tolerance = 0.011f;

    public required float Offset { get; init; }

    public required float Height { get; init; }

    public required float Forward { get; init; }

    /// <summary>Centre in vehicle space (X right, Y up, -Z forward).</summary>
    public Vector3 Position => new(Offset, Height, -Forward);

    /// <summary>Lies flat on top of the lower body (a bonnet); else upright on a side.</summary>
    public bool IsOnTop(ChassisDefinition chassis) => MathF.Abs(Height - chassis.BeltHeight) < Tolerance;

    /// <summary>Half sizes of the flap, thin across the face of the body it lies on.</summary>
    public Vector3 HalfExtents(ChassisDefinition chassis) => IsOnTop(chassis)
        ? new Vector3(Size * 0.5f, HalfDepth, Size * 0.5f)
        : new Vector3(HalfDepth, Size * 0.5f, Size * 0.5f);

    /// <summary>Upright on a side.</summary>
    public bool IsOnSide(ChassisDefinition chassis) => MathF.Abs(MathF.Abs(Offset) - (chassis.Width * 0.5f)) < Tolerance;
}

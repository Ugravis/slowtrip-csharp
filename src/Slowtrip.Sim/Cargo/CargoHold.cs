namespace Slowtrip.Sim.Cargo;

/// <summary>What a vehicle carries, within a volume and a weight: the first one reached stops the loading. Allocation-free once created.</summary>
/// <param name="maxVolume">In litres.</param>
/// <param name="maxWeight">In kg.</param>
/// <param name="only">A tank, for this liquid and nothing else; null for goods.</param>
public sealed class CargoHold(int maxVolume, int maxWeight, CargoKind? only = null)
{
    public int MaxVolume { get; } = maxVolume;

    public int MaxWeight { get; } = maxWeight;

    /// <summary>The one kind a tank takes; null for a hold that takes goods.</summary>
    public CargoKind? Only { get; } = only;

    public CargoStock Contents { get; } = new();

    /// <summary>Share of the volume taken, 0..1.</summary>
    public float VolumeShare => MaxVolume > 0 ? (float)Contents.Volume / MaxVolume : 0f;

    /// <summary>Share of the weight taken, 0..1.</summary>
    public float WeightShare => MaxWeight > 0 ? (float)Contents.Weight / MaxWeight : 0f;

    /// <summary>How full it is, 0..1: the larger of both shares.</summary>
    public float Level => MathF.Max(VolumeShare, WeightShare);

    /// <summary>No room left for even the smallest unit.</summary>
    public bool VolumeFull => MaxVolume - Contents.Volume < (Only is { } kind ? CargoCatalog.Of(kind).Volume : CargoCatalog.SmallestVolume);

    /// <summary>No weight left for even the lightest unit.</summary>
    public bool WeightFull => MaxWeight - Contents.Weight < (Only is { } kind ? CargoCatalog.Of(kind).Weight : CargoCatalog.LightestWeight);

    /// <summary>Whether that kind goes in at all, full or not.</summary>
    public bool Takes(CargoKind kind) => Only is { } own ? kind == own : !CargoCatalog.IsBulk(kind);

    /// <summary>Units of a kind that still fit on top of the contents.</summary>
    public int Room(CargoKind kind)
    {
        if (!Takes(kind))
        {
            return 0;
        }

        var spec = CargoCatalog.Of(kind);
        var byVolume = (MaxVolume - Contents.Volume) / spec.Volume;
        var byWeight = (MaxWeight - Contents.Weight) / spec.Weight;
        return Math.Max(Math.Min(byVolume, byWeight), 0);
    }

    /// <summary>
    /// Dev tool: replaces the contents with water and bedding, dense and light, so that volume and weight both come to
    /// about <paramref name="level"/> (0..1) of their limits, never over. A tank: with its liquid.
    /// </summary>
    public void FillTo(float level)
    {
        level = Math.Clamp(level, 0f, 1f);
        if (Only is { } liquid)
        {
            Contents.Clear();
            Contents[liquid] = (int)(level * Room(liquid));
            return;
        }

        var (volume, weight) = (level * MaxVolume, level * MaxWeight);
        var water = CargoCatalog.Of(CargoKind.WaterCan);
        var bedding = CargoCatalog.Of(CargoKind.Bedding);

        // Units of each giving that volume and weight: two equations, two unknowns.
        float determinant = (water.Weight * bedding.Volume) - (water.Volume * bedding.Weight);
        var cans = ((weight * bedding.Volume) - (volume * bedding.Weight)) / determinant;
        var beds = ((volume * water.Weight) - (weight * water.Volume)) / determinant;
        Contents.Clear();
        Contents[CargoKind.WaterCan] = Math.Clamp((int)cans, 0, Room(CargoKind.WaterCan));
        Contents[CargoKind.Bedding] = Math.Clamp((int)beds, 0, Room(CargoKind.Bedding));
        if (level >= 1f)
        {
            Contents[CargoKind.WaterCan] += Room(CargoKind.WaterCan);
            Contents[CargoKind.Bedding] += Room(CargoKind.Bedding);
        }
    }
}

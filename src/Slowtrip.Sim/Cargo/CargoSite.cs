namespace Slowtrip.Sim.Cargo;

/// <summary>A place's goods at the start, and what else it takes in.</summary>
/// <param name="Goods">Its own: it takes them back too. So many units, or <see cref="Unlimited"/>.</param>
/// <param name="Wanted">Delivered from elsewhere. Anything in neither list is refused.</param>
public sealed record CargoSiteDefinition((CargoKind Kind, int Units)[] Goods, CargoKind[] Wanted)
{
    /// <summary>As units of a good: the site never runs out of it.</summary>
    public const int Unlimited = -1;

    /// <summary>Where expeditions get their supplies; takes back what they bring home.</summary>
    public static readonly CargoSiteDefinition Depot = new(
        [
            (CargoKind.FoodCrate, Unlimited), (CargoKind.WaterCan, Unlimited), (CargoKind.GasBottle, Unlimited), (CargoKind.Bedding, Unlimited),
            (CargoKind.Tent, Unlimited), (CargoKind.Generator, Unlimited), (CargoKind.SupplyPallet, Unlimited), (CargoKind.SpareParts, Unlimited),
        ],
        [CargoKind.RockSamples]);

    /// <summary>An expedition's base camp: takes supplies, but has no workshop for spare parts, and gives rock samples.</summary>
    public static readonly CargoSiteDefinition Camp = new(
        [(CargoKind.RockSamples, Unlimited)],
        [
            CargoKind.FoodCrate, CargoKind.WaterCan, CargoKind.GasBottle, CargoKind.Bedding,
            CargoKind.Tent, CargoKind.Generator, CargoKind.SupplyPallet,
        ]);
}

/// <summary>Goods stored at a loading or delivery site, which has room for any number. Allocation-free once created.</summary>
public sealed class CargoSite
{
    private readonly CargoSiteDefinition _definition;

    public CargoSite(CargoSiteDefinition definition)
    {
        _definition = definition;
        Reset();
    }

    /// <summary>Goods it can run out of: those it has without limit are not counted.</summary>
    public CargoStock Stock { get; } = new();

    public bool IsUnlimited(CargoKind kind)
    {
        foreach (var (own, units) in _definition.Goods)
        {
            if (own == kind)
            {
                return units == CargoSiteDefinition.Unlimited;
            }
        }

        return false;
    }

    /// <summary>Units that can be taken from it.</summary>
    public int Available(CargoKind kind) => IsUnlimited(kind) ? int.MaxValue : Stock[kind];

    /// <summary>Takes units out, at most <see cref="Available"/>; or brings some in, when negative.</summary>
    public void Take(CargoKind kind, int units)
    {
        if (!IsUnlimited(kind))
        {
            Stock[kind] -= units;
        }
    }

    /// <summary>A delivery it expects: goods it takes, and not its own.</summary>
    public bool Wants(CargoKind kind) => Array.IndexOf(_definition.Wanted, kind) >= 0;

    /// <summary>Volume and weight of the deliveries it holds: goods it wanted, less those taken back. Litres and kg.</summary>
    public (int Volume, int Weight) Delivered
    {
        get
        {
            var (volume, weight) = (0, 0);
            foreach (var kind in _definition.Wanted)
            {
                var spec = CargoCatalog.Of(kind);
                volume += Stock[kind] * spec.Volume;
                weight += Stock[kind] * spec.Weight;
            }

            return (volume, weight);
        }
    }

    /// <summary>It takes these goods, wanted or its own.</summary>
    public bool Accepts(CargoKind kind)
    {
        foreach (var (own, _) in _definition.Goods)
        {
            if (own == kind)
            {
                return true;
            }
        }

        return Wants(kind);
    }

    /// <summary>Back to the goods it starts with.</summary>
    public void Reset()
    {
        Stock.Clear();
        foreach (var (kind, units) in _definition.Goods)
        {
            Stock[kind] = Math.Max(units, 0);
        }
    }
}

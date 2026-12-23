namespace Slowtrip.Sim.Cargo;

/// <summary>Goods a vehicle carries. Shown in this order.</summary>
public enum CargoKind
{
    FoodCrate,
    WaterCan,
    GasBottle,
    Bedding,
    Tent,
    Generator,
    SupplyPallet,
    SpareParts,
    RockSamples,
}

/// <summary>One unit of a <see cref="CargoKind"/>. Whole numbers: loads add up exactly.</summary>
/// <param name="Volume">Room it takes, litres.</param>
/// <param name="Weight">In kg.</param>
public readonly record struct CargoSpec(int Volume, int Weight);

/// <summary>Volume and weight of every <see cref="CargoKind"/>.</summary>
public static class CargoCatalog
{
    private static readonly CargoSpec[] Specs =
    [
        new(60, 25), // FoodCrate
        new(25, 21), // WaterCan
        new(45, 24), // GasBottle
        new(50, 4), // Bedding
        new(80, 18), // Tent
        new(160, 95), // Generator
        new(1400, 650), // SupplyPallet
        new(40, 45), // SpareParts
        new(30, 40), // RockSamples
    ];

    /// <summary>Number of kinds: their values are 0 to this, excluded.</summary>
    public static int Count => Specs.Length;

    /// <summary>Room the smallest unit takes, litres.</summary>
    public static int SmallestVolume { get; } = Specs.Min(s => s.Volume);

    /// <summary>Weight of the lightest unit, kg.</summary>
    public static int LightestWeight { get; } = Specs.Min(s => s.Weight);

    public static CargoSpec Of(CargoKind kind) => Specs[(int)kind];
}

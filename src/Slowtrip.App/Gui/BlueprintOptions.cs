using Slowtrip.Vehicles.Display;

namespace Slowtrip.App.Gui;

/// <summary>What the user chose to see. The default value is not a valid choice: start from <see cref="Initial"/>.</summary>
internal record struct BlueprintOptions
{
    /// <summary>Bit per <see cref="BlueprintPartKind"/> shown.</summary>
    public ulong Kinds;

    /// <summary>How much the hidden parts still show, 0 to 1.</summary>
    public float Ghost;

    /// <summary>0 assembled, 1 fully exploded.</summary>
    public float Explode;

    public bool Turning;
    public bool Dimensions;

    /// <summary>A name beside each kind of part.</summary>
    public bool Labels;

    /// <summary>Wheels, shafts and fan turn, the engine's power flows to the wheels.</summary>
    public bool Running;

    public bool FourWheel;

    /// <summary>Lamps on, with their beams.</summary>
    public bool Lit;

    /// <summary>Doors open, ramps and stands down, lifted fifth wheel raised.</summary>
    public bool Unfolded;

    public static BlueprintOptions Initial => new() { Kinds = VehicleBlueprint.AllKinds, Turning = true };
}

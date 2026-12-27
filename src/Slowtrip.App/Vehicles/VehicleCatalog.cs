using Slowtrip.App.Localization;
using Slowtrip.Vehicles;
using Slowtrip.Vehicles.Definitions;

namespace Slowtrip.App.Vehicles;

/// <summary>Every vehicle, cycle and trailer definition shipped with the game (embedded Assets/Vehicles/*.json, Assets/Cycles/*.json and Assets/Trailers/*.json), in parking order.</summary>
public sealed class VehicleCatalog
{
    /// <summary>The vehicle the player starts in.</summary>
    public const string StartVehicleId = "pickup_hd_coil_leaf";

    private const string VehiclePrefix = "Vehicles/";
    private const string CyclePrefix = "Cycles/";
    private const string TrailerPrefix = "Trailers/";

    private readonly Dictionary<string, TextId> _names = new(StringComparer.Ordinal);

    private VehicleCatalog(VehicleDefinition[] definitions, VehicleDefinition[] tracked, VehicleDefinition[] cycles, VehicleDefinition[] trailers)
    {
        Definitions = definitions;
        Tracked = tracked;
        Cycles = cycles;
        Trailers = trailers;
        All = [.. definitions, .. tracked, .. cycles, .. trailers];
        foreach (var d in All)
        {
            _names[d.Id] = Enum.TryParse<TextId>(d.NameKey, out var id)
                ? id
                : throw new InvalidDataException($"{d.Id}: unknown name key '{d.NameKey}' (add it to TextId and the locales).");
        }
    }

    /// <summary>The motor vehicles on wheels, lightest first.</summary>
    public VehicleDefinition[] Definitions { get; }

    /// <summary>Those on tracks, lightest first.</summary>
    public VehicleDefinition[] Tracked { get; }

    /// <summary>Two-wheelers, lightest first.</summary>
    public VehicleDefinition[] Cycles { get; }

    /// <summary>Lightest first.</summary>
    public VehicleDefinition[] Trailers { get; }

    /// <summary>The vehicles, those on tracks, the cycles, then the trailers.</summary>
    public VehicleDefinition[] All { get; }

    public TextId NameOf(VehicleDefinition definition) => _names[definition.Id];

    /// <summary>Loads and validates every embedded definition. Startup only: allocates.</summary>
    public static VehicleCatalog Load()
    {
        var motorized = Load(VehiclePrefix);
        return new(Array.FindAll(motorized, d => d.Tracks == null), Array.FindAll(motorized, d => d.Tracks != null), Load(CyclePrefix), Load(TrailerPrefix));
    }

    private static VehicleDefinition[] Load(string prefix)
    {
        var assembly = typeof(VehicleCatalog).Assembly;
        var definitions = new List<VehicleDefinition>();
        foreach (var name in assembly.GetManifestResourceNames())
        {
            if (!name.StartsWith(prefix, StringComparison.Ordinal))
            {
                continue;
            }

            using var stream = assembly.GetManifestResourceStream(name)!;
            var data = new byte[stream.Length];
            stream.ReadExactly(data);
            definitions.Add(VehicleDefinitionLoader.Parse(data));
        }

        return VehicleFleet.ParkingOrder(definitions);
    }
}

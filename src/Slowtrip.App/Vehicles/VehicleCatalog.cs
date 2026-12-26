using Slowtrip.App.Localization;
using Slowtrip.Vehicles;
using Slowtrip.Vehicles.Definitions;

namespace Slowtrip.App.Vehicles;

/// <summary>Every vehicle and trailer definition shipped with the game (embedded Assets/Vehicles/*.json and Assets/Trailers/*.json), in parking order.</summary>
public sealed class VehicleCatalog
{
    /// <summary>The vehicle the player starts in.</summary>
    public const string StartVehicleId = "pickup_hd_coil_leaf";

    private const string VehiclePrefix = "Vehicles/";
    private const string TrailerPrefix = "Trailers/";

    private readonly Dictionary<string, TextId> _names = new(StringComparer.Ordinal);

    private VehicleCatalog(VehicleDefinition[] definitions, VehicleDefinition[] trailers)
    {
        Definitions = definitions;
        Trailers = trailers;
        All = [.. definitions, .. trailers];
        foreach (var d in definitions.Concat(trailers))
        {
            _names[d.Id] = Enum.TryParse<TextId>(d.NameKey, out var id)
                ? id
                : throw new InvalidDataException($"{d.Id}: unknown name key '{d.NameKey}' (add it to TextId and the locales).");
        }
    }

    /// <summary>Those that can be driven, lightest first.</summary>
    public VehicleDefinition[] Definitions { get; }

    /// <summary>Lightest first.</summary>
    public VehicleDefinition[] Trailers { get; }

    /// <summary>The vehicles, then the trailers.</summary>
    public VehicleDefinition[] All { get; }

    public TextId NameOf(VehicleDefinition definition) => _names[definition.Id];

    /// <summary>Loads and validates every embedded definition. Startup only: allocates.</summary>
    public static VehicleCatalog Load() => new(Load(VehiclePrefix), Load(TrailerPrefix));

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

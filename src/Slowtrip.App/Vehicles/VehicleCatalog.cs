using Slowtrip.App.Localization;
using Slowtrip.Vehicles;
using Slowtrip.Vehicles.Definitions;

namespace Slowtrip.App.Vehicles;

/// <summary>Every vehicle definition shipped with the game (embedded Assets/Vehicles/*.json), in parking order.</summary>
public sealed class VehicleCatalog
{
    /// <summary>The vehicle the player starts in.</summary>
    public const string StartVehicleId = "pickup_hd_coil_leaf";

    private const string ResourcePrefix = "Vehicles/";

    private readonly Dictionary<string, TextId> _names = new(StringComparer.Ordinal);

    private VehicleCatalog(VehicleDefinition[] definitions)
    {
        Definitions = definitions;
        foreach (var d in definitions)
        {
            _names[d.Id] = Enum.TryParse<TextId>(d.NameKey, out var id)
                ? id
                : throw new InvalidDataException($"{d.Id}: unknown name key '{d.NameKey}' (add it to TextId and the locales).");
        }
    }

    /// <summary>Lightest first.</summary>
    public VehicleDefinition[] Definitions { get; }

    public TextId NameOf(VehicleDefinition definition) => _names[definition.Id];

    /// <summary>Loads and validates every embedded definition. Startup only: allocates.</summary>
    public static VehicleCatalog Load()
    {
        var assembly = typeof(VehicleCatalog).Assembly;
        var definitions = new List<VehicleDefinition>();
        foreach (var name in assembly.GetManifestResourceNames())
        {
            if (!name.StartsWith(ResourcePrefix, StringComparison.Ordinal))
            {
                continue;
            }

            using var stream = assembly.GetManifestResourceStream(name)!;
            var data = new byte[stream.Length];
            stream.ReadExactly(data);
            definitions.Add(VehicleDefinitionLoader.Parse(data));
        }

        return new VehicleCatalog(VehicleFleet.ParkingOrder(definitions));
    }
}

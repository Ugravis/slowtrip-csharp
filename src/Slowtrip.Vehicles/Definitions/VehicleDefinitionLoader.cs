using System.Text.Json;
using System.Text.Json.Serialization;

namespace Slowtrip.Vehicles.Definitions;

/// <summary>Parses and validates vehicle definitions. Load-time only: allocates.</summary>
public static class VehicleDefinitionLoader
{
    public static VehicleDefinition Parse(ReadOnlySpan<byte> utf8Json)
    {
        var definition = JsonSerializer.Deserialize(utf8Json, VehicleJsonContext.Default.VehicleDefinition)
            ?? throw new InvalidDataException("Empty vehicle definition.");
        Validate(definition);
        return definition;
    }

    private static void Validate(VehicleDefinition d)
    {
        if (d.Mass <= 0f)
        {
            throw new InvalidDataException($"{d.Id}: mass must be positive.");
        }

        if (d.Axles.Length < 2)
        {
            throw new InvalidDataException($"{d.Id}: at least two axles are required.");
        }

        if (d.Powertrain.Gears.Length == 0)
        {
            throw new InvalidDataException($"{d.Id}: at least one forward gear is required.");
        }

        var lights = d.Lights;
        if (lights.HeadRange <= 0f || lights.HeadInnerAngle < 0f || lights.HeadOuterAngle <= lights.HeadInnerAngle || lights.HeadOuterAngle >= 90f)
        {
            throw new InvalidDataException($"{d.Id}: lights need headRange > 0 and 0 <= headInnerAngle < headOuterAngle < 90.");
        }

        foreach (var axle in d.Axles)
        {
            var s = axle.Suspension;
            if (s.Stiffness <= 0f || s.Travel <= 0f || axle.Wheel.Radius <= 0f)
            {
                throw new InvalidDataException($"{d.Id}: axle at {axle.Forward} m has a non-positive spring, travel or radius.");
            }

            if (s.Kind == SuspensionKind.SolidAxle && (s.SpringTrack <= 0f || s.SpringTrack > axle.Track))
            {
                throw new InvalidDataException($"{d.Id}: solid axle at {axle.Forward} m needs 0 < springTrack <= track.");
            }
        }
    }
}

[JsonSourceGenerationOptions(
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    UseStringEnumConverter = true,
    ReadCommentHandling = JsonCommentHandling.Skip,
    AllowTrailingCommas = true)]
[JsonSerializable(typeof(VehicleDefinition))]
internal sealed partial class VehicleJsonContext : JsonSerializerContext;

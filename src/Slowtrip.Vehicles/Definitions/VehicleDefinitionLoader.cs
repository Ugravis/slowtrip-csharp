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

        var driveline = d.Driveline;
        if ((driveline.LowRangeRatio != 0f && driveline.LowRangeRatio <= 1f) || driveline.RangeShiftRpm <= 0f || driveline.RangeShiftRpm > 1f
            || driveline.LowRangeMaxGear < 0)
        {
            throw new InvalidDataException($"{d.Id}: driveline needs lowRangeRatio 0 (not fitted) or > 1, 0 < rangeShiftRpm <= 1 and lowRangeMaxGear >= 0.");
        }

        if (!Array.Exists(d.Axles, a => a.Driven))
        {
            throw new InvalidDataException($"{d.Id}: at least one axle must be driven.");
        }

        var lights = d.Lights;
        if (lights.HeadRange <= 0f || lights.HeadInnerAngle < 0f || lights.HeadOuterAngle <= lights.HeadInnerAngle || lights.HeadOuterAngle >= 90f)
        {
            throw new InvalidDataException($"{d.Id}: lights need headRange > 0 and 0 <= headInnerAngle < headOuterAngle < 90.");
        }

        var c = d.Chassis;
        if (c.BeltHeight <= c.CollisionBottom || c.BeltHeight >= c.Height || c.CabLength <= 0f || c.CabLength > c.Length
            || c.CabInset < 0f || c.CabInset >= c.Width * 0.5f)
        {
            throw new InvalidDataException($"{d.Id}: the body is a lower box and a cab: collisionBottom < beltHeight < height, 0 < cabLength <= length, 0 <= cabInset < width / 2.");
        }

        foreach (var box in c.Boxes)
        {
            if (box.Length <= 0f || box.Width <= 0f || box.Bottom < 0f || box.Top <= box.Bottom)
            {
                throw new InvalidDataException($"{d.Id}: body boxes need a positive length and width, and 0 <= bottom < top.");
            }
        }

        var driver = d.Driver;
        if (driver.EyeOffset < 0f || driver.EyeOffset >= d.Chassis.Width * 0.5f || driver.EyeHeight <= 0f || driver.EyeHeight >= d.Chassis.Height)
        {
            throw new InvalidDataException($"{d.Id}: the driver's eyes must be inside the body (0 <= eyeOffset < width / 2, 0 < eyeHeight < height).");
        }

        var h = d.Handling;
        if (h.RollAssist is not (>= 0f and <= 1f) || h.SteerTipShare is not (> 0f and <= 1f) || h.SteerRate <= 0f || h.SteerReturnRate <= 0f
            || h.DriftAngle is not (>= 0f and <= 60f) || h.DriftGrip is not (> 0f and <= 1f))
        {
            throw new InvalidDataException($"{d.Id}: handling needs 0 <= rollAssist <= 1, 0 < steerTipShare <= 1, positive steering rates, 0 <= driftAngle <= 60 and 0 < driftGrip <= 1.");
        }

        foreach (var axle in d.Axles)
        {
            var s = axle.Suspension;
            if (s.Stiffness <= 0f || s.Travel <= 0f || axle.Wheel.Radius <= 0f)
            {
                throw new InvalidDataException($"{d.Id}: axle at {axle.Forward} m has a non-positive spring, travel or radius.");
            }

            if (s.IsBeam && (s.SpringTrack <= 0f || s.SpringTrack > axle.Track))
            {
                throw new InvalidDataException($"{d.Id}: beam axle at {axle.Forward} m needs 0 < springTrack <= track.");
            }

            if (s.Spring == SpringKind.Leaf && (s.LeafLength <= 0f || s.LeafWidth <= 0f))
            {
                throw new InvalidDataException($"{d.Id}: leaf springs at {axle.Forward} m need a positive leafLength and leafWidth.");
            }

            if (axle.RearSteer && (axle.MaxSteer <= 0f || driveline.RearSteer is not { } rear || axle.Forward >= rear.PivotForward))
            {
                throw new InvalidDataException($"{d.Id}: rear-steered axle at {axle.Forward} m needs maxSteer > 0 and a driveline.rearSteer whose pivotForward is ahead of it.");
            }
        }

        if (d.Axles[0].RearSteer || (driveline.RearSteer is { } r && (r.PivotForward >= d.Axles[0].Forward || r.FullSpeed < 0f || r.OffSpeed <= r.FullSpeed)))
        {
            throw new InvalidDataException($"{d.Id}: rear steering needs a front axle that is not rear-steered, ahead of pivotForward, and 0 <= fullSpeed < offSpeed.");
        }

        for (var a = 0; a < d.Axles.Length; a++)
        {
            var partner = d.BogiePartner(a);
            if (partner < 0)
            {
                continue;
            }

            var s = d.Axles[a].Suspension;
            if (partner >= d.Axles.Length || d.Axles.Length < 3 || s.Spring != SpringKind.Leaf || d.Axles[partner].Suspension.SpringTrack != s.SpringTrack)
            {
                throw new InvalidDataException($"{d.Id}: bogie axles come in consecutive pairs on the same leaf springs (same springTrack), with another axle ahead or behind.");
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

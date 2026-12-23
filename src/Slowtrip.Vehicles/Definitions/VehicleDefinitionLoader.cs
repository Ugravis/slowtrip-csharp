using System.Numerics;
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

        ValidateDriver(d);
        var h = d.Handling;
        if (h.RollAssist is not (>= 0f and <= 1f) || h.SteerTipShare is not (> 0f and <= 1f) || h.SteerRate <= 0f || h.SteerReturnRate <= 0f
            || h.DriftAngle is not (>= 0f and <= 60f) || h.DriftGrip is not (> 0f and <= 1f))
        {
            throw new InvalidDataException($"{d.Id}: handling needs 0 <= rollAssist <= 1, 0 < steerTipShare <= 1, positive steering rates, 0 <= driftAngle <= 60 and 0 < driftGrip <= 1.");
        }

        if (d.Durability <= 0f)
        {
            throw new InvalidDataException($"{d.Id}: durability must be positive.");
        }

        ValidateEngine(d);
        ValidateFuel(d);
        ValidateCargo(d);
        ValidateTowing(d);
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

    /// <summary>Within the outline of the vehicle, above its underside.</summary>
    private static void ValidateCargo(VehicleDefinition d)
    {
        const float Tolerance = 1e-3f;
        var c = d.Chassis;
        var cargo = d.Cargo;
        if (cargo.MaxWeight <= 0 || cargo.Length <= 0f || cargo.Width <= 0f || cargo.Top <= cargo.Bottom)
        {
            throw new InvalidDataException($"{d.Id}: cargo needs a positive maxWeight, length and width, and bottom < top.");
        }

        if (cargo.Bottom < c.CollisionBottom || cargo.Top > c.OverallHeight + Tolerance
            || MathF.Abs(cargo.Offset) + (cargo.Width * 0.5f) > (c.Width * 0.5f) + Tolerance
            || MathF.Abs(cargo.Forward - c.BodyForward) + (cargo.Length * 0.5f) > (c.Length * 0.5f) + Tolerance)
        {
            throw new InvalidDataException($"{d.Id}: the cargo box must stay within the vehicle.");
        }
    }

    /// <summary>Parts within the body's length and width, the engine and gearbox where their layout can drive an axle.</summary>
    private static void ValidateDriver(VehicleDefinition d)
    {
        var driver = d.Driver;
        var wheel = driver.Wheel;
        if (driver.Offset < 0f || driver.Offset >= d.CabHalfWidth || driver.TorsoTop.Y + SeatedBody.HeadRise + SeatedBody.HeadRadius >= d.Chassis.Height)
        {
            throw new InvalidDataException($"{d.Id}: the driver must fit in the cab (0 <= offset < half its width, head under the roof).");
        }

        if (driver.Recline is not (>= 0f and <= 60f) || driver.FloorHeight < 0f || driver.FloorHeight >= driver.SeatHeight || driver.PedalForward <= driver.SeatForward)
        {
            throw new InvalidDataException($"{d.Id}: the driver's seat needs 0 <= recline <= 60, 0 <= floorHeight < seatHeight and pedals ahead of it.");
        }

        if (wheel.Radius <= 0f || wheel.Thickness <= 0f || wheel.LockAngle <= 0f || wheel.Tilt is not (>= 0f and <= 80f) || wheel.Forward <= driver.SeatForward)
        {
            throw new InvalidDataException($"{d.Id}: the steering wheel needs a positive radius, thickness and lockAngle, 0 <= tilt <= 80, ahead of the seat.");
        }
    }

    private static void ValidateEngine(VehicleDefinition d)
    {
        var engine = d.Engine;
        foreach (var part in (ReadOnlySpan<PartBoxDefinition>)[engine.Block, engine.Bay, engine.Radiator, engine.Battery])
        {
            var half = part.HalfExtents;
            if (half.X <= 0f || half.Y <= 0f || half.Z <= 0f || part.Height - half.Y <= 0f
                || MathF.Abs(part.Offset) + half.X > d.Chassis.Width * 0.5f
                || MathF.Abs(part.Forward - d.Chassis.BodyForward) + half.Z > d.Chassis.Length * 0.5f)
            {
                throw new InvalidDataException($"{d.Id}: engine parts need positive sizes, above the ground and within the body's length and width.");
            }
        }

        var exhaust = engine.Exhaust;
        if (exhaust.Path.Length < 2 || exhaust.Radius <= 0f || exhaust.MufflerRadius <= 0f || exhaust.MufflerLength <= 0f || exhaust.Soot is < 0f or > 1f
            || exhaust.MufflerAfter < 0 || exhaust.MufflerAfter > exhaust.Path.Length - 2)
        {
            throw new InvalidDataException($"{d.Id}: the exhaust needs a path of two points or more, positive sizes, soot within 0..1, and mufflerAfter on one of its stretches.");
        }

        if (engine.TransferDrop < 0f)
        {
            throw new InvalidDataException($"{d.Id}: engine.transferDrop cannot be negative.");
        }

        if (engine.Layout != EngineLayout.Longitudinal && (d.Driveline.FourWheelDrive || Array.FindAll(d.Axles, a => a.Driven).Length != 1
            || Array.Find(d.Axles, a => a.Driven)!.Suspension.IsBeam))
        {
            throw new InvalidDataException($"{d.Id}: a transverse or mid engine drives one axle, with independent suspension.");
        }
    }

    private static void ValidateFuel(VehicleDefinition d)
    {
        const float MostSpare = 1.25f; // Of the shapes' volume over the capacity.
        var fuel = d.Fuel;
        if (fuel.Capacity <= 0f || fuel.IdleRate <= 0f || fuel.PerKilowattHour <= 0f || fuel.Tanks.Length == 0)
        {
            throw new InvalidDataException($"{d.Id}: fuel needs a positive capacity, idleRate and perKilowattHour, and at least one tank.");
        }

        foreach (var tank in fuel.Tanks)
        {
            var half = tank.HalfExtents;
            var lengthwise = MathF.Abs(tank.Forward - d.Chassis.BodyForward);
            if (half.X <= 0f || half.Y <= 0f || half.Z <= 0f || tank.Height - half.Y <= 0f
                || MathF.Abs(tank.Offset) + half.X > d.Chassis.Width * 0.5f || lengthwise + half.Z > d.Chassis.Length * 0.5f)
            {
                throw new InvalidDataException($"{d.Id}: fuel tanks need positive sizes, above the ground and within the body's length and width.");
            }
        }

        ValidateFiller(d);

        if (fuel.ShapeVolume < fuel.Capacity || fuel.ShapeVolume > MostSpare * fuel.Capacity)
        {
            throw new InvalidDataException($"{d.Id}: {fuel.Capacity} L of fuel do not match tanks of {fuel.ShapeVolume:F0} L.");
        }
    }

    /// <summary>The flap lies on the lower body, whole, on its top or a side.</summary>
    private static void ValidateFiller(VehicleDefinition d)
    {
        const float Half = FuelFillerDefinition.Size * 0.5f;
        var c = d.Chassis;
        var filler = d.Fuel.Filler;
        var onBody = filler.IsOnTop(c)
            ? MathF.Abs(filler.Offset) + Half <= c.Width * 0.5f
            : filler.IsOnSide(c) && filler.Height - Half >= d.BodyBottom && filler.Height + Half <= c.BeltHeight;
        if (!onBody || MathF.Abs(filler.Forward - c.BodyForward) + Half > c.Length * 0.5f)
        {
            throw new InvalidDataException($"{d.Id}: the fuel filler goes on top of the lower body (beltHeight) or on its side (half its width).");
        }
    }

    private static void ValidateTowing(VehicleDefinition d)
    {
        if (d.TowDrag is < 0f or > 0.5f)
        {
            throw new InvalidDataException($"{d.Id}: towDrag must be between 0 and 0.5.");
        }

        for (var i = 0; i < d.Winches.Length; i++)
        {
            var w = d.Winches[i];
            if (w.Side is not (VehicleSide.Front or VehicleSide.Rear) || (i > 0 && (i > 1 || w.Side == d.Winches[0].Side || w.Side == VehicleSide.Front)))
            {
                throw new InvalidDataException($"{d.Id}: winches go in the front and rear bumpers, one each, the front one first.");
            }

            if (w.Height <= 0f || w.Pull <= 0f || w.CableLength <= Winching.Winch.MinLength || w.ReelSpeed <= 0f)
            {
                throw new InvalidDataException($"{d.Id}: a winch needs a positive height, pull and reelSpeed, and more than {Winching.Winch.MinLength} m of cable.");
            }

            RequireOnBody(d, w.Side, w.Position, WinchDefinition.DrumRadius, WinchDefinition.DrumHalfWidth, "winch");
        }

        foreach (var point in d.TowPoints)
        {
            RequireOnBody(d, point.Side, point.Position, point.HalfSize, point.HalfSize, "tow point");
        }
    }

    /// <summary>Whole on one face of the lower body, with a margin to its edges.</summary>
    private static void RequireOnBody(VehicleDefinition d, VehicleSide side, Vector3 at, float halfHeight, float halfWidth, string part)
    {
        const float Margin = 0.03f;
        const float Tolerance = 0.005f;
        var c = d.Chassis;
        var halfLength = c.Length * 0.5f;
        var alongFace = side is VehicleSide.Front or VehicleSide.Rear;
        var lengthwise = -at.Z - c.BodyForward; // From the middle of the body.
        var (depth, face, across, room) = alongFace ? (MathF.Abs(lengthwise), halfLength, at.X, c.Width * 0.5f) : (MathF.Abs(at.X), c.Width * 0.5f, lengthwise, halfLength);
        var outwards = Vector3.Dot(side.Outward(), at) > 0f;
        if (!outwards || MathF.Abs(depth - face) > Tolerance || MathF.Abs(across) + halfWidth + Margin > room
            || at.Y - halfHeight - Margin < d.BodyBottom || at.Y + halfHeight + Margin > c.BeltHeight)
        {
            throw new InvalidDataException($"{d.Id}: the {side} {part} must stand whole on the body's face, {Margin} m from its edges.");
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

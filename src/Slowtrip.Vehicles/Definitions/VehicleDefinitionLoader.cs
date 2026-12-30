using System.Numerics;
using System.Text.Json;
using System.Text.Json.Serialization;
using Slowtrip.Sim.Cargo;
using Slowtrip.Vehicles.Simulation;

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

        if (d.Trailer != null)
        {
            ValidateTrailer(d, d.Trailer);
        }
        else if (d.Cycle != null)
        {
            ValidateCycle(d, d.Cycle);
        }
        else
        {
            ValidateDriven(d);
        }

        ValidateBoost(d);
        ValidateBody(d);
        ValidateInterior(d);
        ValidateTowing(d);
        ValidateHitches(d);
        ValidateAxles(d);
        ValidateTracks(d);
        ValidateBogieTracks(d);
        ValidateTurret(d);
        ValidateBeacon(d);
        ValidateTipper(d);
        ValidateArticulation(d);
        ValidatePressure(d);
    }

    private static void ValidatePressure(VehicleDefinition d)
    {
        var p = d.Tire.Pressure;
        if (p.Min <= 0f || p.Road <= p.Min || p.Max <= p.Road || Array.Exists(Enum.GetValues<TirePressurePreset>(), preset => p.Of(preset) < p.Min || p.Of(preset) > p.Max)
            || d.Tire.InflateRate <= 0f || d.Tire.DeflateRate <= 0f)
        {
            throw new InvalidDataException($"{d.Id}: tire.pressure needs 0 < min < road < max with every preset in between, and positive inflation rates.");
        }
    }

    /// <summary>What a vehicle that drives has, and a trailer does not.</summary>
    private static void ValidateDriven(VehicleDefinition d)
    {
        if (d.Axles.Length < 2)
        {
            throw new InvalidDataException($"{d.Id}: at least two axles are required.");
        }

        if (d.Powertrain == PowertrainDefinition.None || d.Engine == EngineDefinition.None || d.Fuel == FuelDefinition.None || d.Lights.Head == LampDefinition.None)
        {
            throw new InvalidDataException($"{d.Id}: powertrain, engine, fuel and lights.head are required, unless it is a trailer.");
        }

        if (d.Powertrain.Gears.Length == 0)
        {
            throw new InvalidDataException($"{d.Id}: at least one forward gear is required.");
        }

        var driveline = d.Driveline;
        if ((driveline.LowRangeRatio != 0f && driveline.LowRangeRatio <= 1f) || driveline.RangeShiftRpm <= 0f || driveline.RangeShiftRpm > 1f
            || driveline.LowRangeMaxGear < 0 || (driveline.FourWheelDriveOn && !driveline.FourWheelDrive))
        {
            throw new InvalidDataException($"{d.Id}: driveline needs lowRangeRatio 0 (not fitted) or > 1, 0 < rangeShiftRpm <= 1, lowRangeMaxGear >= 0, and fourWheelDrive for fourWheelDriveOn.");
        }

        if (d.Tracks == null && !Array.Exists(d.Axles, a => a.Driven))
        {
            throw new InvalidDataException($"{d.Id}: at least one axle must be driven.");
        }

        var lights = d.Lights;
        if (lights.HeadRange <= 0f || lights.HeadInnerAngle < 0f || lights.HeadOuterAngle <= lights.HeadInnerAngle || lights.HeadOuterAngle >= 90f)
        {
            throw new InvalidDataException($"{d.Id}: lights need headRange > 0 and 0 <= headInnerAngle < headOuterAngle < 90.");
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
        if (d.HasCargo)
        {
            ValidateCargo(d);
        }
    }

    /// <summary>Two wheels in line, steered at the front and driven at the rear, a rider, and either pedals or an engine.</summary>
    private static void ValidateCycle(VehicleDefinition d, CycleDefinition cycle)
    {
        if (d.Trailer != null || d.Axles.Length != 2 || d.Axles[0].MaxSteer <= 0f || d.Axles[0].Driven || !d.Axles[1].Driven || d.Axles[1].MaxSteer != 0f
            || Array.Exists(d.Axles, a => a.Track != 0f || a.Suspension.Kind != SuspensionKind.Independent || a.Suspension.Spring != SpringKind.Coil))
        {
            throw new InvalidDataException($"{d.Id}: a cycle has two axles of track 0 on independent coil springs, the front one steered, the rear one driven.");
        }

        if (d.HasCargo || d.Hitches.Length > 0 || d.Winches.Length > 0 || d.TowPoints.Length > 0 || d.Interior != null || d.Driveline.FourWheelDrive || d.Driveline.DiffLocks
            || d.Driveline.LowRangeRatio != 0f)
        {
            throw new InvalidDataException($"{d.Id}: a cycle has no cargo, hitch, winch, tow point, interior nor driveline options.");
        }

        if (cycle.RiderMass <= 0f || cycle.MaxLean is not (> 0f and <= 45f) || cycle.Cornering is not (> 0f and <= 1.5f) || cycle.RestLean is not (>= 0f and <= 20f)
            || cycle.HopHeight is not (>= 0f and <= 1f) || cycle.Frame.HeadTop.Height <= cycle.Frame.HeadBottom.Height)
        {
            throw new InvalidDataException($"{d.Id}: a cycle needs a positive riderMass, 0 < maxLean <= 45, 0 < cornering <= 1.5, 0 <= restLean <= 20, 0 <= hopHeight <= 1 and a head tube going up.");
        }

        switch (cycle.Pedals, cycle.Motor)
        {
            case ({ } pedals, null):
                ValidatePedals(d, pedals);
                break;
            case (null, { } motor):
                ValidateMotorcycle(d, cycle, motor);
                break;
            default:
                throw new InvalidDataException($"{d.Id}: a cycle has either pedals or a motor.");
        }
    }

    private static void ValidatePedals(VehicleDefinition d, PedalDefinition pedals)
    {
        if (d.Powertrain != PowertrainDefinition.None || d.Engine != EngineDefinition.None || d.Fuel != FuelDefinition.None || d.Boost != null)
        {
            throw new InvalidDataException($"{d.Id}: a bicycle has no engine, fuel nor boost.");
        }

        if (pedals.Power <= 0f || pedals.SprintPower < pedals.Power || pedals.CrankTorque <= 0f || pedals.Gears.Length == 0 || pedals.Gears[0] <= 0f)
        {
            throw new InvalidDataException($"{d.Id}: pedals need a positive power, crankTorque and gears, and sprintPower >= power.");
        }

        for (var i = 1; i < pedals.Gears.Length; i++)
        {
            if (pedals.Gears[i] <= pedals.Gears[i - 1])
            {
                throw new InvalidDataException($"{d.Id}: the gears of a cycle go from the easiest to the hardest.");
            }
        }

        if (pedals.Crank.Length <= 0f || pedals.Crank.Height <= pedals.Crank.Length)
        {
            throw new InvalidDataException($"{d.Id}: the pedals of a cycle must clear the ground.");
        }
    }

    private static void ValidateMotorcycle(VehicleDefinition d, CycleDefinition cycle, MotorcycleDefinition motor)
    {
        if (d.Powertrain == PowertrainDefinition.None || d.Engine == EngineDefinition.None || d.Fuel == FuelDefinition.None || d.Powertrain.Gears.Length == 0)
        {
            throw new InvalidDataException($"{d.Id}: a motorcycle needs a powertrain with gears, an engine and fuel.");
        }

        if (motor.Pivot.Height <= 0f || motor.Pegs.Height <= 0f || motor.PegOffset <= 0f || motor.DiscRadius <= 0f || !cycle.Frame.SuspensionFork || !cycle.Frame.RearShock
            || Array.Exists(motor.Panels, p => p.HalfExtents.X <= 0f || p.HalfExtents.Y <= 0f || p.HalfExtents.Z <= 0f))
        {
            throw new InvalidDataException($"{d.Id}: a motorcycle needs a pivot and pegs above the ground, a positive pegOffset, discRadius and size of panels, a suspensionFork and a rearShock.");
        }

        ValidateEngine(d);
        ValidateFuel(d);
    }

    /// <summary>Only an engine is boosted.</summary>
    private static void ValidateBoost(VehicleDefinition d)
    {
        if (d.Powertrain.ShiftDuration <= 0f)
        {
            throw new InvalidDataException($"{d.Id}: powertrain.shiftDuration must be positive.");
        }

        if (d.Boost is { } boost && (!d.HasEngine || boost.Torque <= 1f || boost.Rise <= 0f))
        {
            throw new InvalidDataException($"{d.Id}: boost needs an engine, torque > 1 and a positive rise.");
        }
    }

    private static void ValidateBody(VehicleDefinition d)
    {
        var c = d.Chassis;
        if (d.Trailer != null)
        {
            if (c.BeltHeight <= c.CollisionBottom || c.BeltHeight > c.Height)
            {
                throw new InvalidDataException($"{d.Id}: a trailer needs collisionBottom < beltHeight <= height.");
            }
        }
        else if (c.BeltHeight <= c.CollisionBottom || c.BeltHeight >= c.Height || c.CabLength <= 0f || c.CabLength > c.Length
            || c.CabInset < 0f || c.CabInset >= c.Width * 0.5f || MathF.Abs(c.CabOffset) > c.CabInset + 1e-3f)
        {
            throw new InvalidDataException($"{d.Id}: the body is a lower box and a cab: collisionBottom < beltHeight < height, 0 < cabLength <= length, 0 <= cabInset < width / 2, cabOffset within cabInset.");
        }

        if (c.BareFrame < 0f || c.BareFrame >= c.Length || (c.BareFrame > 0f && !c.LadderFrame))
        {
            throw new InvalidDataException($"{d.Id}: bareFrame needs a ladder frame, and 0 <= bareFrame < length.");
        }

        foreach (var box in c.Boxes)
        {
            if (box.Length <= 0f || box.Width <= 0f || box.Bottom < 0f || box.Top <= box.Bottom || (box.Offset != 0f && MathF.Abs(box.Offset) + (box.Width * 0.5f) > (c.Width * 0.5f) + 1e-3f))
            {
                throw new InvalidDataException($"{d.Id}: body boxes need a positive length and width, and 0 <= bottom < top.");
            }
        }
    }

    /// <summary>A room within the body, its doors in the walls, one a wall, and everything in it.</summary>
    private static void ValidateInterior(VehicleDefinition d)
    {
        const float Tolerance = 1e-3f;
        if (d.Interior is not { } room)
        {
            return;
        }

        var c = d.Chassis;
        var rear = c.BodyForward - (c.Length * 0.5f);
        var front = d.Trailer != null ? c.LowerForward + (c.LowerLength * 0.5f) : c.BodyForward + c.CabForward + (c.CabLength * 0.5f);
        var plain = d.Trailer != null ? c.BeltHeight == c.Height : MathF.Abs(c.BodyForward + c.CabForward - (c.CabLength * 0.5f) - rear) <= 0.01f;
        if (!plain || c.Boxes.Length > 0 || c.BareFrame > 0f || room.Floor <= c.CollisionBottom || room.Ceiling <= room.Floor || room.Ceiling >= c.Height
            || room.HalfWidth <= 0f || room.HalfWidth >= d.CabHalfWidth || room.Rear <= rear || room.Front <= room.Rear || room.Front >= front)
        {
            throw new InvalidDataException($"{d.Id}: an interior needs a plain body, whose cab goes back to its rear end or a trailer's whose beltHeight is its height, and a room within it, over collisionBottom.");
        }

        if ((room.Alcove != null) != (c.Neck != null)
            || (room.Alcove is { } alcove && (alcove.Floor <= c.Neck!.Bottom || alcove.Floor >= room.Ceiling || alcove.Front <= front || alcove.Front >= c.BodyForward + (c.Length * 0.5f))))
        {
            throw new InvalidDataException($"{d.Id}: an alcove goes in a neck, and only there, over its bottom and short of its front.");
        }

        if (!room.Contains(new Vector3(room.Standing.Offset, room.Floor, -room.Standing.Forward)))
        {
            throw new InvalidDataException($"{d.Id}: interior.standing must be in the room.");
        }

        foreach (var door in room.Doors)
        {
            var side = door.Kind switch
            {
                DoorKind.Sliding or DoorKind.HingedSide => door.Side is VehicleSide.Left or VehicleSide.Right,
                DoorKind.HingedPair => door.Side == VehicleSide.Rear && door.Width * 0.5f < room.HalfWidth,
                _ => MathF.Abs(door.Offset) < room.HalfWidth,
            };
            var along = door.Kind == DoorKind.HingedPair
                || (door.Forward + (door.Width * 0.5f) <= room.Front && door.Forward - (door.Width * 0.5f) >= room.Rear);
            var pane = door.Window is not { } glass || (glass.Bottom > room.Floor && glass.Top > glass.Bottom && glass.Top < door.Top && glass.Margin >= 0f && glass.Margin * 2f < door.Width / door.LeafCount);
            if (!side || !along || !pane || door.Width <= 0f || door.Top <= room.Floor || door.Top > room.Ceiling || (door.WalkUp && !door.IsExterior)
                || (door.IsExterior && Array.FindAll(room.Doors, o => o.IsExterior && o.Side == door.Side).Length > 1))
            {
                throw new InvalidDataException($"{d.Id}: a {door.Kind} door does not fit: a sliding or a hingedSide one goes in a side wall, a hinged pair in the rear one, one door a wall, a hinged one inside without walkUp.");
            }
        }

        foreach (var window in room.Windows)
        {
            if (window.Side is not (VehicleSide.Left or VehicleSide.Right) || window.Bottom < (d.Trailer != null ? room.Floor : c.BeltHeight) || window.Top <= window.Bottom || window.Top > c.Height)
            {
                throw new InvalidDataException($"{d.Id}: windows go in a side wall, between beltHeight, or the floor of a trailer, and the roof.");
            }
        }

        foreach (var piece in room.Furniture)
        {
            var half = piece.HalfExtents;
            var (floor, from, to) = room.Alcove is { } raised && piece.Forward > room.Front ? (raised.Floor, room.Front, raised.Front) : (room.Floor, room.Rear, room.Front);
            if (half.X <= 0f || half.Y <= 0f || half.Z <= 0f || piece.Bottom < floor - Tolerance || piece.Top > room.Ceiling + Tolerance
                || MathF.Abs(piece.Offset) + half.X > room.HalfWidth + Tolerance || piece.Forward + half.Z > to + Tolerance || piece.Forward - half.Z < from - Tolerance)
            {
                throw new InvalidDataException($"{d.Id}: the {piece.Kind} at {piece.Forward} m must stay within the room.");
            }

            if ((piece.Seat != 0f && (piece.Kind != FurnitureKind.Bench || piece.Seat <= piece.Bottom || piece.Seat >= piece.Top))
                || (piece.Inset && piece.Kind is not (FurnitureKind.Sink or FurnitureKind.Hob))
                || (piece.Wraps && piece.Kind != FurnitureKind.Bench)
                || (piece.HeadForward is { } head && (piece.Kind != FurnitureKind.Shower || MathF.Abs(head - piece.Forward) >= half.Z - 0.1f))
                || (piece.Kind == FurnitureKind.Bed && piece.Back is not (VehicleSide.Front or VehicleSide.Rear)))
            {
                throw new InvalidDataException($"{d.Id}: the {piece.Kind} at {piece.Forward} m: seat is for a bench, between its bottom and top, and so is wraps; headForward for a shower, within it; inset for a sink or a hob; the back of a bed is front or rear.");
            }
        }
    }

    /// <summary>A turret has something to turn, and a way to.</summary>
    private static void ValidateTurret(VehicleDefinition d)
    {
        if (d.Turret is not { } turret)
        {
            return;
        }

        var onFrame = d.Articulation != null && d.Chassis.Undercarriage.Length > 0; // A cab alone, on the frame of a vehicle in two.
        if (turret.Rate <= 0f || turret.Acceleration <= 0f || turret.CarriesBody != (turret.Boxes.Length == 0) || (turret.CarriesBody && ((d.Tracks == null && !onFrame) || (d.HasCargo && !d.CargoHinged)))
            || d.Trailer != null || d.Cycle != null || Array.Exists(turret.Boxes, b => b.Length <= 0f || b.Width <= 0f || b.Top <= b.Bottom)
            || (turret.Barrel is { } barrel && (barrel.Length <= 0f || barrel.Width <= 0f || barrel.Top <= barrel.Bottom)))
        {
            throw new InvalidDataException($"{d.Id}: a turret needs a positive rate and acceleration, and either boxes of its own or carriesBody, without cargo but on a hinged frame, on tracks or on the undercarriage of an articulated vehicle.");
        }

        if (turret.MaxAngle is not (> 0f and <= 180f) || (turret.Leveling is { } leveling
            && (!turret.CarriesBody || leveling.MaxPitch is not (> 0f and <= 30f) || leveling.MaxRoll is not (> 0f and <= 30f) || leveling.Rate <= 0f || d.Chassis.Undercarriage.Length == 0
                || leveling.RamOffset <= 0f || leveling.RamForward == leveling.PivotForward || leveling.Base >= leveling.Plate - LevelingDefinition.PlateThickness || leveling.Plate >= d.Chassis.CollisionBottom)))
        {
            throw new InvalidDataException($"{d.Id}: a turret needs 0 < maxAngle <= 180; leveling is for a body it carries on an undercarriage, with a maxPitch and a maxRoll within 0..30, a positive rate and ramOffset, the rams ahead of or behind the pivot, and base < plate < collisionBottom.");
        }
    }

    /// <summary>A beacon needs an engine to run it, a bodywork to stand on and what its trigger watches.</summary>
    private static void ValidateBeacon(VehicleDefinition d)
    {
        if (d.Lights.Beacon is { } beacon && (d.Trailer != null || d.Cycle != null || beacon.Height <= 0f || (beacon.Paired && beacon.Offset == 0f)
            || (beacon.Trigger == BeaconTrigger.WorkMode && d.Turret is not { Mode: TurretMode.Work })))
        {
            throw new InvalidDataException($"{d.Id}: lights.beacon needs a positive height, an offset when paired, a vehicle that is neither a trailer nor a cycle, and for the trigger WorkMode a turret of that mode.");
        }
    }

    /// <summary>A tipping bed holds the goods, and its rams can raise it that far without going through it.</summary>
    private static void ValidateTipper(VehicleDefinition d)
    {
        const float Tolerance = 1e-3f;
        if (d.Tipper is not { } tipper)
        {
            return;
        }

        var (bed, cargo) = (tipper.Bed, d.Cargo);
        if (!d.LoadsGoods || d.IsOneVolume || d.Cycle != null || !d.HasEngine || Array.Exists(d.Hitches, h => h.Kind == HitchKind.Gooseneck))
        {
            throw new InvalidDataException($"{d.Id}: a tipper needs an engine and a cargo box of goods, on a vehicle without a room nor a gooseneck hitch in its bed.");
        }

        if (bed.Length <= 0f || bed.Width <= 0f || bed.Top <= bed.Bottom || bed.Bottom < d.Chassis.BeltHeight - Tolerance
            || cargo.Bottom < bed.Bottom || cargo.Top > bed.Top + Tolerance || MathF.Abs(cargo.Offset - bed.Offset) + (cargo.Width * 0.5f) > (bed.Width * 0.5f) + Tolerance
            || MathF.Abs(cargo.Forward - bed.Forward) + (cargo.Length * 0.5f) > (bed.Length * 0.5f) + Tolerance)
        {
            throw new InvalidDataException($"{d.Id}: tipper.bed stands on the lower body (beltHeight), around the cargo box.");
        }

        if (tipper.Beams is { } beams && (beams.Width <= 0f || beams.Height <= 0f || bed.Bottom - beams.Height < d.Chassis.BeltHeight - Tolerance
            || beams.Offset < beams.Width * 0.5f || beams.Offset + (beams.Width * 0.5f) > bed.Width * 0.5f
            || Array.Exists(tipper.Rams, r => MathF.Abs(r.Tip.Offset - bed.Offset) < bed.Width * 0.5f && MathF.Abs(MathF.Abs(r.Tip.Offset - bed.Offset) - beams.Offset) < r.Radius + (beams.Width * 0.5f))))
        {
            throw new InvalidDataException($"{d.Id}: tipper.beams stand between the lower body and the floor of the bed, within its width, clear of the rams.");
        }

        if (tipper.MaxAngle is not (> 0f and < 90f) || tipper.Mass is not (> 0f) || tipper.Mass >= d.Mass || tipper.RaiseSpeed <= 0f || tipper.LowerSpeed <= 0f || tipper.Rams.Length == 0
            || tipper.PivotHeight > bed.Bottom + Tolerance || tipper.PivotForward > bed.Forward || tipper.Tailgate is { MaxAngle: not (> 0f and <= 180f) })
        {
            throw new InvalidDataException($"{d.Id}: a tipper needs 0 < maxAngle < 90, 0 < mass < the vehicle's, positive speeds, a ram, and its axis under the rear half of the bed.");
        }

        foreach (var ram in tipper.Rams)
        {
            var linkage = new Simulation.RamLinkage(ram, tipper.Pivot);
            var shut = linkage.LengthAt(0f);
            if (ram.Radius <= 0f || !linkage.Reaches(tipper.Highest) || linkage.LengthAt(tipper.Highest) > (2f * shut) - RamDefinition.LeastDeadLength)
            {
                throw new InvalidDataException($"{d.Id}: a ram pushes from ahead of the axis and below the bed's anchor, and its rod is no longer than its barrel: {shut:F2} m shut, {linkage.LengthAt(tipper.Highest):F2} m out.");
            }

            var beside = MathF.Min(MathF.Abs(ram.Base.Offset - bed.Offset), MathF.Abs(ram.Tip.Offset - bed.Offset)) - ram.Radius >= bed.Width * 0.5f;
            var under = MathF.Max(ram.Base.Height, ram.Tip.Height) + ram.RodRadius <= bed.Bottom;
            var lowest = MathF.Min(d.Hull?.Bottom ?? d.FrameBottom, d.Chassis.CollisionBottom);
            if ((!beside && !under) || ram.Base.Height - ram.Radius < lowest || MathF.Abs(ram.Base.Offset) + ram.Radius > d.Chassis.Width * 0.5f)
            {
                throw new InvalidDataException($"{d.Id}: a ram stands beside the bed or under its floor, within the body's width and above the bottom of its frame.");
            }
        }
    }

    /// <summary>Two frames, each on an axle at least, that weigh what the vehicle does, and rams long enough to fold it all the way.</summary>
    private static void ValidateArticulation(VehicleDefinition d)
    {
        if (d.Articulation is not { } hinge)
        {
            return;
        }

        if (d.Trailer != null || d.Cycle != null || d.Tracks != null || d.Tipper != null || d.Interior != null || d.Driveline.RearSteer != null
            || d.Handling.DriftAngle != 0f || Array.Exists(d.Axles, a => a.MaxSteer != 0f))
        {
            throw new InvalidDataException($"{d.Id}: an articulated vehicle steers by folding only, and is no trailer, cycle, on tracks, has no tipper, interior nor drift (driftAngle 0).");
        }

        if (hinge.MaxRoll is not (>= 0f and <= 30f) || (hinge.MaxRoll > 0f
            ? hinge.RollHeight <= 0f || hinge.RollFriction < 0f || hinge.RollLock <= 0f || hinge.JointMass <= 0f
            : hinge.RollHeight != 0f || hinge.RollFriction != 0f || hinge.RollLock != 0f || hinge.JointMass != 0f))
        {
            throw new InvalidDataException($"{d.Id}: an articulation that rolls (0 < maxRoll <= 30) needs a positive rollHeight, rollLock and jointMass; one that does not has none of them.");
        }

        var hinged = 0;
        for (var a = 0; a < d.Axles.Length; a++)
        {
            hinged += d.IsHinged(a) ? 1 : 0;
        }

        if (hinged == 0 || hinged == d.Axles.Length || hinge.Mass <= 0f || hinge.Mass + hinge.JointMass >= d.Mass || hinge.CenterOfMassHeight <= 0f || hinge.MaxAngle is not (> 0f and <= 60f)
            || hinge.Rate <= 0f || hinge.ReturnRate <= 0f || hinge.Acceleration <= 0f || hinge.Torque <= 0f || hinge.LowerPlate <= 0f || hinge.UpperPlate <= hinge.LowerPlate)
        {
            throw new InvalidDataException($"{d.Id}: an articulation needs an axle on each side, 0 < mass < the vehicle's, 0 < maxAngle <= 60, a positive rate, returnRate, acceleration and torque, and 0 < lowerPlate < upperPlate.");
        }

        if (hinge.Boxes.Length == 0 || Array.Exists(hinge.Boxes, b => b.Length <= 0f || b.Width <= 0f || b.Bottom < 0f || b.Top <= b.Bottom))
        {
            throw new InvalidDataException($"{d.Id}: the hinged frame of an articulation needs boxes of a positive size.");
        }

        foreach (var ram in hinge.Rams)
        {
            var shut = hinge.ShutLength(ram);
            var most = MathF.Max(hinge.LengthAt(ram, hinge.Most), hinge.LengthAt(ram, -hinge.Most));
            if (ram.Radius <= 0f || most > (2f * shut) - RamDefinition.LeastDeadLength || shut + 0.01f > hinge.LengthAt(ram, 0f))
            {
                throw new InvalidDataException($"{d.Id}: a steering ram shortens to one side and its rod is no longer than its barrel: {shut:F2} m shut, {most:F2} m out.");
            }
        }
    }

    /// <summary>Two belts round the road wheels, and what only goes with them.</summary>
    private static void ValidateTracks(VehicleDefinition d)
    {
        var hydrostatic = d.Powertrain.Hydrostatic;
        var driveline = d.Driveline;
        if (d.Tracks is not { } tracks)
        {
            if (Array.Exists(d.Axles, a => a.Suspension.Kind is SuspensionKind.TrackBogie or SuspensionKind.Rigid || a.Suspension.Spring == SpringKind.TorsionBar))
            {
                throw new InvalidDataException($"{d.Id}: trackBogie, rigid and torsionBar need tracks.");
            }

            if (hydrostatic != null && ((Array.Exists(d.Axles, a => !a.Driven) && !driveline.FourWheelDrive) || d.Powertrain.Gears.Length != 1 || d.Boost != null || d.Trailer != null || d.Cycle != null
                || hydrostatic.Pull <= 0f || hydrostatic.StrokeTime <= 0f || hydrostatic.WorkRpm is not (> 0f and <= 1f)))
            {
                throw new InvalidDataException($"{d.Id}: powertrain.hydrostatic on wheels drives every axle, always or with fourWheelDrive, has one gear, no boost, a positive pull and strokeTime, and 0 < workRpm <= 1.");
            }

            return;
        }

        if (d.Trailer != null || d.Cycle != null || d.Interior != null || driveline.FourWheelDrive || driveline.DiffLocks || driveline.RearSteer != null || d.Handling.DriftAngle != 0f)
        {
            throw new InvalidDataException($"{d.Id}: a vehicle on tracks is no trailer nor cycle, has no interior, fourWheelDrive, diffLocks nor rearSteer, and does not drift (driftAngle 0).");
        }

        if (Array.Exists(d.Axles, a => a.Driven || a.MaxSteer != 0f || a.Track != d.Axles[0].Track || a.Suspension.IsBeam || a.Suspension.Spring is SpringKind.Leaf or SpringKind.RubberTorsion))
        {
            throw new InvalidDataException($"{d.Id}: the road wheels of tracks are neither driven nor steered, all on the same track, independent, on trackBogie or rigid.");
        }

        if ((tracks.Steering == TrackSteering.CounterRotation) != (hydrostatic != null) || (hydrostatic != null && d.Powertrain.Gears.Length != 1)
            || hydrostatic is { Pull: <= 0f } or { StrokeTime: <= 0f } or { WorkRpm: <= 0f or > 1f })
        {
            throw new InvalidDataException($"{d.Id}: counterRotation goes with powertrain.hydrostatic, which has one gear, a positive pull and strokeTime, and 0 < workRpm <= 1.");
        }

        if ((tracks.Sprocket == TrackSprocket.Top) != (tracks.Top != null))
        {
            throw new InvalidDataException($"{d.Id}: tracks.top is the sprocket of a triangular belt, and only it.");
        }

        foreach (var end in (ReadOnlySpan<TrackWheelDefinition?>)[tracks.Front, tracks.Rear, tracks.Top])
        {
            if (end != null && (end.Radius <= 0f || end.Height - end.Radius < tracks.BeltThickness))
            {
                throw new InvalidDataException($"{d.Id}: the wheels at the ends of the tracks need a positive radius and to stand clear of the ground.");
            }
        }

        if (tracks.Front.Forward <= d.Axles[0].Forward || tracks.Rear.Forward >= d.Axles[^1].Forward)
        {
            throw new InvalidDataException($"{d.Id}: tracks.front and tracks.rear go ahead of and behind every road wheel.");
        }

        if (tracks.BeltWidth <= 0f || tracks.BeltThickness <= 0f || tracks.LinkPitch <= 0f || tracks.BeltMass <= 0f || tracks.ReturnRollers < 0 || tracks.PivotRate <= 0f
            || tracks.TurnGrip is not (> 0f and <= 1f) || tracks.HullBottom <= 0f || tracks.HullBottom >= d.Chassis.CollisionBottom || d.Hull!.Width <= 0f
            || tracks.Frames is { MaxAngle: <= 0f or > 10f })
        {
            throw new InvalidDataException($"{d.Id}: tracks need positive belts and pivotRate, 0 < turnGrip <= 1, room for a hull between them, 0 < hullBottom < collisionBottom, and frames.maxAngle within 0..10.");
        }
    }

    private static void ValidateAxles(VehicleDefinition d)
    {
        var driveline = d.Driveline;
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

            var rocks = s.Kind is SuspensionKind.OscillatingAxle or SuspensionKind.WheelBogie;
            if ((s.Kind == SuspensionKind.FixedAxle && s.SpringTrack != axle.Track) || (s.Kind is SuspensionKind.FixedAxle || rocks) && (s.Spring != SpringKind.Coil || s.AntiRoll != 0f)
                || (rocks ? s.Swing is not (> 0f and <= 20f) || s.SwingTravel(s.Kind == SuspensionKind.WheelBogie ? BogieSpanOf(d, axle) : axle.Track) * 0.5f >= s.Travel * Suspension.BumpStopStart : s.Swing != 0f))
            {
                throw new InvalidDataException($"{d.Id}: the axle at {axle.Forward} m has no spring but a stiff coil and no antiRoll: fixed, its springTrack is its track; oscillating or on a wheelBogie, and only then, it has a swing within 0..20 that its travel leaves room for.");
            }

            if (s.Spring == SpringKind.Leaf && (s.LeafLength <= 0f || s.LeafWidth <= 0f))
            {
                throw new InvalidDataException($"{d.Id}: leaf springs at {axle.Forward} m need a positive leafLength and leafWidth.");
            }

            if (s.Spring == SpringKind.RubberTorsion && s.IsBeam)
            {
                throw new InvalidDataException($"{d.Id}: the rubber torsion axle at {axle.Forward} m has independent wheels.");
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
            if (s.Kind == SuspensionKind.WheelBogie)
            {
                if (partner >= d.Axles.Length || d.IsHinged(a) != d.IsHinged(partner) || d.Axles[partner] with { Forward = 0f } != d.Axles[a] with { Forward = 0f } || d.Axles[a].MaxSteer != 0f)
                {
                    throw new InvalidDataException($"{d.Id}: wheelBogie axles come in consecutive pairs on the same frame, alike and not steered.");
                }

                continue;
            }

            if (partner >= d.Axles.Length || (d.Axles.Length < 3 && d.Trailer == null) || (s.Spring != SpringKind.Leaf && d.Tracks == null) || d.Axles[partner].Suspension.SpringTrack != s.SpringTrack)
            {
                throw new InvalidDataException($"{d.Id}: bogie axles come in consecutive pairs on the same leaf springs (same springTrack), with another axle ahead or behind unless it is a trailer.");
            }
        }
    }

    private static float BogieSpanOf(VehicleDefinition d, AxleDefinition axle)
    {
        var index = Array.IndexOf(d.Axles, axle);
        var partner = d.BogiePartner(index);
        return partner >= 0 && partner < d.Axles.Length ? d.BogieSpan(index) : 0f;
    }

    /// <summary>Tracks go over the wheels of bogies, two by two.</summary>
    private static void ValidateBogieTracks(VehicleDefinition d)
    {
        if (d.BogieTracks is { } t && (!Array.Exists(d.Axles, a => a.Suspension.Kind == SuspensionKind.WheelBogie) || t.PairMass <= 0f || t.Width <= 0f || t.Thickness is not (> 0f and <= 0.1f)
            || t.LinkPitch <= 0f || t.FitTime <= 0f || t.MaxSpeed <= 0f || t.Rolling < 0f || t.HardGrip <= 0f || t.SoilGrip <= 0f || t.RockGrip <= 0f || t.SandGrip <= 0f))
        {
            throw new InvalidDataException($"{d.Id}: bogieTracks need wheelBogie axles, a positive pairMass, width, linkPitch, fitTime, maxSpeed and grips, 0 < thickness <= 0.1 and rolling >= 0.");
        }

        if (d.Chassis.Undercarriage.Length > 0 && (d.Turret is not { CarriesBody: true } || d.Tracks != null || Array.Exists(d.Chassis.Undercarriage, b => b.Length <= 0f || b.Width <= 0f || b.Bottom < 0f || b.Top <= b.Bottom)))
        {
            throw new InvalidDataException($"{d.Id}: chassis.undercarriage, boxes of a positive size, goes under a body that a turret carries, without tracks.");
        }
    }

    /// <summary>It stands on its axles and its legs, the weight between them, and its coupler is ahead of both.</summary>
    private static void ValidateTrailer(VehicleDefinition d, TrailerDefinition trailer)
    {
        var axles = 0f;
        foreach (var axle in d.Axles)
        {
            axles += axle.Forward / d.Axles.Length;
            if (axle.Driven || axle.MaxSteer != 0f)
            {
                throw new InvalidDataException($"{d.Id}: a trailer's axles are neither driven nor steered.");
            }
        }

        var legs = trailer.Legs;
        var weight = d.Chassis.CenterOfMassForward;
        if (d.Axles.Length == 0 || weight <= axles || legs.Forward <= weight || trailer.CouplerForward <= weight || trailer.CouplerHeight <= 0f)
        {
            throw new InvalidDataException($"{d.Id}: a trailer needs an axle, then ahead of it its centre of mass, then its legs and its coupler.");
        }

        if (legs.Offset < 0f || legs.Offset > d.Chassis.Width * 0.5f || legs.RaisedHeight <= 0f || legs.Top <= legs.RaisedHeight)
        {
            throw new InvalidDataException($"{d.Id}: the legs need 0 <= offset <= width / 2 and 0 < raisedHeight < top.");
        }

        if ((trailer.Coupling == CouplingKind.LowDrawbar) != (trailer.DrawbarRoot != null)
            || (trailer.DrawbarRoot is { } root && (root.Height <= 0f || root.Height >= d.FrameBottom || root.Forward >= trailer.CouplerForward || root.Forward > trailer.FrameFront(d.Chassis))))
        {
            throw new InvalidDataException($"{d.Id}: a low drawbar, and only it, has a drawbarRoot, under the rails and behind the coupler.");
        }

        if (trailer.Coupling == CouplingKind.Gooseneck
            && (d.Chassis.Neck is not { } neck || trailer.CouplerHeight >= neck.Bottom || trailer.CouplerForward <= neck.RearForward(d.Chassis) || neck.Rake < 0f || neck.Rake >= MathF.Min(neck.Length, neck.Top - neck.Bottom)))
        {
            throw new InvalidDataException($"{d.Id}: a gooseneck hangs under a chassis.neck, whose rake is shorter than it is long and high.");
        }

        if ((trailer.Body == TrailerBody.Caravan) != (d.Interior != null))
        {
            throw new InvalidDataException($"{d.Id}: a caravan body, and only it, has an interior.");
        }

        if ((trailer.Body == TrailerBody.Tank) != (d.Cargo.Liquid != null))
        {
            throw new InvalidDataException($"{d.Id}: a tank body, and only it, has a cargo.liquid.");
        }

        if (d.Hitches.Length > 0 || (d.Winches.Length > 0 && trailer.Deck == null))
        {
            throw new InvalidDataException($"{d.Id}: a trailer has no hitch, and no winch unless it carries vehicles.");
        }

        if ((trailer.Body == TrailerBody.Deck) != (trailer.Deck != null) || (trailer.Deck != null && d.HasCargo))
        {
            throw new InvalidDataException($"{d.Id}: a deck body, and only it, has a deck, and then no cargo.");
        }

        if (trailer.Deck is { } deck)
        {
            ValidateDeck(d, deck);
        }

        if (d.HasCargo)
        {
            ValidateCargo(d);
        }
    }

    /// <summary>Ramps within the floor's width, short enough to go under it, steep but climbable.</summary>
    private static void ValidateDeck(VehicleDefinition d, DeckDefinition deck)
    {
        const float Steepest = 0.4f; // Sine: ~24°.
        var c = d.Chassis;
        var ramps = deck.Ramps;
        if (deck.MaxWeight <= 0 || deck.OpenHalfWidth < 0f || deck.OpenHalfWidth >= c.Width * 0.5f)
        {
            throw new InvalidDataException($"{d.Id}: a deck needs a positive maxWeight and 0 <= openHalfWidth < width / 2.");
        }

        if (ramps.Width <= 0f || ramps.Thickness <= 0f || ramps.Offset - (ramps.Width * 0.5f) < 0f || ramps.Offset + (ramps.Width * 0.5f) > (c.Width * 0.5f) + 1e-3f
            || c.BeltHeight > Steepest * ramps.Length || (ramps.Stow == RampStow.Under && (ramps.Length > c.LowerLength || ramps.Thickness >= c.BeltHeight - c.CollisionBottom)))
        {
            throw new InvalidDataException($"{d.Id}: the ramps must stay apart within the width of the floor, be at least {1f / Steepest} times as long as it is high, and fit under it to stow there.");
        }

        if ((c.Neck != null) != (deck.NeckRampLength > 0f)
            || (c.Neck is { } neck && (neck.Length <= 0f || neck.Length >= c.Length || neck.Bottom < c.CollisionBottom || neck.Top <= neck.Bottom || neck.Top - c.BeltHeight > Steepest * deck.NeckRampLength || deck.NeckRampLength * 1.1f > neck.Length)))
        {
            throw new InvalidDataException($"{d.Id}: a neck, and only it, has a neckRampLength, at least {1f / Steepest} times its height over the floor and short enough to fold on it.");
        }
    }

    /// <summary>At most one of each use, a gooseneck's over the floor of a bed, the others clear of the tow points and winches: a trailer and a cable never take the same place.</summary>
    private static void ValidateHitches(VehicleDefinition d)
    {
        const float Clearance = 0.2f;
        foreach (var hitch in d.Hitches)
        {
            if (hitch.Height <= 0f || (hitch.Kind.IsLifted() ? hitch.RaisedHeight <= hitch.Height : hitch.RaisedHeight != 0f))
            {
                throw new InvalidDataException($"{d.Id}: a hitch needs a positive height, and a raisedHeight above it for a fifth wheel that takes two heights only.");
            }

            var at = hitch.PositionFor(CouplingKind.Ball);
            if (hitch.Kind == HitchKind.Gooseneck)
            {
                var bed = d.Cargo;
                if (!d.LoadsGoods || hitch.Height <= bed.Bottom || MathF.Abs(hitch.Forward - bed.Forward) >= bed.Length * 0.5f)
                {
                    throw new InvalidDataException($"{d.Id}: a gooseneck hitch stands on the floor of a bed that takes goods.");
                }

                continue;
            }

            foreach (var point in d.TowPoints)
            {
                RequireClear(point.Side, point.Position);
            }

            foreach (var winch in d.Winches)
            {
                RequireClear(winch.Side, winch.Position);
            }

            void RequireClear(VehicleSide side, Vector3 other)
            {
                if (side == VehicleSide.Rear && Vector3.Distance(at with { Z = other.Z }, other) < Clearance && !hitch.Kind.IsFifthWheel())
                {
                    throw new InvalidDataException($"{d.Id}: the {hitch.Kind} hitch needs {Clearance} m to the rear tow point and winch.");
                }
            }
        }

        foreach (var coupling in Enum.GetValues<CouplingKind>())
        {
            if (Array.FindAll(d.Hitches, h => h.Kind.Accepts(coupling)).Length > 1)
            {
                throw new InvalidDataException($"{d.Id}: two hitches take the same {coupling} trailers.");
            }
        }
    }

    /// <summary>Within the outline of the vehicle, above its underside.</summary>
    private static void ValidateCargo(VehicleDefinition d)
    {
        const float Tolerance = 1e-3f;
        var c = d.Chassis;
        var cargo = d.Cargo;
        if (cargo.Length <= 0f || cargo.Width <= 0f || cargo.Top <= cargo.Bottom)
        {
            throw new InvalidDataException($"{d.Id}: cargo needs a positive length and width, and bottom < top.");
        }

        if (cargo.Liquid is { } liquid
            ? !CargoCatalog.IsBulk(liquid) || cargo.Litres < 0 || cargo.Litres > cargo.MaxVolume || cargo.Litres / CargoCatalog.Of(liquid).Volume * CargoCatalog.Of(liquid).Weight > cargo.MaxWeight
            : cargo.Litres != 0)
        {
            throw new InvalidDataException($"{d.Id}: a tank holds a liquid in bulk, its litres within its volume and maxWeight; other cargo has no litres.");
        }

        if (d.CargoHinged)
        {
            var (from, to, half) = RoomAt(d, cargo.Forward);
            if (cargo.Forward + (cargo.Length * 0.5f) > from + Tolerance || cargo.Forward - (cargo.Length * 0.5f) < to - Tolerance || MathF.Abs(cargo.Offset) + (cargo.Width * 0.5f) > half + Tolerance)
            {
                throw new InvalidDataException($"{d.Id}: the cargo box must stay within the hinged frame.");
            }

            return;
        }

        if (cargo.Bottom < c.CollisionBottom || cargo.Top > c.OverallHeight + Tolerance
            || MathF.Abs(cargo.Offset) + (cargo.Width * 0.5f) > (c.Width * 0.5f) + Tolerance
            || (d.Tipper == null && MathF.Abs(cargo.Forward - c.BodyForward) + (cargo.Length * 0.5f) > (c.Length * 0.5f) + Tolerance)) // A tipping bed may reach behind.
        {
            throw new InvalidDataException($"{d.Id}: the cargo box must stay within the vehicle.");
        }
    }

    /// <summary>Parts within the body's length and width, the engine and gearbox where their layout can drive an axle.</summary>
    private static void ValidateDriver(VehicleDefinition d)
    {
        var driver = d.Driver;
        var wheel = driver.Wheel;
        if (driver.Offset < 0f || MathF.Abs(driver.Offset + d.Chassis.CabOffset) >= d.CabHalfWidth || driver.TorsoTop.Y + SeatedBody.HeadRise + SeatedBody.HeadRadius >= d.Chassis.Height)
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
                || !Fits(d, engine.Block.Forward, part.Offset, half.X, part.Forward, half.Z))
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

        if (d.Tracks == null && engine.Layout is EngineLayout.Transverse or EngineLayout.Mid && (d.Driveline.FourWheelDrive || Array.FindAll(d.Axles, a => a.Driven).Length != 1
            || Array.Find(d.Axles, a => a.Driven)!.Suspension.IsBeam))
        {
            throw new InvalidDataException($"{d.Id}: a transverse or mid engine drives one axle, with independent suspension.");
        }
    }

    /// <summary>Front, rear and half width of the body, or of the hinged frame when what stands <paramref name="at"/> is on it.</summary>
    private static (float Front, float Rear, float HalfWidth) RoomAt(VehicleDefinition d, float at)
    {
        var c = d.Chassis;
        if (!d.IsHingedAt(at) && c.Undercarriage.Length > 0)
        {
            var under = c.UndercarriageEnds;
            return (under.Front, under.Rear, c.Undercarriage.Max(b => MathF.Abs(b.Offset) + (b.Width * 0.5f)));
        }

        if (!d.IsHingedAt(at))
        {
            return (c.BodyForward + (c.Length * 0.5f), c.BodyForward - (c.Length * 0.5f), c.Width * 0.5f);
        }

        var (front, rear) = d.Articulation!.Ends;
        return (front, rear, d.Articulation.Boxes.Max(b => MathF.Abs(b.Offset) + (b.Width * 0.5f)));
    }

    private static bool Fits(VehicleDefinition d, float at, float offset, float halfWidth, float forward, float halfLength)
    {
        var (front, rear, half) = RoomAt(d, at);
        return MathF.Abs(offset) + halfWidth <= half && forward + halfLength <= front && forward - halfLength >= rear;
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
            if (half.X <= 0f || half.Y <= 0f || half.Z <= 0f || tank.Height - half.Y <= 0f
                || !Fits(d, tank.Forward, tank.Offset, half.X, tank.Forward, half.Z))
            {
                throw new InvalidDataException($"{d.Id}: fuel tanks need positive sizes, above the ground and within the body's length and width.");
            }
        }

        if (d.Cycle == null) // On a motorcycle, the cap is on the tank.
        {
            ValidateFiller(d);
        }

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
        if (d.IsHingedAt(filler.Forward) || c.Undercarriage.Length > 0)
        {
            if (filler.IsOnTop(c) || !Array.Exists(d.IsHingedAt(filler.Forward) ? d.Articulation!.Boxes : c.Undercarriage, b => MathF.Abs(MathF.Abs(filler.Offset - b.Offset) - (b.Width * 0.5f)) < 0.011f
                && filler.Height - Half >= b.Bottom && filler.Height + Half <= b.Top && MathF.Abs(filler.Forward - b.Forward) + Half <= b.Length * 0.5f))
            {
                throw new InvalidDataException($"{d.Id}: the fuel filler goes on the side of a box of its frame.");
            }

            return;
        }

        var onBody = filler.IsOnTop(c)
            ? MathF.Abs(filler.Offset) + Half <= c.Width * 0.5f
            : filler.IsOnSide(c) && filler.Height - Half >= d.BodyBottom && filler.Height + Half <= c.BeltHeight;
        if (!onBody || MathF.Abs(filler.Forward - c.LowerForward) + Half > c.LowerLength * 0.5f)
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

            if (d.Trailer != null)
            {
                RequireOnDeck(d, w);
                continue;
            }

            if (d.IsHinged(w.Side) || d.Chassis.Undercarriage.Length > 0)
            {
                RequireOnEnd(d, d.IsHinged(w.Side) ? d.Articulation!.Boxes : d.Chassis.Undercarriage, w.Side, w.Position, WinchDefinition.DrumRadius, WinchDefinition.DrumHalfWidth, "winch");
                continue;
            }

            RequireOnBody(d, w.Side, w.Position, WinchDefinition.DrumRadius, WinchDefinition.DrumHalfWidth, "winch");
        }

        foreach (var point in d.TowPoints)
        {
            if (d.IsHinged(point.Side))
            {
                RequireOnEnd(d, d.Articulation!.Boxes, point.Side, point.Position, point.HalfSize, point.HalfSize, "tow point");
                continue;
            }

            if (d.Chassis.Undercarriage.Length > 0)
            {
                RequireOnEnd(d, d.Chassis.Undercarriage, point.Side, point.Position, point.HalfSize, point.HalfSize, "tow point");
                continue;
            }

            RequireOnBody(d, point.Side, point.Position, point.HalfSize, point.HalfSize, "tow point");
        }
    }

    /// <summary>Whole on the outer end of a box of a frame.</summary>
    private static void RequireOnEnd(VehicleDefinition d, BodyBoxDefinition[] boxes, VehicleSide side, Vector3 at, float halfHeight, float halfWidth, string part)
    {
        const float Tolerance = 0.006f;
        var outwards = side == VehicleSide.Front ? 1f : -1f;
        if (!Array.Exists(boxes, b => MathF.Abs(b.Forward + (outwards * b.Length * 0.5f) + at.Z) < Tolerance
            && MathF.Abs(at.X - b.Offset) + halfWidth < b.Width * 0.5f && at.Y - halfHeight > b.Bottom && at.Y + halfHeight < b.Top))
        {
            throw new InvalidDataException($"{d.Id}: the {side} {part} must stand whole on the end of a box of its frame.");
        }
    }

    /// <summary>The winch of a trailer stands at the front end of its floor and pulls loads up from the rear.</summary>
    private static void RequireOnDeck(VehicleDefinition d, WinchDefinition w)
    {
        const float FromFront = 1f;
        var c = d.Chassis;
        var front = c.BodyForward + (c.Length * 0.5f);
        if (w.Side != VehicleSide.Rear || w.Forward > front || w.Forward < front - FromFront || w.Height < (c.Neck?.Top ?? c.BeltHeight) + WinchDefinition.DrumRadius)
        {
            throw new InvalidDataException($"{d.Id}: the winch of a trailer faces the rear, on the floor, within {FromFront} m of its front end.");
        }
    }

    /// <summary>Whole on one face of the lower body, with a margin to its edges.</summary>
    private static void RequireOnBody(VehicleDefinition d, VehicleSide side, Vector3 at, float halfHeight, float halfWidth, string part)
    {
        const float Margin = 0.03f;
        const float Tolerance = 0.005f;
        var c = d.Chassis;
        var outside = side is VehicleSide.Left or VehicleSide.Right && at.Y < c.CollisionBottom && MathF.Abs(MathF.Abs(at.X) - (d.OverallWidth * 0.5f)) < Tolerance;
        if (d.Tracks is { } tracks && (outside || d.Turret is { CarriesBody: true } || at.Y < c.CollisionBottom))
        {
            RequireOnUndercarriage(tracks);
            return;
        }

        var halfLength = c.Length * 0.5f;
        var alongFace = side is VehicleSide.Front or VehicleSide.Rear;
        var lengthwise = -at.Z - c.BodyForward; // From the middle of the body.
        var bareEnd = side == VehicleSide.Rear && c.BareFrame > 0f; // On the plate that closes the frame.
        var halfWide = bareEnd ? Simulation.UnderbodyPart.FrameHalfWidth : c.Width * 0.5f;
        var bottom = bareEnd ? d.FrameTop - ChassisDefinition.FrameEndHeight : d.BodyBottom;
        var top = bareEnd ? d.FrameTop : c.BeltHeight;
        var (depth, face, across, room) = alongFace ? (MathF.Abs(lengthwise), halfLength, at.X, halfWide) : (MathF.Abs(at.X), c.Width * 0.5f, -at.Z - c.LowerForward, c.LowerLength * 0.5f);
        var outwards = Vector3.Dot(side.Outward(), at) > 0f;
        if (!outwards || MathF.Abs(depth - face) > Tolerance || MathF.Abs(across) + halfWidth + Margin > room
            || at.Y - halfHeight - Margin < bottom || at.Y + halfHeight + Margin > top)
        {
            throw new InvalidDataException($"{d.Id}: the {side} {part} must stand whole on the body's face, {Margin} m from its edges.");
        }

        // On the ends of the hull, or outside of the track frames.
        void RequireOnUndercarriage(TracksDefinition t)
        {
            var hull = d.Hull!;
            var good = side is VehicleSide.Left or VehicleSide.Right
                ? outside && Vector3.Dot(side.Outward(), at) > 0f && at.Y - halfHeight > t.BeltThickness && at.Y + halfHeight < t.Highest
                : MathF.Abs(MathF.Abs(-at.Z - hull.Forward) - (hull.Length * 0.5f)) < Tolerance && Vector3.Dot(side.Outward(), at) > 0f
                    && MathF.Abs(at.X) + halfWidth < hull.Width * 0.5f && at.Y - halfHeight > hull.Bottom && at.Y + halfHeight < hull.Top;
            if (!good)
            {
                throw new InvalidDataException($"{d.Id}: the {side} {part} must stand on the end of the hull, or on the outside of the track frames.");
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

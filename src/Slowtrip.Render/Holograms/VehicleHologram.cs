using System.Numerics;
using Slowtrip.Physics;
using Slowtrip.Render.Props;
using Slowtrip.Render.Vehicles;
using Slowtrip.Vehicles.Definitions;
using Slowtrip.Vehicles.Display;
using Slowtrip.Vehicles.Interiors;
using Slowtrip.Vehicles.Simulation;

namespace Slowtrip.Render.Holograms;

/// <summary>
/// Hologram geometry of a <see cref="VehicleBlueprint"/>: the same shapes as the vehicle in game, one hologram part
/// per blueprint part, in the same order, then the light of its lamps.
/// </summary>
public sealed partial class VehicleHologram
{
    private const int ScratchVertices = 40_000; // Largest part: a bogie's springs.
    private readonly SpringTraces _springs = new();
    private const int PipeSides = 12;
    private const float HeadReach = 6.5f; // m.
    private const float TailReach = 1.3f;

    // Only tells the differential's faces from its axle's, drawn together (VehicleDevRenderer.AddAxle).
    private static readonly Vector3 DifferentialMark = new(1f, 0f, 1f);

    private static readonly uint DifferentialPacked = VertexPacking.PackUnorm(DifferentialMark);
    private static readonly uint BeamPacked = VertexPacking.PackUnorm(VehicleDevRenderer.AxleColor);

    private static readonly Vector3 Plain = Vector3.One;

    private readonly PropVertex[] _solid = new PropVertex[ScratchVertices];
    private readonly PropVertex[] _shell = new PropVertex[ScratchVertices];

    /// <summary>Hologram part of the beams of the headlamps of <paramref name="blueprint"/>...</summary>
    public static int HeadBeams(VehicleBlueprint blueprint) => blueprint.Parts.Length;

    /// <summary>...and of the glow of its tail lamps.</summary>
    public static int TailBeams(VehicleBlueprint blueprint) => blueprint.Parts.Length + 1;

    /// <summary>Lines across a belt...</summary>
    public const int BeltLines = 32;

    /// <summary>...and how many places each goes through before that of the next: a part each, one shown at a time.</summary>
    public const int BeltPhases = 5;

    /// <summary>The lines across a belt at one of their places: after the beams of the lamps.</summary>
    public static int BeltPart(VehicleBlueprint blueprint, int side, int phase) => blueprint.Parts.Length + 2 + (side * BeltPhases) + phase; // side: the Index of the track part.

    public void Build(VehicleBlueprint blueprint, HologramMesh mesh)
    {
        mesh.Clear();
        var d = blueprint.Definition;
        for (var i = 0; i < blueprint.Parts.Length; i++)
        {
            AddPart(mesh, blueprint, i, d);
        }

        for (var a = 0; d.Cycle == null && d.Tracks == null && a < d.Axles.Length; a++)
        {
            AddAxle(mesh, blueprint, a);
        }

        if (d.Trailer == null)
        {
            AddBeams(mesh, HeadBeams(blueprint), d.Lights.Head, new Vector3(0f, -MathF.Sin(d.Lights.HeadPitch * MathF.PI / 180f), -1f) * HeadReach, new Vector2(1.7f, 0.75f));
        }

        AddBeams(mesh, TailBeams(blueprint), d.Lights.Tail, Vector3.UnitZ * TailReach, new Vector2(0.45f, 0.35f));
    }

    private static void AddBeams(HologramMesh mesh, int part, LampDefinition lamp, Vector3 reach, Vector2 spread)
    {
        for (var side = lamp.Offset > 0f ? -1f : 1f; side <= 1f; side += 2f) // One in the middle, one beam.
        {
            var from = lamp.Position(side) + new Vector3(0f, 0f, MathF.Sign(reach.Z) * lamp.Depth * 0.5f);
            mesh.AddBeam(part, from, from + reach, new Vector3(lamp.Width * 0.5f, 0f, 0f), new Vector3(0f, lamp.FaceHeight * 0.5f, 0f), spread);
        }
    }

    private void AddPart(HologramMesh mesh, VehicleBlueprint blueprint, int index, VehicleDefinition d)
    {
        ref readonly var part = ref blueprint.Parts[index];
        if (d.Cycle != null && AddCyclePart(mesh, blueprint, index))
        {
            return;
        }

        var solid = new PropMeshBuilder(_solid);
        Span<FurniturePiece> pieces = stackalloc FurniturePiece[FurnitureShape.MaxPieces];
        switch (part.Kind)
        {
            case BlueprintPartKind.Body:
                AddBody(mesh, index, d);
                return;
            case BlueprintPartKind.Frame when d.Tracks != null:
                TrackMesh.AddCrossBeams(ref solid, d, 0f, Matrix4x4.Identity);
                TrackDrivetrainMesh.AddTurntable(ref solid, d, Matrix4x4.Identity);
                Span<TrackChassis.Piece> chassis = stackalloc TrackChassis.Piece[TrackChassis.MostBoxes];
                foreach (ref readonly var piece in chassis[..TrackChassis.Build(d, chassis)])
                {
                    solid.AddBox(piece.Place, piece.HalfExtents, Plain);
                }

                break;
            case BlueprintPartKind.TrackShafts:
                var drive = blueprint.Layout.Tracks!;
                AddShaft(ref solid, mesh, index, part.Index == 0 ? drive.MainShaft : drive.CrossShafts[part.Index - 1]);
                break;
            case BlueprintPartKind.SteeringUnit:
                TrackDrivetrainMesh.AddSteeringUnit(ref solid, blueprint.Layout.Tracks!, Matrix4x4.Identity);
                break;
            case BlueprintPartKind.FinalDrives:
                TrackDrivetrainMesh.AddFinalDrives(ref solid, blueprint.Layout.Tracks!, Matrix4x4.Identity);
                break;
            case BlueprintPartKind.DriveMotors:
                TrackDrivetrainMesh.AddMotors(ref solid, blueprint.Layout.Tracks!, Matrix4x4.Identity);
                break;
            case BlueprintPartKind.Hoses:
                TrackDrivetrainMesh.AddHoses(ref solid, blueprint.Layout.Tracks!, Matrix4x4.Identity, Matrix4x4.Identity);
                break;
            case BlueprintPartKind.Turret:
                AddTurret(mesh, index, d.Turret!);
                return;
            case BlueprintPartKind.Tipper:
                TipperMesh.AddAxis(ref solid, d.Tipper!, Matrix4x4.Identity);
                var tipper = d.Tipper!;
                var bed = tipper.Bed;
                solid.AddBox(
                    new Vector3(bed.Offset - (bed.Width * 0.5f), bed.Bottom, -bed.Forward - (bed.Length * 0.5f)),
                    new Vector3(bed.Offset + (bed.Width * 0.5f), bed.Top, -bed.Forward + (bed.Length * 0.5f)),
                    Plain);
                for (var side = 0; tipper.Beams != null && side < 2; side++)
                {
                    var (center, half) = tipper.Beam(side);
                    solid.AddBox(center - half, center + half, Plain);
                }

                break;
            case BlueprintPartKind.HingedFrame:
                Span<PartBox> beams = stackalloc PartBox[ArticulationMesh.FrameBoxCount];
                ArticulationMesh.FrameBoxes(d, beams);
                foreach (ref readonly var beam in beams)
                {
                    solid.AddBox(beam.Min, beam.Max, Plain);
                }

                ArticulationMesh.AddHinge(ref solid, d.Articulation!, Matrix4x4.Identity, Matrix4x4.Identity, Matrix4x4.Identity);
                break;
            case BlueprintPartKind.HingedBody:
                foreach (var piece in d.Articulation!.Boxes)
                {
                    solid.AddBox(
                        new Vector3(piece.Offset - (piece.Width * 0.5f), piece.Bottom, -piece.Forward - (piece.Length * 0.5f)),
                        new Vector3(piece.Offset + (piece.Width * 0.5f), piece.Top, -piece.Forward + (piece.Length * 0.5f)),
                        Plain);
                }

                break;
            case BlueprintPartKind.Ram when d.Articulation is { } two && part.Index >= two.Rams.Length * 2:
                CabMountMesh.AddRam(ref solid, d.Turret!.Leveling!, part.Index - (two.Rams.Length * 2), Matrix4x4.Identity, Matrix4x4.Identity);
                break;
            case BlueprintPartKind.Ram when d.Articulation is { } folds:
                var steers = folds.Rams[part.Index / 2];
                var reached = RamPose.Of(steers, Matrix4x4.Identity, folds.ShutLength(steers));
                if (part.Index % 2 == 0)
                {
                    ArticulationMesh.AddBarrel(ref solid, steers, reached, Matrix4x4.Identity);
                }
                else
                {
                    ArticulationMesh.AddRod(ref solid, steers, reached.Heel, reached.Tip, Matrix4x4.Identity);
                }

                break;
            case BlueprintPartKind.Ram:
                var ram = d.Tipper!.Rams[part.Index / 2];
                var pose = RamPose.Of(ram, Matrix4x4.Identity);
                if (part.Index % 2 == 0)
                {
                    TipperMesh.AddBarrel(ref solid, ram, pose, Matrix4x4.Identity);
                }
                else
                {
                    TipperMesh.AddRod(ref solid, ram, pose.Heel, pose.Tip, Matrix4x4.Identity, Matrix4x4.Identity);
                }

                break;
            case BlueprintPartKind.Tailgate:
                TipperMesh.AddHinge(ref solid, d.Tipper!, Matrix4x4.Identity);
                goto default;
            case BlueprintPartKind.TrackWheel:
                Span<TrackCircle> circles = stackalloc TrackCircle[TrackPath.MostCircles];
                circles = circles[..TrackPath.Circles(d, part.Index % 2, blueprint.Wheels, 0f, circles)];
                TrackMesh.AddEnds(ref solid, d, part.Index % 2, circles, 0f, Matrix4x4.Identity, part.Index / 2);
                break;
            case BlueprintPartKind.Track:
                AddTrack(mesh, index, blueprint, part.Index);
                return;
            case BlueprintPartKind.Suspension when d.Tracks != null:
                _springs.Clear();
                TrackMesh.AddSuspension(ref solid, d, part.Index, blueprint.Wheels, Matrix4x4.Identity, _springs);
                mesh.AddSolid(index, _solid.AsSpan(0, solid.Count), 0.7f);
                AddSprings(mesh, index);
                return;
            case BlueprintPartKind.Frame:
                Span<PartBox> boxes = stackalloc PartBox[VehicleDevRenderer.MaxFrameBoxes];
                foreach (ref readonly var box in boxes[..VehicleDevRenderer.FrameBoxes(d, boxes)])
                {
                    solid.AddBox(box.Min, box.Max, Plain);
                }

                if (d.Turret?.Leveling is { } leveling)
                {
                    CabMountMesh.AddPlate(ref solid, d, leveling, Matrix4x4.Identity, Matrix4x4.Identity);
                }

                foreach (var under in d.Chassis.Undercarriage)
                {
                    solid.AddBox(
                        new Vector3(under.Offset - (under.Width * 0.5f), under.Bottom, -under.Forward - (under.Length * 0.5f)),
                        new Vector3(under.Offset + (under.Width * 0.5f), under.Top, -under.Forward + (under.Length * 0.5f)),
                        Plain);
                }

                break;
            case BlueprintPartKind.EngineBay:
                solid.AddBox(part.Center - part.HalfExtents, part.Center + part.HalfExtents, Plain);
                mesh.AddSolid(index, _solid.AsSpan(0, solid.Count), 0.5f, dashed: true);
                return;
            case BlueprintPartKind.Engine:
                solid.AddBox(blueprint.Layout.Engine.Min, blueprint.Layout.Engine.Max, Plain);
                if (blueprint.Layout.Sump is { } sump)
                {
                    solid.AddBox(sump.Min, sump.Max, Plain);
                }

                break;
            case BlueprintPartKind.Radiator:
                solid.AddBox(part.Center - part.HalfExtents, part.Center + part.HalfExtents, Plain);
                break;
            case BlueprintPartKind.Fan:
                DrivetrainMesh.AddFan(ref solid, blueprint.Layout.Fan, 0f, Matrix4x4.Identity);
                mesh.AddCircle(index, part.Center, Vector3.UnitZ, part.HalfExtents.X, 32, 0.6f);
                break;
            case BlueprintPartKind.Exhaust:
                DrivetrainMesh.AddExhaust(ref solid, d.Engine.Exhaust, Plain, Matrix4x4.Identity);
                mesh.AddSolid(index, _solid.AsSpan(0, solid.Count), 0f);
                Span<(Vector3 A, Vector3 B)> edges = stackalloc (Vector3, Vector3)[DrivetrainMesh.MaxExhaustEdges];
                foreach (var (from, to) in edges[..DrivetrainMesh.ExhaustEdges(d.Engine.Exhaust, edges)])
                {
                    mesh.AddLine(index, from, to);
                }

                return;
            case BlueprintPartKind.InputShaft:
                AddShaft(ref solid, mesh, index, blueprint.Shafts[blueprint.Layout.InputShaft]);
                break;
            case BlueprintPartKind.Propshaft:
                AddShaft(ref solid, mesh, index, blueprint.Shafts[part.Index]);
                if (part.Index == blueprint.Layout.HingeShaft)
                {
                    DrivetrainMesh.AddJoint(ref solid, blueprint.Shafts[part.Index], 0f, Matrix4x4.Identity);
                }

                break;
            case BlueprintPartKind.HalfShaft:
                AddShaft(ref solid, mesh, index, blueprint.Shafts[blueprint.Layout.HalfShaft(part.Index)]);
                break;
            case BlueprintPartKind.Differential:
                AddPinions(ref solid, blueprint, part.Index);
                AddGreatCircles(mesh, index, part, 0.7f);
                break;
            case BlueprintPartKind.AxleBeam or BlueprintPartKind.Suspension:
                return; // With their axle.
            case BlueprintPartKind.Wheel:
                AddWheel(mesh, index, part, d.Axles[part.Index / 2].Wheel);
                return;
            case BlueprintPartKind.Tire:
                AddTire(mesh, index, part, d.Axles[part.Index / 2].Wheel);
                return;
            case BlueprintPartKind.FuelFiller:
                solid.AddBox(part.Center - part.HalfExtents, part.Center + part.HalfExtents, Plain);
                mesh.AddLine(index, d.Fuel.Filler.Position, d.Fuel.NeckEnd);
                break;
            case BlueprintPartKind.FuelTank:
                if (d.Fuel.Tanks[part.Index].Shape == FuelTankShape.Cylinder)
                {
                    solid.AddCylinder(VehicleDevRenderer.LyingAlong(part.Center), part.HalfExtents.X, part.HalfExtents.Z, VehicleDevRenderer.TankSegments, Plain, Plain, Plain);
                }
                else
                {
                    goto default;
                }

                break;
            case BlueprintPartKind.Cargo when d.Cargo.Liquid != null:
                solid.AddCylinder(Oval(part.Center, part.HalfExtents), 1f, part.HalfExtents.Z, VehicleDevRenderer.TankSegments, Plain, Plain, Plain);
                mesh.AddSolid(index, _solid.AsSpan(0, solid.Count), 0.9f, dashed: true);
                return;
            case BlueprintPartKind.Cargo:
                solid.AddBox(part.Center - part.HalfExtents, part.Center + part.HalfExtents, Plain);
                mesh.AddSolid(index, _solid.AsSpan(0, solid.Count), 0.9f, dashed: true);
                return;
            case BlueprintPartKind.Headlamps or BlueprintPartKind.TailLamps:
                var lamp = part.Kind == BlueprintPartKind.Headlamps ? d.Lights.Head : d.Lights.Tail;
                VehicleDevRenderer.AddLamp(ref solid, lamp, -1f, Matrix4x4.Identity, Plain);
                VehicleDevRenderer.AddLamp(ref solid, lamp, 1f, Matrix4x4.Identity, Plain);
                break;
            case BlueprintPartKind.Winch:
                TowingMesh.AddWinch(ref solid, d.Winches[part.Index], Matrix4x4.Identity);
                AddCoils(mesh, index, part);
                break;
            case BlueprintPartKind.TowPoint:
                TowingMesh.AddTowPoint(ref solid, d.TowPoints[part.Index], Matrix4x4.Identity);
                break;
            case BlueprintPartKind.Door:
                AddDoor(mesh, index, d, d.Interior!.Doors[part.Index / DoorShape.MaxLeaves], part.Index % DoorShape.MaxLeaves);
                return;
            case BlueprintPartKind.Hitch:
                var hitch = d.Hitches[part.Index];
                TowingMesh.AddHitch(ref solid, d, hitch, hitch.Height, Matrix4x4.Identity);
                break;
            case BlueprintPartKind.Coupler when d.Trailer!.Coupling == CouplingKind.Gooseneck:
                TrailerMesh.AddPost(ref solid, d, d.Trailer.Coupler, d.Trailer.CouplerHeight, Matrix4x4.Identity);
                break;
            case BlueprintPartKind.Coupler:
                TrailerMesh.AddCoupler(ref solid, d, d.Trailer!, d.Trailer!.Coupler, Matrix4x4.Identity);
                break;
            case BlueprintPartKind.Drawbar:
                AddDrawbar(ref solid, d, d.Trailer!);
                break;
            case BlueprintPartKind.LandingLegs when part.Index == 0:
                TrailerMesh.AddLegs(ref solid, d.Trailer!.Legs, 0f, 0f, Matrix4x4.Identity);
                break;
            case BlueprintPartKind.LandingLegs when part.Index == VehicleBlueprint.Stands:
                for (var side = 0; side < 2; side++)
                {
                    DeckMesh.AddStand(ref solid, Vehicle.StandTop(d.Chassis, side), 0f, Matrix4x4.Identity);
                }

                break;
            case BlueprintPartKind.LandingLegs:
                TrailerMesh.AddSheaths(ref solid, d.Trailer!.Legs, Matrix4x4.Identity);
                break;
            case BlueprintPartKind.Deck:
                AddDeck(mesh, index, d);
                return;
            case BlueprintPartKind.Ramp:
                var deck = d.Trailer!.Deck!;
                var stowed = deck.Ramps.Stow == RampStow.Upright;
                AddTurned(ref solid, part.Index < 2
                    ? deck.Ramp(d.Chassis, part.Index, stowed ? 1f : 0f, stowed ? 1f : 0f, stowed ? RampMotion.Upright : 0f)
                    : deck.NeckRamp(d.Chassis, part.Index - 2, deck.NeckRampDown(d.Chassis)));
                break;
            case >= BlueprintPartKind.Bed when part.Index >= d.Interior!.Furniture.Length: // Of the shower: its door, a plain box.
                goto default;
            case >= BlueprintPartKind.Bed:
                foreach (ref readonly var piece in pieces[..FurnitureShape.Build(d.Interior!.Furniture[part.Index], on: false, pieces)])
                {
                    solid.AddBox(piece.Center - piece.HalfExtents, piece.Center + piece.HalfExtents, Plain);
                }

                mesh.AddSolid(index, _solid.AsSpan(0, solid.Count), 0.6f);
                return;
            case BlueprintPartKind.Seat:
                CockpitMesh.AddSeat(ref solid, d.Driver, Matrix4x4.Identity);
                mesh.AddSolid(index, _solid.AsSpan(0, solid.Count), 0.7f);
                return;
            case BlueprintPartKind.SteeringWheel:
                CockpitMesh.AddSteeringWheel(ref solid, d.Driver, 0f, Matrix4x4.Identity);
                AddRim(mesh, index, d.Driver);
                mesh.AddSolid(index, _solid.AsSpan(0, solid.Count), 0.6f);
                return;
            case BlueprintPartKind.CenterOfMass:
                solid.AddSphere(part.Center, part.HalfExtents.X, 12, 24, Plain);
                mesh.AddSolid(index, _solid.AsSpan(0, solid.Count), 0f);
                AddGreatCircles(mesh, index, part, 1f);
                return;
            default:
                solid.AddBox(part.Center - part.HalfExtents, part.Center + part.HalfExtents, Plain);
                break;
        }

        mesh.AddSolid(index, _solid.AsSpan(0, solid.Count));
    }

    /// <summary>A belt and the frame in it, as they stand at rest.</summary>
    private void AddTrack(HologramMesh mesh, int index, VehicleBlueprint blueprint, int side)
    {
        var d = blueprint.Definition;
        Span<TrackCircle> circles = stackalloc TrackCircle[TrackPath.MostCircles];
        float thickness, width, x;
        if (d.Tracks is { } belt)
        {
            circles = circles[..TrackPath.Circles(d, side, blueprint.Wheels, 0f, circles)];
            var solid = new PropMeshBuilder(_solid);
            TrackMesh.AddTrackFrame(ref solid, d, side, circles, Matrix4x4.Identity);
            mesh.AddSolid(index, _solid.AsSpan(0, solid.Count), 0.45f);
            (thickness, width, x) = (belt.BeltThickness, belt.BeltWidth, (side == 0 ? -0.5f : 0.5f) * d.Axles[0].Track);
        }
        else // Round the two wheels of one side of a bogie.
        {
            var axle = blueprint.BogieAxle(side);
            var wheel = (axle * 2) + (side % 2);
            var (front, rear) = (blueprint.Wheels[wheel].Center, blueprint.Wheels[(d.BogiePartner(axle) * 2) + (side % 2)].Center);
            circles = circles[..2];
            circles[0] = new TrackCircle(new Vector2(-front.Z, front.Y), d.Axles[axle].Wheel.Radius);
            circles[1] = new TrackCircle(new Vector2(-rear.Z, rear.Y), d.Axles[axle].Wheel.Radius);
            (thickness, width, x) = (d.BogieTracks!.Thickness, d.BogieTracks.Width, front.X);
        }

        // The belt as its two edges, and lines across it: every link would be a blaze of lines. Those go round: a part for each of the places they pass through.
        const float Edge = 0.9f;
        const float Across = 0.8f;
        Span<Vector2> points = stackalloc Vector2[TrackPath.MostPoints];
        points = points[..TrackPath.Build(circles, thickness, points)];
        var half = width * 0.5f;
        var step = TrackPath.Length(points) / BeltLines / BeltPhases;
        var (passed, line) = (0f, 0);
        for (var i = 0; i < points.Length; i++)
        {
            var (from, to) = (points[i], points[(i + 1) % points.Length]);
            var run = Vector2.Distance(from, to);
            mesh.AddLine(index, At(from, -1f), At(to, -1f), Edge);
            mesh.AddLine(index, At(from, 1f), At(to, 1f), Edge);
            for (; line < BeltLines * BeltPhases && line * step < passed + run; line++)
            {
                var at = Vector2.Lerp(from, to, ((line * step) - passed) / run);
                mesh.AddLine(BeltPart(blueprint, side, line % BeltPhases), At(at, -1f), At(at, 1f), Across);
            }

            passed += run;
        }

        Vector3 At(Vector2 point, float end) => new(x + (end * half), point.Y, -point.X);
    }

    /// <summary>The cable wound on a drum, and spokes on its ends: they show it turning.</summary>
    private static void AddCoils(HologramMesh mesh, int index, in BlueprintPart part)
    {
        const int Coils = 9;
        const int Spokes = 3;
        for (var i = 1; i < Coils; i++)
        {
            var along = part.HalfExtents.X * ((2f * i / Coils) - 1f);
            mesh.AddCircle(index, part.Center + new Vector3(along, 0f, 0f), Vector3.UnitX, part.HalfExtents.Y, 24, 0.35f);
        }

        for (var i = 0; i < Spokes; i++)
        {
            var end = new Vector3(part.HalfExtents.X, 0f, 0f);
            var rim = Radial(i, Spokes) * part.HalfExtents.Y;
            mesh.AddLine(index, part.Center - end, part.Center - end + rim, 0.8f);
            mesh.AddLine(index, part.Center + end, part.Center + end + rim, 0.8f);
            mesh.AddLine(index, part.Center - end + rim, part.Center + end + rim, 0.8f);
        }
    }

    /// <summary>The rim of a steering wheel is a tube, without edges: its inner and outer outlines draw it.</summary>
    private static void AddRim(HologramMesh mesh, int index, DriverDefinition driver)
    {
        const int Segments = 32;
        var toVehicle = SteeringGrip.WheelToVehicle(driver);
        for (var side = -1f; side <= 1f; side += 2f)
        {
            var share = 1f + (side * driver.Wheel.Thickness * 0.5f / driver.Wheel.Radius);
            for (var i = 0; i < Segments; i++)
            {
                mesh.AddLine(index, Point(i), Point(i + 1));
            }

            Vector3 Point(int i) => Vector3.Transform(SteeringGrip.Rim(driver.Wheel, MathF.Tau * i / Segments) * share, toVehicle);
        }
    }

    /// <summary>A ball has no edges: these draw it.</summary>
    private static void AddGreatCircles(HologramMesh mesh, int index, in BlueprintPart part, float brightness)
    {
        for (var axis = 0; axis < 3; axis++)
        {
            mesh.AddCircle(index, part.Center, axis == 0 ? Vector3.UnitX : axis == 1 ? Vector3.UnitY : Vector3.UnitZ, part.HalfExtents.X, 24, brightness);
        }
    }

    /// <summary>The lower body and the boxes on it, but for the cab.</summary>
    private void AddBody(HologramMesh mesh, int index, VehicleDefinition d)
    {
        var c = d.Chassis;
        var solid = new PropMeshBuilder(_solid);
        var half = c.Width * 0.5f;
        if (d.IsOneVolume)
        {
            AddVan(mesh, index, d);
            return;
        }

        solid.AddBox(new Vector3(-half, d.BodyBottom, -c.LowerForward - (c.LowerLength * 0.5f)), new Vector3(half, c.BeltHeight, -c.LowerForward + (c.LowerLength * 0.5f)), Plain);
        if (d.Trailer?.Body == TrailerBody.Curtain)
        {
            AddPosts(mesh, index, new BodyBoxDefinition { Forward = c.BodyForward, Length = c.Length, Width = c.Width, Bottom = c.CollisionBottom, Top = c.BeltHeight });
        }

        foreach (var box in c.Boxes)
        {
            if (d.Trailer?.Body == TrailerBody.Tank)
            {
                AddTank(mesh, index, box);
                continue;
            }

            solid.AddBox(
                new Vector3(box.Offset - (box.Width * 0.5f), box.Bottom, -box.Forward - (box.Length * 0.5f)),
                new Vector3(box.Offset + (box.Width * 0.5f), box.Top, -box.Forward + (box.Length * 0.5f)),
                Plain);
            if (box.Curtain)
            {
                AddPosts(mesh, index, box);
            }
        }

        mesh.AddSolid(index, _solid.AsSpan(0, solid.Count));
    }

    /// <summary>Its boxes and its barrel, straight ahead.</summary>
    private void AddTurret(HologramMesh mesh, int index, TurretDefinition turret)
    {
        var solid = new PropMeshBuilder(_solid);
        TrackDrivetrainMesh.AddRing(ref solid, turret, Matrix4x4.Identity);
        foreach (var box in turret.Barrel is { } barrel ? [.. turret.Boxes, barrel] : turret.Boxes)
        {
            solid.AddBox(
                new Vector3(box.Offset - (box.Width * 0.5f), box.Bottom, -turret.Forward - box.Forward - (box.Length * 0.5f)),
                new Vector3(box.Offset + (box.Width * 0.5f), box.Top, -turret.Forward - box.Forward + (box.Length * 0.5f)),
                Plain);
        }

        mesh.AddSolid(index, _solid.AsSpan(0, solid.Count));
    }

    /// <summary>The posts along the curtains of a box.</summary>
    private static void AddPosts(HologramMesh mesh, int index, BodyBoxDefinition box)
    {
        var bays = BodyBoxDefinition.CurtainBays(box.Length);
        for (var post = 1; post < bays; post++)
        {
            var z = -box.Forward + (box.Length * ((post / (float)bays) - 0.5f));
            for (var side = -1f; side <= 1f; side += 2f)
            {
                mesh.AddLine(index, new Vector3(side * box.Width * 0.5f, box.Bottom, z), new Vector3(side * box.Width * 0.5f, box.Top, z));
            }
        }
    }

    /// <summary>The cylinder of radius 1 along X onto an oval tank, whose length it keeps.</summary>
    private static Matrix4x4 Oval(Vector3 center, Vector3 half) =>
        VehicleDevRenderer.LyingAlong(Vector3.Zero) * Matrix4x4.CreateScale(half.X, half.Y, 1f) * Matrix4x4.CreateTranslation(center);

    /// <summary>An oval tank with its hoops and the seams along it.</summary>
    private static void AddTank(HologramMesh mesh, int index, BodyBoxDefinition box)
    {
        const int Hoops = 5;
        const int Segments = 32;
        const int Seams = 8; // One every so many segments.
        var half = new Vector2(box.Width, box.Top - box.Bottom) * 0.5f;
        var front = new Vector3(0f, (box.Top + box.Bottom) * 0.5f, -box.Forward - (box.Length * 0.5f));
        for (var s = 0; s < Segments; s++)
        {
            var from = front + Rim(s);
            var to = front + Rim(s + 1);
            for (var hoop = 0; hoop < Hoops; hoop++)
            {
                var along = new Vector3(0f, 0f, box.Length * hoop / (Hoops - 1));
                mesh.AddLine(index, from + along, to + along, hoop is 0 or Hoops - 1 ? 1f : 0.5f);
            }

            if (s % Seams == 0)
            {
                mesh.AddLine(index, from, from + new Vector3(0f, 0f, box.Length), 0.7f);
            }
        }

        Vector3 Rim(int step)
        {
            var (sin, cos) = MathF.SinCos(MathF.Tau * step / Segments);
            return new Vector3(cos * half.X, sin * half.Y, 0f);
        }
    }

    private static void AddTurned(ref PropMeshBuilder solid, in ColliderBox box) =>
        solid.AddBox(Matrix4x4.CreateFromQuaternion(box.Rotation) * Matrix4x4.CreateTranslation(box.Center), box.HalfExtents, Plain);

    private static void AddDrawbar(ref PropMeshBuilder solid, VehicleDefinition d, TrailerDefinition trailer)
    {
        for (var side = -1f; side <= 1f; side += 2f)
        {
            AddTurned(ref solid, Vehicle.DrawbarBeam(d, trailer.Coupler, side));
            if (trailer.DrawbarRoot is { } root)
            {
                AddTurned(ref solid, Vehicle.DrawbarHanger(d, root, side));
            }
        }
    }

    /// <summary>The boxes wheels ride on in outline, the plates on them and the fenders.</summary>
    private void AddDeck(HologramMesh mesh, int index, VehicleDefinition d)
    {
        var floors = d.Trailer!.Deck!.Floors(d.Chassis);
        var solid = new PropMeshBuilder(_solid);
        foreach (var floor in floors)
        {
            solid.AddBox(floor.Center - floor.HalfExtents, floor.Center + floor.HalfExtents, Plain);
        }

        mesh.AddSolid(index, _solid.AsSpan(0, solid.Count));
        solid = new PropMeshBuilder(_solid);
        DeckMesh.AddFloors(ref solid, d, floors, Matrix4x4.Identity);
        mesh.AddSolid(index, _solid.AsSpan(0, solid.Count), 0.4f);
    }

    /// <summary>A leaf of an outer door, closed, and its glass, flat.</summary>
    private void AddDoor(HologramMesh mesh, int index, VehicleDefinition d, DoorDefinition door, int leaf)
    {
        var solid = new PropMeshBuilder(_solid);
        Span<(Vector3 A, Vector3 B)> edges = stackalloc (Vector3, Vector3)[8];
        var face = DoorShape.Face(door, DoorShape.Leaf(d, door, leaf, 0f));
        solid.AddBox(face.Center - face.HalfExtents, face.Center + face.HalfExtents, Plain);
        var count = VanOutline.Rectangle(face, edges);
        if (InteriorMesh.Pane(door, face) is { } pane)
        {
            count += VanOutline.Rectangle(new ColliderBox(pane.Center, pane.HalfExtents), edges[count..]);
        }

        foreach (var (a, b) in edges[..count])
        {
            mesh.AddLine(index, a, b);
        }

        mesh.AddSolid(index, _solid.AsSpan(0, solid.Count), 0f);
    }

    /// <summary>One volume, in lines (<see cref="VanOutline"/>); faint faces, and the floor and windows of its room.</summary>
    private void AddVan(HologramMesh mesh, int index, VehicleDefinition d)
    {
        var c = d.Chassis;
        var half = c.Width * 0.5f;
        var solid = new PropMeshBuilder(_solid);
        solid.AddBox(new Vector3(-half, c.CollisionBottom, -c.LowerForward - (c.LowerLength * 0.5f)), new Vector3(half, c.BeltHeight, -c.LowerForward + (c.LowerLength * 0.5f)), Plain);
        mesh.AddSolid(index, _solid.AsSpan(0, solid.Count), 0f);
        Span<(Vector3 A, Vector3 B)> outline = stackalloc (Vector3, Vector3)[VanOutline.MostSegments];
        foreach (var (a, b) in outline[..VanOutline.Build(d, outline)])
        {
            mesh.AddLine(index, a, b);
        }

        if (d.Interior is not { } room)
        {
            return;
        }

        solid = new PropMeshBuilder(_solid);
        solid.AddBox(new Vector3(-room.HalfWidth, room.Floor - InteriorMesh.FloorThickness, -room.Front), new Vector3(room.HalfWidth, room.Floor, -room.Rear), Plain);
        foreach (var window in room.Windows)
        {
            var pane = InteriorMesh.Pane(d, window);
            solid.AddBox(pane.Min, pane.Max, Plain);
        }

        mesh.AddSolid(index, _solid.AsSpan(0, solid.Count), 0.6f);
    }

    /// <summary>Beam, arms and springs of an axle; the differential's ball goes to its own part.</summary>
    private void AddAxle(HologramMesh mesh, VehicleBlueprint blueprint, int axle)
    {
        var d = blueprint.Definition;
        var wheelBogie = d.Axles[axle].Suspension.Kind == SuspensionKind.WheelBogie;
        if (wheelBogie && d.BogiePartner(axle) < axle)
        {
            return; // With the first axle of its bogie.
        }

        Span<WheelLayout> sides = stackalloc WheelLayout[d.WheelCount];
        for (var i = 0; i < sides.Length; i++)
        {
            sides[i] = new WheelLayout { Side = i % 2 == 0 ? -1f : 1f, Axle = i / 2 };
        }

        var solid = new PropMeshBuilder(_solid);
        var shell = new PropMeshBuilder(_shell);
        _springs.Clear();
        VehicleDevRenderer.AddAxle(ref solid, ref shell, d, axle, blueprint.Wheels, sides, DifferentialMark, Matrix4x4.Identity, _springs);
        var beam = solid.Count; // A bogie's hubs, in the same colour, go with its springs.
        if (d.BogiePartner(axle) > axle && !wheelBogie)
        {
            VehicleDevRenderer.AddBogie(ref solid, ref shell, d, axle, blueprint.Wheels, Matrix4x4.Identity);
        }

        const float Brightness = 0.9f;
        const float Shortest = 0.1f; // Leaves keep their edges, not the joints between their segments.
        var suspension = d.Axles[axle].Suspension.Kind == SuspensionKind.FixedAxle ? IndexOf(blueprint, BlueprintPartKind.AxleBeam, axle) : IndexOf(blueprint, BlueprintPartKind.Suspension, axle); // Bolted: nothing but its beam.
        mesh.AddSolid(suspension, _solid.AsSpan(0, beam), Brightness, shortest: Shortest, without: [DifferentialPacked, BeamPacked]);
        mesh.AddSolid(suspension, _solid.AsSpan(beam, solid.Count - beam), Brightness * 0.6f, shortest: Shortest); // Thicker packs.
        mesh.AddSolid(suspension, _shell.AsSpan(0, shell.Count), Brightness, shortest: Shortest);
        AddSprings(mesh, suspension);
        if (d.Axles[axle].Suspension.IsBeam)
        {
            var index = IndexOf(blueprint, BlueprintPartKind.AxleBeam, axle);
            mesh.AddSolid(index, _solid.AsSpan(0, beam), 0.8f, only: BeamPacked);
            ref readonly var part = ref blueprint.Parts[index];
            for (var side = -1f; side <= 1f; side += 2f) // A tube has no lines of its own along it: two, as in a drawing.
            {
                var along = new Vector3(part.HalfExtents.X, 0f, 0f);
                var edge = part.Center + new Vector3(0f, side * part.HalfExtents.Y, 0f);
                mesh.AddLine(index, edge - along, edge + along, 0.8f);
            }
        }

        if (d.HasDifferential(axle))
        {
            mesh.AddSolid(IndexOf(blueprint, BlueprintPartKind.Differential, axle), _solid.AsSpan(0, solid.Count), 0f, only: DifferentialPacked);
        }
    }

    /// <summary>A coil as its wire, an air bag as rings joined by four lines.</summary>
    private void AddSprings(HologramMesh mesh, int index)
    {
        const int StepsPerTurn = 16;
        const int Rings = 5;
        foreach (var (from, to, radius, turns) in _springs.Items)
        {
            var along = to - from;
            var axis = Vector3.Normalize(along);
            var u = Vector3.Normalize(Vector3.Cross(axis, MathF.Abs(axis.Y) < 0.9f ? Vector3.UnitY : Vector3.UnitX)) * radius;
            var v = Vector3.Cross(axis, u);
            if (turns > 0)
            {
                var previous = from + u;
                for (var i = 1; i <= turns * StepsPerTurn; i++)
                {
                    var (sin, cos) = MathF.SinCos(MathF.Tau * i / StepsPerTurn);
                    var point = from + (along * ((float)i / (turns * StepsPerTurn))) + (u * cos) + (v * sin);
                    mesh.AddLine(index, previous, point);
                    previous = point;
                }

                continue;
            }

            for (var i = 0; i < Rings; i++)
            {
                mesh.AddCircle(index, from + (along * ((float)i / (Rings - 1))), axis, radius, StepsPerTurn);
            }

            mesh.AddLine(index, from + u, to + u);
            mesh.AddLine(index, from - u, to - u);
            mesh.AddLine(index, from + v, to + v);
            mesh.AddLine(index, from - v, to - v);
        }
    }

    private static int IndexOf(VehicleBlueprint blueprint, BlueprintPartKind kind, int index)
    {
        for (var i = 0; i < blueprint.Parts.Length; i++)
        {
            if (blueprint.Parts[i].Kind == kind && blueprint.Parts[i].Index == index)
            {
                return i;
            }
        }

        throw new ArgumentException($"No {kind} {index} in {blueprint.Definition.Id}.");
    }

    private static void AddPinions(ref PropMeshBuilder solid, VehicleBlueprint blueprint, int axle)
    {
        for (var a = 0; a < blueprint.Definition.Axles.Length; a++)
        {
            var shaft = blueprint.Shafts[a];
            shaft.PinionAtEnd &= a == axle;
            shaft.PinionAtStart &= blueprint.Layout.SourceOf(a) == axle;
            if (shaft.Radius > 0f)
            {
                DrivetrainMesh.AddPinions(ref solid, shaft, Plain, Plain, Matrix4x4.Identity);
            }
        }
    }

    /// <summary>A pipe with two lines winding round it, that show it turning, and a joint at each end.</summary>
    private static void AddShaft(ref PropMeshBuilder solid, HologramMesh mesh, int index, in ShaftPose shaft)
    {
        solid.AddRod(shaft.Start, shaft.End, shaft.Radius, PipeSides, Plain);
        var along = shaft.End - shaft.Start;
        var length = along.Length();
        var axis = along / length;
        var u = Vector3.Normalize(Vector3.Cross(axis, MathF.Abs(axis.Y) < 0.9f ? Vector3.UnitY : Vector3.UnitX)) * shaft.Radius;
        var v = Vector3.Cross(axis, u);
        var steps = Math.Max(4, (int)(length / 0.05f));
        for (var strand = 0; strand < 2; strand++)
        {
            var previous = Vector3.Zero;
            for (var i = 0; i <= steps; i++)
            {
                var (sin, cos) = MathF.SinCos((strand * MathF.PI) + (length * i / steps * 7f));
                var point = shaft.Start + (along * ((float)i / steps)) + (u * cos) + (v * sin);
                if (i > 0)
                {
                    mesh.AddLine(index, previous, point, 0.9f);
                }

                previous = point;
            }
        }

        mesh.AddCircle(index, shaft.Start + (axis * 0.02f), axis, shaft.Radius * 1.6f, 16, 0.9f);
        mesh.AddCircle(index, shaft.End - (axis * 0.02f), axis, shaft.Radius * 1.6f, 16, 0.9f);
    }

    /// <summary>Tread as rings joined by its lugs, and the sidewalls down to the rim; the inboard one is left plain, for clarity.</summary>
    private void AddTire(HologramMesh mesh, int index, in BlueprintPart part, WheelDefinition wheel)
    {
        const int Segments = 40;
        const int Lugs = 20;
        var center = part.Center;
        var half = wheel.Width * 0.5f;
        var outboard = MathF.Sign(center.X);
        var shoulder = float.Lerp(wheel.RimFlangeRadius, wheel.Radius, 0.88f);
        var solid = new PropMeshBuilder(_solid);
        for (var side = -1f; side <= 1f; side += 2f)
        {
            var face = new Vector3(side * half, 0f, 0f);
            var tread = new Vector3(side * half * 0.75f, 0f, 0f);
            for (var i = 0; i < Segments; i++)
            {
                var a = Radial(i, Segments);
                var b = Radial(i + 1, Segments);
                var inside = center + ((a + b) * wheel.RimFlangeRadius * 0.5f);
                solid.AddQuad(center + (a * wheel.Radius), center + (b * wheel.Radius), center + tread + (b * wheel.Radius), center + tread + (a * wheel.Radius), inside, Plain);
                solid.AddQuad(center + tread + (a * wheel.Radius), center + tread + (b * wheel.Radius), center + face + (b * shoulder), center + face + (a * shoulder), inside, Plain);
                solid.AddQuad(center + face + (a * shoulder), center + face + (b * shoulder), center + face + (b * wheel.RimFlangeRadius), center + face + (a * wheel.RimFlangeRadius), inside, Plain);
            }

            mesh.AddCircle(index, center + tread, Vector3.UnitX, wheel.Radius, Segments, outboard == side ? 1f : 0.45f);
            if (side == outboard)
            {
                mesh.AddCircle(index, center + face, Vector3.UnitX, shoulder, Segments, 0.45f);
            }

            for (var i = 0; i < Lugs; i++)
            {
                var lug = Radial(i, Lugs);
                mesh.AddLine(index, center + (tread * 0.15f) + (Radial(i + (side * 0.25f), Lugs) * wheel.Radius), center + tread + (lug * wheel.Radius), 0.5f);
                if (side == outboard)
                {
                    mesh.AddLine(index, center + tread + (lug * wheel.Radius), center + face + (lug * shoulder), 0.35f);
                }
            }
        }

        mesh.AddSolid(index, _solid.AsSpan(0, solid.Count), 0f);
    }

    /// <summary>Rim with five spokes, on its outboard face only: seen through one another, two would be a tangle.</summary>
    private void AddWheel(HologramMesh mesh, int index, in BlueprintPart part, WheelDefinition wheel)
    {
        const int Segments = 40;
        const int Spokes = 5;
        var center = part.Center;
        var half = wheel.Width * 0.5f;
        var solid = new PropMeshBuilder(_solid);
        solid.AddCylinder(Matrix4x4.CreateTranslation(center), wheel.RimFlangeRadius, half * 0.8f, Segments, Plain, Plain, Plain);
        mesh.AddSolid(index, _solid.AsSpan(0, solid.Count), 0f);
        var face = new Vector3(MathF.Sign(center.X) * half, 0f, 0f);
        mesh.AddCircle(index, center + face, Vector3.UnitX, wheel.RimFlangeRadius, Segments, 0.9f);
        mesh.AddCircle(index, center + (face * 0.8f), Vector3.UnitX, wheel.RimFlangeRadius * 0.25f, 16, 0.7f);
        for (var i = 0; i < Spokes; i++)
        {
            for (var edge = -1f; edge <= 1f; edge += 2f)
            {
                mesh.AddLine(
                    index,
                    center + (face * 0.8f) + (Radial(i + (edge * 0.12f), Spokes) * wheel.RimFlangeRadius * 0.25f),
                    center + (face * 0.95f) + (Radial(i + (edge * 0.06f), Spokes) * wheel.RimFlangeRadius),
                    0.7f);
            }
        }
    }

    private static Vector3 Radial(float step, int steps)
    {
        var (sin, cos) = MathF.SinCos(MathF.Tau * step / steps);
        return new Vector3(0f, cos, sin);
    }
}

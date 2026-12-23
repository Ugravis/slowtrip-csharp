using System.Numerics;
using Slowtrip.Render.Props;
using Slowtrip.Render.Vehicles;
using Slowtrip.Vehicles.Definitions;
using Slowtrip.Vehicles.Display;
using Slowtrip.Vehicles.Simulation;

namespace Slowtrip.Render.Holograms;

/// <summary>
/// Hologram geometry of a <see cref="VehicleBlueprint"/>: the same shapes as the vehicle in game, one hologram part
/// per blueprint part, in the same order, then the projector's floor.
/// </summary>
public sealed class VehicleHologram
{
    private const int ScratchVertices = 40_000; // Largest part: a bogie's springs.
    private const int PipeSides = 12;
    private const float GridCell = 1f; // m.

    // Only tells the differential's faces from its axle's, drawn together (VehicleDevRenderer.AddAxle).
    private static readonly Vector3 DifferentialMark = new(1f, 0f, 1f);

    private static readonly Vector3 Plain = Vector3.One;

    private readonly PropVertex[] _solid = new PropVertex[ScratchVertices];
    private readonly PropVertex[] _shell = new PropVertex[ScratchVertices];

    /// <summary>Hologram part of the floor of <paramref name="blueprint"/>.</summary>
    public static int FloorPart(VehicleBlueprint blueprint) => blueprint.Parts.Length;

    /// <summary>Radius of the projector's floor, m.</summary>
    public static float FloorRadius(VehicleBlueprint blueprint) => MathF.Ceiling((blueprint.Size.Z * 0.5f) + 1f);

    public void Build(VehicleBlueprint blueprint, HologramMesh mesh)
    {
        mesh.Clear();
        var d = blueprint.Definition;
        for (var i = 0; i < blueprint.Parts.Length; i++)
        {
            AddPart(mesh, blueprint, i, d);
        }

        for (var a = 0; a < d.Axles.Length; a++)
        {
            AddAxle(mesh, blueprint, a);
        }

        AddFloor(mesh, blueprint);
    }

    private void AddPart(HologramMesh mesh, VehicleBlueprint blueprint, int index, VehicleDefinition d)
    {
        ref readonly var part = ref blueprint.Parts[index];
        var solid = new PropMeshBuilder(_solid);
        switch (part.Kind)
        {
            case BlueprintPartKind.Body:
                AddBody(mesh, index, d);
                return;
            case BlueprintPartKind.Frame:
                Span<PartBox> boxes = stackalloc PartBox[VehicleDevRenderer.MaxFrameBoxes];
                foreach (ref readonly var box in boxes[..VehicleDevRenderer.FrameBoxes(d, boxes)])
                {
                    solid.AddBox(box.Min, box.Max, Plain);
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
                DrivetrainMesh.AddFan(ref solid, d.Engine.Radiator, 0f, Matrix4x4.Identity);
                break;
            case BlueprintPartKind.Exhaust:
                AddExhaust(ref solid, mesh, index, d.Engine.Exhaust, 1f);
                if (d.Engine.Exhaust.Mirrored)
                {
                    AddExhaust(ref solid, mesh, index, d.Engine.Exhaust, -1f);
                }

                break;
            case BlueprintPartKind.InputShaft:
                AddShaft(ref solid, mesh, index, blueprint.Shafts[blueprint.Layout.InputShaft]);
                break;
            case BlueprintPartKind.Propshaft:
                AddShaft(ref solid, mesh, index, blueprint.Shafts[part.Index]);
                break;
            case BlueprintPartKind.HalfShaft:
                AddShaft(ref solid, mesh, index, blueprint.Shafts[blueprint.Layout.HalfShaft(part.Index)]);
                break;
            case BlueprintPartKind.Differential:
                AddPinions(ref solid, blueprint, part.Index);
                for (var axis = 0; axis < 3; axis++) // A ball has no edges: three great circles draw it.
                {
                    mesh.AddCircle(index, part.Center, axis == 0 ? Vector3.UnitX : axis == 1 ? Vector3.UnitY : Vector3.UnitZ, part.HalfExtents.X, 24, 0.7f);
                }

                break;
            case BlueprintPartKind.Suspension:
                return; // With its axle.
            case BlueprintPartKind.Wheel:
                AddWheel(mesh, index, part, d.Axles[part.Index / 2].Wheel);
                return;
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
                break;
            case BlueprintPartKind.TowPoint:
                TowingMesh.AddTowPoint(ref solid, d.TowPoints[part.Index], Matrix4x4.Identity);
                break;
            default:
                solid.AddBox(part.Center - part.HalfExtents, part.Center + part.HalfExtents, Plain);
                break;
        }

        mesh.AddSolid(index, _solid.AsSpan(0, solid.Count));
    }

    /// <summary>The lower body and the boxes on it, but for the cab.</summary>
    private void AddBody(HologramMesh mesh, int index, VehicleDefinition d)
    {
        var c = d.Chassis;
        var solid = new PropMeshBuilder(_solid);
        var half = c.Width * 0.5f;
        var z = -c.BodyForward;
        solid.AddBox(new Vector3(-half, d.BodyBottom, z - (c.Length * 0.5f)), new Vector3(half, c.BeltHeight, z + (c.Length * 0.5f)), Plain);
        foreach (var box in c.Boxes)
        {
            solid.AddBox(
                new Vector3(-box.Width * 0.5f, box.Bottom, -box.Forward - (box.Length * 0.5f)),
                new Vector3(box.Width * 0.5f, box.Top, -box.Forward + (box.Length * 0.5f)),
                Plain);
        }

        mesh.AddSolid(index, _solid.AsSpan(0, solid.Count));
    }

    /// <summary>Beam, arms and springs of an axle; the differential's ball goes to its own part.</summary>
    private void AddAxle(HologramMesh mesh, VehicleBlueprint blueprint, int axle)
    {
        var d = blueprint.Definition;
        Span<WheelLayout> sides = stackalloc WheelLayout[d.WheelCount];
        for (var i = 0; i < sides.Length; i++)
        {
            sides[i] = new WheelLayout { Side = i % 2 == 0 ? -1f : 1f, Axle = i / 2 };
        }

        var solid = new PropMeshBuilder(_solid);
        var shell = new PropMeshBuilder(_shell);
        VehicleDevRenderer.AddAxle(ref solid, ref shell, d, axle, blueprint.Wheels, sides, DifferentialMark, Matrix4x4.Identity);
        if (d.BogiePartner(axle) > axle)
        {
            VehicleDevRenderer.AddBogie(ref solid, ref shell, d, axle, blueprint.Wheels, Matrix4x4.Identity);
        }

        const float Brightness = 0.4f;
        const float Shortest = 0.1f; // Leaves keep their edges, not the joints between their segments.
        var mark = VertexPacking.PackUnorm(DifferentialMark);
        var suspension = IndexOf(blueprint, BlueprintPartKind.Suspension, axle);
        mesh.AddSolid(suspension, _solid.AsSpan(0, solid.Count), Brightness, shortest: Shortest, colour: mark, except: true);
        mesh.AddSolid(suspension, _shell.AsSpan(0, shell.Count), Brightness, shortest: Shortest);
        if (d.HasDifferential(axle))
        {
            mesh.AddSolid(IndexOf(blueprint, BlueprintPartKind.Differential, axle), _solid.AsSpan(0, solid.Count), 0f, colour: mark);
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

    private static void AddExhaust(ref PropMeshBuilder solid, HologramMesh mesh, int index, ExhaustDefinition exhaust, float side)
    {
        var mirror = new Vector3(side, 1f, 1f);
        Span<Vector3> path = stackalloc Vector3[exhaust.Path.Length];
        for (var i = 0; i < path.Length; i++)
        {
            path[i] = exhaust.Path[i].Position * mirror;
            if (i > 0)
            {
                mesh.AddLine(index, path[i - 1], path[i], 0.6f);
            }
        }

        solid.AddTube(path, exhaust.Radius, PipeSides, Plain);
        var from = path[exhaust.MufflerAfter];
        var to = path[exhaust.MufflerAfter + 1];
        var half = Vector3.Normalize(to - from) * exhaust.MufflerLength * 0.5f;
        solid.AddRod(((from + to) * 0.5f) - half, ((from + to) * 0.5f) + half, exhaust.MufflerRadius, PipeSides, Plain);
    }

    /// <summary>Tire as rings joined by its lugs, a rim with five spokes on each face.</summary>
    private void AddWheel(HologramMesh mesh, int index, in BlueprintPart part, WheelDefinition wheel)
    {
        const int Segments = 40;
        const int Lugs = 20;
        const int Spokes = 5;
        var center = part.Center;
        var half = wheel.Width * 0.5f;
        var shoulder = float.Lerp(wheel.RimFlangeRadius, wheel.Radius, 0.88f);
        var solid = new PropMeshBuilder(_solid);
        solid.AddCylinder(Matrix4x4.CreateTranslation(center), wheel.Radius, half * 0.8f, Segments, Plain, Plain, Plain);
        mesh.AddSolid(index, _solid.AsSpan(0, solid.Count), 0f);
        for (var side = -1f; side <= 1f; side += 2f)
        {
            var face = new Vector3(side * half, 0f, 0f);
            var tread = new Vector3(side * half * 0.75f, 0f, 0f);
            mesh.AddCircle(index, center + tread, Vector3.UnitX, wheel.Radius, Segments);
            mesh.AddCircle(index, center + face, Vector3.UnitX, shoulder, Segments, 0.45f);
            mesh.AddCircle(index, center + face, Vector3.UnitX, wheel.RimFlangeRadius, Segments, 0.9f);
            mesh.AddCircle(index, center + (face * 0.8f), Vector3.UnitX, wheel.RimFlangeRadius * 0.25f, 16, 0.7f);
            for (var i = 0; i < Lugs; i++)
            {
                var out0 = Radial(i, Lugs);
                mesh.AddLine(index, center + (tread * 0.15f) + (Radial(i + (side * 0.25f), Lugs) * wheel.Radius), center + tread + (out0 * wheel.Radius), 0.5f);
                mesh.AddLine(index, center + tread + (out0 * wheel.Radius), center + face + (out0 * shoulder), 0.35f);
            }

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

        static Vector3 Radial(float step, int steps)
        {
            var (sin, cos) = MathF.SinCos(MathF.Tau * step / steps);
            return new Vector3(0f, cos, sin);
        }
    }

    /// <summary>A round grid of 1 m squares, in a graduated ring.</summary>
    private static void AddFloor(HologramMesh mesh, VehicleBlueprint blueprint)
    {
        var part = FloorPart(blueprint);
        var radius = FloorRadius(blueprint);
        var middle = blueprint.Middle;
        for (var x = -radius + GridCell; x < radius; x += GridCell)
        {
            var reach = MathF.Sqrt((radius * radius) - (x * x));
            var brightness = x == 0f ? 0.45f : 0.2f;
            mesh.AddLine(part, middle + new Vector3(x, 0f, -reach), middle + new Vector3(x, 0f, reach), brightness);
            mesh.AddLine(part, middle + new Vector3(-reach, 0f, x), middle + new Vector3(reach, 0f, x), brightness);
        }

        mesh.AddCircle(part, middle, Vector3.UnitY, radius, 96, 0.9f);
        mesh.AddCircle(part, middle, Vector3.UnitY, radius + 0.35f, 96, 0.35f);
        for (var i = 0; i < 72; i++)
        {
            var (sin, cos) = MathF.SinCos(MathF.Tau * i / 72f);
            var out0 = new Vector3(sin, 0f, cos);
            mesh.AddLine(part, middle + (out0 * (radius + 0.05f)), middle + (out0 * (radius + (i % 6 == 0 ? 0.35f : 0.18f))), i % 6 == 0 ? 0.8f : 0.4f);
        }
    }
}

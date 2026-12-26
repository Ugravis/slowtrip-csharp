using System.Numerics;
using Slowtrip.Render.Props;
using Slowtrip.Render.Vehicles;
using Slowtrip.Vehicles.Definitions;
using Slowtrip.Vehicles.Display;

namespace Slowtrip.Render.Holograms;

/// <summary>A two-wheeler: the parts of <see cref="CycleMesh"/>, their round tubes outlined.</summary>
public sealed partial class VehicleHologram
{
    private const float ShortestCycleLine = 0.012f; // m: the ends of thin rods would make a blaze.

    private readonly HashSet<(Vector3, Vector3)> _outlined = [];

    /// <summary>False for a part drawn as on other vehicles.</summary>
    private bool AddCyclePart(HologramMesh mesh, VehicleBlueprint blueprint, int index)
    {
        ref readonly var part = ref blueprint.Parts[index];
        var d = blueprint.Definition;
        var cycle = d.Cycle!;
        var pose = blueprint.CyclePose;
        var world = Matrix4x4.Identity;
        var solid = new PropMeshBuilder(_solid);
        Span<CycleMesh.Beam> beams = stackalloc CycleMesh.Beam[CycleMesh.MostBeams];
        switch (part.Kind)
        {
            case BlueprintPartKind.Frame:
                CycleMesh.AddShock(ref solid, d, pose, Plain, world);
                AddBeams(ref solid, beams[..CycleMesh.Frame(d, pose, beams)]);
                break;
            case BlueprintPartKind.Fork:
                CycleMesh.AddFork(ref solid, d, pose.FrontHub, Plain, world);
                AddBeams(ref solid, beams[..CycleMesh.RigidFork(d, pose.FrontHub, beams)]);
                break;
            case BlueprintPartKind.Handlebar:
                CycleMesh.AddHandlebar(ref solid, cycle, Plain, world);
                break;
            case BlueprintPartKind.Seat:
                CycleMesh.AddSaddle(ref solid, cycle.Frame, Plain, world);
                break;
            case BlueprintPartKind.Cranks:
                CycleMesh.AddCranks(ref solid, cycle.Pedals!.Crank, pose, Plain, world);
                break;
            case BlueprintPartKind.Chain:
                CycleMesh.AddChain(ref solid, cycle, pose, Plain, world);
                break;
            case BlueprintPartKind.Wheel:
                CycleMesh.AddRim(ref solid, d.Axles[part.Index / 2].Wheel, part.Center, 0f, Plain, world, cycle.Motor);
                break;
            case BlueprintPartKind.Tire:
                AddThinTire(mesh, index, part.Center, d.Axles[part.Index / 2].Wheel);
                return true;
            case BlueprintPartKind.Body:
                solid.AddBox(part.Center - part.HalfExtents, part.Center + part.HalfExtents, Plain);
                break;
            default:
                return false;
        }

        mesh.AddSolid(index, _solid.AsSpan(0, solid.Count), 0.8f, shortest: ShortestCycleLine);
        AddOutlines(mesh, index, _solid.AsSpan(0, solid.Count));
        return true;
    }

    private static void AddBeams(ref PropMeshBuilder solid, scoped ReadOnlySpan<CycleMesh.Beam> beams)
    {
        foreach (ref readonly var beam in beams)
        {
            solid.AddBox(beam.Place, beam.HalfExtents, Plain);
        }
    }

    private void AddThinTire(HologramMesh mesh, int index, Vector3 center, WheelDefinition wheel)
    {
        const int Segments = 64;
        var half = wheel.Width * 0.5f;
        var solid = new PropMeshBuilder(_solid);
        CycleMesh.AddTire(ref solid, wheel, center, Plain, Matrix4x4.Identity);
        mesh.AddSolid(index, _solid.AsSpan(0, solid.Count), 0f);
        mesh.AddCircle(index, center, Vector3.UnitX, wheel.Radius, Segments);
        for (var side = -1f; side <= 1f; side += 2f)
        {
            mesh.AddCircle(index, center + new Vector3(side * half, 0f, 0f), Vector3.UnitX, wheel.Radius - half, Segments, 0.35f);
        }
    }

    /// <summary>
    /// A smooth tube has no edges: the lines along it that face up, down, ahead or behind outline it from the side, those on its sides from
    /// above and ahead.
    /// </summary>
    private void AddOutlines(HologramMesh mesh, int index, ReadOnlySpan<PropVertex> triangles)
    {
        const float FromSide = 0.12f;
        const float FromAbove = 0.99f;
        _outlined.Clear();
        for (var i = 0; i + 2 < triangles.Length; i += 3)
        {
            var flat = triangles[i].Normal == triangles[i + 1].Normal && triangles[i].Normal == triangles[i + 2].Normal;
            for (var k = 0; k < 3 && !flat; k++)
            {
                ref readonly var a = ref triangles[i + k];
                ref readonly var b = ref triangles[i + ((k + 1) % 3)];
                var across = MathF.Abs((sbyte)(a.Normal & 0xFF) / 127f); // Its X.
                if (a.Normal != b.Normal || (across > FromSide && across < FromAbove) || Vector3.DistanceSquared(a.Position, b.Position) < ShortestCycleLine * ShortestCycleLine
                    || _outlined.Contains((b.Position, a.Position)) || !_outlined.Add((a.Position, b.Position)))
                {
                    continue;
                }

                mesh.AddLine(index, a.Position, b.Position, across > FromSide ? 0.45f : 0.9f);
            }
        }
    }
}

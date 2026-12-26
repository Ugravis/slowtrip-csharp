using System.Numerics;
using Slowtrip.Render.Props;
using Slowtrip.Vehicles.Definitions;
using Slowtrip.Vehicles.Display;

namespace Slowtrip.Render.Vehicles;

/// <summary>What a motorcycle has of its own: upside-down fork, upright shock on a swingarm, round wide tires, final drive, footpegs.</summary>
internal static partial class CycleMesh
{
    private const float MotorSide = 0.105f; // Swingarm and fork legs, from the centreline: clear of the tires.
    private const float ForkSide = CycleDefinition.MotorForkSide;
    private const int CastSpokes = 5;

    /// <summary>Two beams round the engine from the head tube to the pivot, those of the saddle, and the swingarm. Returns how many.</summary>
    private static int MotorFrame(VehicleDefinition d, MotorcycleDefinition motor, in CyclePose pose, Span<Beam> beams)
    {
        var frame = d.Cycle!.Frame;
        var r = frame.TubeRadius;
        var (top, bottom, pivot) = (frame.HeadTop.Position, frame.HeadBottom.Position, motor.Pivot.Position);
        var seat = frame.SeatTop.Position;
        var count = 0;
        beams[count++] = new Beam(bottom, top, r * 0.9f);
        beams[count++] = new Beam(pivot - new Vector3(MotorSide, 0f, 0f), pivot + new Vector3(MotorSide, 0f, 0f), r * 0.6f);
        for (var side = -1f; side <= 1f; side += 2f)
        {
            var aside = new Vector3(side * MotorSide, 0f, 0f);
            var knee = Vector3.Lerp(bottom, seat, 0.75f) + aside;
            beams[count++] = new Beam(Vector3.Lerp(bottom, top, 0.4f), knee, r * 0.7f);
            beams[count++] = new Beam(knee, pivot + aside, r * 0.7f);
            beams[count++] = new Beam(knee, d.Cycle.TailEnd(side), r * 0.35f);
            beams[count++] = new Beam(pivot + aside, pose.RearHub + aside, r * 0.6f);
        }

        return count;
    }

    /// <summary>Upright between the swingarm, which squeezes it as the wheel comes up, and the frame.</summary>
    private static void AddMotorShock(ref PropMeshBuilder solid, VehicleDefinition d, MotorcycleDefinition motor, in CyclePose pose, Vector3? plain, in Matrix4x4 world)
    {
        const float Along = 0.24f; // Of the swingarm.
        var low = Vector3.Lerp(motor.Pivot.Position, pose.RearHub, Along);
        var high = d.Cycle!.Frame.SeatTop.Position + new Vector3(0f, -0.03f, 0.02f);
        Rod(ref solid, low, high, 0.013f, ThinSides, plain ?? Metal, world);
        Rod(ref solid, Vector3.Lerp(low, high, 0.15f), Vector3.Lerp(low, high, 0.8f), 0.034f, TubeSides, plain ?? Spring, world);
    }

    /// <summary>The thick tubes are held by the two clamps; the thin ones slide in them with the wheel.</summary>
    private static void AddMotorFork(ref PropMeshBuilder solid, VehicleDefinition d, Vector3 hub, Vector3? plain, in Matrix4x4 front)
    {
        const float Clearance = 0.05f; // Of the thick tubes over the hub, all the travel used.
        var frame = d.Cycle!.Frame;
        var axis = frame.SteeringAxis;
        var axle = d.Axles[0];
        var ride = new Vector3(0f, axle.Wheel.Radius, -axle.Forward);
        var top = ride + (axis * Vector3.Dot(frame.HeadTop.Position - ride, axis)); // On the line of the legs.
        var clamp = d.Cycle.ForkClamp(axle);
        var end = ride + (axis * (axle.Suspension.Travel + Clearance));
        var across = new Vector3(ForkSide, 0f, 0f);
        foreach (var at in (ReadOnlySpan<Vector3>)[top, clamp])
        {
            solid.AddBox(Matrix4x4.CreateTranslation(at) * front, new Vector3(ForkSide + 0.03f, 0.014f, 0.035f), plain ?? Dark);
        }

        for (var side = -1f; side <= 1f; side += 2f)
        {
            Rod(ref solid, top + (across * side), end + (across * side), 0.028f, TubeSides, plain ?? Dark, front);
            Rod(ref solid, end + (across * side), hub + (across * side), 0.021f, TubeSides, plain ?? Metal, front);
        }

        Rod(ref solid, hub - across, hub + across, 0.014f, TubeSides, plain ?? Metal, front);
    }

    /// <summary>
    /// Round across its tread, as it leans on its sides, however wide; flat on the ground and fatter over it when <paramref name="squash"/>ed.
    /// </summary>
    private static void AddRoundTire(ref PropMeshBuilder solid, WheelDefinition wheel, Vector3 hub, Vector3 color, in Matrix4x4 world, TireSquash squash, float spin)
    {
        const int Steps = 8; // From one edge of the rim over the tread to the other.
        const float Bead = 0.004f; // m into the rim: no daylight between their facets.
        var half = wheel.Width * 0.5f;
        var low = wheel.RimFlangeRadius;
        var high = wheel.Radius - low;
        Span<Vector2> profile = stackalloc Vector2[Steps + 1]; // Across, and from the hub.
        for (var i = 0; i <= Steps; i++)
        {
            var (sin, cos) = MathF.SinCos(MathF.PI * i / Steps);
            profile[i] = new Vector2(-cos * half, low + (sin * high));
        }

        profile[0] = new Vector2(-wheel.Width * RimShare, low - Bead);
        profile[Steps] = profile[0] with { X = -profile[0].X };
        var middle = low + (high * 0.3f);
        for (var i = 0; i < WheelSegments; i++)
        {
            var a = CyclePose.Around(spin + (MathF.Tau * i / WheelSegments));
            var b = CyclePose.Around(spin + (MathF.Tau * (i + 1) / WheelSegments));
            var inside = Vector3.Transform(hub + ((a + b) * 0.5f * middle), world);
            for (var k = 0; k < Steps; k++)
            {
                var (p, q) = (profile[k], profile[k + 1]);
                solid.AddQuad(At(a, p, world), At(b, p, world), At(b, q, world), At(a, q, world), inside, color);
            }
        }

        Vector3 At(Vector3 around, Vector2 point, in Matrix4x4 world) => squash.Shape(
            Vector3.Transform(hub + new Vector3(point.X, 0f, 0f) + (around * point.Y), world),
            point.X * Math.Clamp((point.Y - low) / (high * 0.35f), 0f, 1f), // The bead stays on the rim.
            new Vector3(world.M11, world.M12, world.M13));
    }

    /// <summary>Sprockets and chain, on the left.</summary>
    private static void AddMotorChain(ref PropMeshBuilder solid, MotorcycleDefinition motor, in CyclePose pose, Vector3? plain, in Matrix4x4 world)
    {
        const float Small = 0.035f;
        const float Large = 0.1f;
        var side = new Vector3(-MotorSide, 0f, 0f);
        var ahead = motor.Pivot.Position + side + new Vector3(0f, 0f, -0.06f);
        var cog = pose.RearHub + side;
        solid.AddCylinder(Matrix4x4.CreateTranslation(cog) * world, Large, 0.004f, DiscSegments, plain ?? Metal, plain ?? Metal, plain ?? Metal);
        Rod(ref solid, ahead + new Vector3(0f, Small, 0f), cog + new Vector3(0f, Large, 0f), 0.007f, 4, plain ?? Metal, world);
        Rod(ref solid, ahead - new Vector3(0f, Small, 0f), cog - new Vector3(0f, Large, 0f), 0.007f, 4, plain ?? Metal, world);
    }

    private static void AddPegs(ref PropMeshBuilder solid, MotorcycleDefinition motor, in Matrix4x4 world)
    {
        for (var side = -1f; side <= 1f; side += 2f)
        {
            var peg = motor.Pegs.Position;
            Rod(ref solid, peg + new Vector3(side * 0.1f, 0f, 0f), peg + new Vector3(side * (motor.PegOffset + 0.045f), 0f, 0f), 0.013f, ThinSides, Dark, world);
        }
    }
}

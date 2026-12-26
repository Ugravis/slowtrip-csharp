using System.Numerics;
using Slowtrip.Render.Props;
using Slowtrip.Vehicles.Definitions;
using Slowtrip.Vehicles.Display;
using Slowtrip.Vehicles.Simulation;

namespace Slowtrip.Render.Vehicles;

/// <summary>
/// Dev look of a two-wheeler, all shaded solids: a few tubes for the frame, spoked wheels, cranks and chain, saddle and handlebar. One method per part,
/// in vehicle space, so that its blueprint draws the same ones. Allocation-free.
/// </summary>
internal static partial class CycleMesh
{
    private const int TubeSides = 8;
    private const int ThinSides = 5;
    private const int WheelSegments = 32;
    private const int TireSides = 8;
    private const int Spokes = 16;
    private const int DiscSegments = 16;
    private const float WidestTube = 0.07f; // m: wider tires are no plain tubes.
    private const float RimShare = 0.36f; // Half width of a rim, of the width of its tire.
    private const float HubHalfWidth = 0.055f;
    private const float DriveSide = 0.045f; // The chain's line, on the right.

    private static readonly Vector3 Metal = new(0.55f, 0.57f, 0.61f);
    private static readonly Vector3 Dark = new(0.07f, 0.07f, 0.08f);
    private static readonly Vector3 Spring = new(0.95f, 0.76f, 0.16f);

    /// <summary>One tube of the frame, square like the rails of a vehicle.</summary>
    public readonly record struct Beam(Vector3 From, Vector3 To, float Half)
    {
        public Vector3 HalfExtents => new(Half, Half, Vector3.Distance(From, To) * 0.5f);

        /// <summary>From its own space, centred and lying along Z.</summary>
        public Matrix4x4 Place
        {
            get
            {
                var z = Vector3.Normalize(To - From);
                var x = Vector3.Normalize(Vector3.UnitX - (z * z.X));
                var y = Vector3.Cross(z, x);
                var at = (From + To) * 0.5f;
                return new Matrix4x4(x.X, x.Y, x.Z, 0f, y.X, y.Y, y.Z, 0f, z.X, z.Y, z.Z, 0f, at.X, at.Y, at.Z, 1f);
            }
        }
    }

    public const int MostBeams = 14;

    /// <summary>The whole bike but its frame, its lamps, and its rider if it has one.</summary>
    /// <param name="world">Of the bike (<see cref="CyclePose.Bike"/>), to world.</param>
    public static void Add(ref PropMeshBuilder solid, Vehicle vehicle, in CyclePose pose, ReadOnlySpan<WheelPose> wheels, in Matrix4x4 world)
    {
        var d = vehicle.Definition;
        var front = pose.Steering * world;
        AddShock(ref solid, d, pose, null, world);
        AddFork(ref solid, d, pose.FrontHub, null, front);
        AddWheel(ref solid, d.Axles[0].Wheel, pose.FrontHub, pose.FrontSpin, WheelLoadColors.Evaluate(wheels[0].Load, vehicle.NominalWheelLoad, wheels[0].InContact), null, front, d.Cycle!.Motor, TireSquash.Of(vehicle, 0));
        AddWheel(ref solid, d.Axles[1].Wheel, pose.RearHub, pose.RearSpin, WheelLoadColors.Evaluate(wheels[2].Load, vehicle.NominalWheelLoad, wheels[2].InContact), null, world, d.Cycle!.Motor, TireSquash.Of(vehicle, 2));
        if (d.Cycle!.Pedals is { } pedals)
        {
            AddCranks(ref solid, pedals.Crank, pose, null, world);
        }
        else
        {
            AddPegs(ref solid, d.Cycle.Motor!, world);
        }

        AddChain(ref solid, d.Cycle!, pose, null, world);
        AddSaddle(ref solid, d.Cycle!.Frame, null, world);
        AddHandlebar(ref solid, d.Cycle!, null, front);
        AddStand(ref solid, d.Cycle!, down: vehicle.Frozen && !vehicle.Fallen && vehicle.StrappedTo == null, null, world);
    }

    /// <summary>Main tubes, and what holds the rear wheel: stays, or a swingarm. Returns how many.</summary>
    public static int Frame(VehicleDefinition d, in CyclePose pose, Span<Beam> beams)
    {
        if (d.Cycle!.Motor is { } motor)
        {
            return MotorFrame(d, motor, pose, beams);
        }

        var frame = d.Cycle.Frame;
        var r = frame.TubeRadius;
        var (top, bottom, seat, crank) = (frame.HeadTop.Position, frame.HeadBottom.Position, frame.SeatTop.Position, d.Cycle.Middle);
        var (low, high) = Stays(d, pose);
        var count = 0;
        beams[count++] = new Beam(bottom, top, r * 0.9f);
        beams[count++] = new Beam(Vector3.Lerp(top, bottom, 0.25f), Vector3.Lerp(seat, crank, 0.06f), r * 0.65f);
        beams[count++] = new Beam(Vector3.Lerp(bottom, top, 0.15f), crank, r * 0.9f);
        beams[count++] = new Beam(crank, seat, r * 0.6f);
        for (var side = -1f; side <= 1f; side += 2f)
        {
            var end = pose.RearHub + new Vector3(side * HubHalfWidth, 0f, 0f);
            var ahead = Vector3.Lerp(low, pose.RearHub, 0.2f) + new Vector3(side * 0.04f, 0f, 0f);
            beams[count++] = new Beam(low + new Vector3(side * 0.03f, 0f, 0f), ahead, r * 0.4f);
            beams[count++] = new Beam(ahead, end, r * 0.4f);
            beams[count++] = new Beam(high + new Vector3(side * 0.02f, 0f, 0f), end, r * 0.33f);
        }

        return count;
    }

    /// <summary>A rigid fork is part of the frame: its crown and legs, before the steering. Returns how many, 0 for a sprung one.</summary>
    public static int RigidFork(VehicleDefinition d, Vector3 hub, Span<Beam> beams)
    {
        const float Spread = 0.05f;
        var frame = d.Cycle!.Frame;
        if (frame.SuspensionFork)
        {
            return 0;
        }

        var crown = frame.HeadBottom.Position - (frame.SteeringAxis * 0.015f);
        var across = new Vector3(Spread, 0f, 0f);
        beams[0] = new Beam(crown - (across * 1.2f), crown + (across * 1.2f), 0.015f);
        beams[1] = new Beam(crown - across, hub - across, 0.011f);
        beams[2] = new Beam(crown + across, hub + across, 0.011f);
        return 3;
    }

    /// <summary>Where the stays leave the frame; the swingarm of a sprung one turns about a point over the cranks, and its upper end pushes the shock forwards.</summary>
    private static (Vector3 Low, Vector3 High) Stays(VehicleDefinition d, in CyclePose pose)
    {
        var (seat, crank) = (d.Cycle!.Frame.SeatTop.Position, d.Cycle.Middle);
        if (!d.Cycle.Frame.RearShock)
        {
            return (crank, Vector3.Lerp(seat, crank, 0.1f));
        }

        var rise = pose.RearHub.Y - d.Axles[1].Wheel.Radius;
        return (Vector3.Lerp(crank, seat, 0.16f), Vector3.Lerp(seat, crank, 0.3f) + new Vector3(0f, rise * 0.15f, -0.05f - (rise * 0.35f)));
    }

    /// <summary>The rear shock, if any.</summary>
    public static void AddShock(ref PropMeshBuilder solid, VehicleDefinition d, in CyclePose pose, Vector3? plain, in Matrix4x4 world)
    {
        var frame = d.Cycle!.Frame;
        if (!frame.RearShock)
        {
            return;
        }

        if (d.Cycle.Motor is { } motor)
        {
            AddMotorShock(ref solid, d, motor, pose, plain, world);
            return;
        }

        var high = Stays(d, pose).High;
        var mount = Vector3.Lerp(frame.HeadBottom.Position, d.Cycle.Middle, 0.45f) + new Vector3(0f, 0.03f, 0f);
        Rod(ref solid, high, mount, 0.009f, ThinSides, plain ?? Metal, world);
        Rod(ref solid, Vector3.Lerp(high, mount, 0.12f), Vector3.Lerp(high, mount, 0.72f), 0.024f, TubeSides, plain ?? Spring, world);
    }

    /// <summary>A sprung fork; a rigid one is in <see cref="RigidFork"/>.</summary>
    /// <param name="front">What turns with the handlebar, to world.</param>
    public static void AddFork(ref PropMeshBuilder solid, VehicleDefinition d, Vector3 hub, Vector3? plain, in Matrix4x4 front)
    {
        const float Spread = 0.062f;
        const float SlidersShare = 0.62f; // Of a leg at ride height: its lower part, that comes up with the wheel.
        var frame = d.Cycle!.Frame;
        if (!frame.SuspensionFork)
        {
            return;
        }

        if (d.Cycle.Motor != null)
        {
            AddMotorFork(ref solid, d, hub, plain, front);
            return;
        }

        var crown = frame.HeadBottom.Position - (frame.SteeringAxis * 0.015f);
        var color = plain ?? Dark;
        Rod(ref solid, crown - new Vector3(Spread, 0f, 0f), crown + new Vector3(Spread, 0f, 0f), 0.018f, TubeSides, color, front);
        var ride = Vector3.Distance(crown, new Vector3(0f, d.Axles[0].Wheel.Radius, -d.Axles[0].Forward));
        for (var side = -1f; side <= 1f; side += 2f)
        {
            var top = crown + new Vector3(side * Spread, 0f, 0f);
            var end = hub + new Vector3(side * Spread, 0f, 0f);
            var slider = MathF.Min(ride * SlidersShare / MathF.Max(Vector3.Distance(top, end), 1e-3f), 0.95f);
            Rod(ref solid, top, end, 0.013f, TubeSides, plain ?? Metal, front);
            Rod(ref solid, end, Vector3.Lerp(end, top, slider), 0.02f, TubeSides, color, front);
        }
    }

    /// <summary>Tire, rim, spokes, hub and brake disc.</summary>
    public static void AddWheel(ref PropMeshBuilder solid, WheelDefinition wheel, Vector3 hub, float spin, Vector3 tire, Vector3? plain, in Matrix4x4 world, MotorcycleDefinition? motor = null, TireSquash squash = default)
    {
        AddTire(ref solid, wheel, hub, tire, world, squash, spin);
        AddRim(ref solid, wheel, hub, spin, plain, world, motor);
    }

    public static void AddTire(ref PropMeshBuilder solid, WheelDefinition wheel, Vector3 hub, Vector3 color, in Matrix4x4 world, TireSquash squash = default, float spin = 0f)
    {
        var half = wheel.Width * 0.5f;
        if (half > wheel.Radius - wheel.RimFlangeRadius || wheel.Width > WidestTube || squash.Normal != default)
        {
            AddRoundTire(ref solid, wheel, hub, color, world, squash, spin);
            return;
        }

        Span<Vector3> path = stackalloc Vector3[WheelSegments + 1];
        for (var i = 0; i <= WheelSegments; i++)
        {
            path[i] = Vector3.Transform(hub + (CyclePose.Around(MathF.Tau * i / WheelSegments) * (wheel.Radius - half)), world);
        }

        solid.AddTube(path, half, TireSides, color, closed: true);
    }

    public static void AddRim(ref PropMeshBuilder solid, WheelDefinition wheel, Vector3 hub, float spin, Vector3? plain, in Matrix4x4 world, MotorcycleDefinition? motor = null)
    {
        var cast = motor is { CastWheels: true };
        var spokes = cast ? CastSpokes : Spokes;
        var half = motor != null ? MotorSide - 0.015f : HubHalfWidth;
        var discRadius = motor != null ? motor.DiscRadius * (hub.Z < 0f ? 1f : 0.75f) : 0.08f;
        var outer = wheel.RimFlangeRadius;
        var inner = outer - (cast ? 0.028f : wheel.Width < 0.04f ? 0.042f : 0.022f); // Deep on a road bike.
        AddRing(ref solid, hub, inner, outer, wheel.Width * RimShare, plain ?? Dark, world);
        for (var i = 0; i < spokes; i++)
        {
            var side = (i & 1) == 0 ? -1f : 1f;
            var out0 = CyclePose.Around(spin + (MathF.Tau * i / spokes));
            if (cast)
            {
                Rod(ref solid, hub, hub + (out0 * (inner + 0.004f)), 0.016f, 4, plain ?? Dark, world);
                continue;
            }

            Rod(ref solid, hub + new Vector3(side * 0.028f, 0f, 0f) + (out0 * 0.018f), hub + (out0 * (inner + 0.004f)), 0.0016f, 3, plain ?? Metal, world);
        }

        Rod(ref solid, hub - new Vector3(half, 0f, 0f), hub + new Vector3(half, 0f, 0f), motor != null ? 0.026f : 0.017f, TubeSides, plain ?? Dark, world);
        var disc = Matrix4x4.CreateTranslation(hub + new Vector3(motor != null ? half - 0.012f : -0.04f, 0f, 0f)) * world;
        solid.AddCylinder(disc, discRadius, 0.0012f, DiscSegments, plain ?? Metal, plain ?? Metal, plain ?? Metal);
    }

    /// <summary>Chainring, crank arms and pedals.</summary>
    public static void AddCranks(ref PropMeshBuilder solid, CrankDefinition crank, in CyclePose pose, Vector3? plain, in Matrix4x4 world)
    {
        const float ArmOffset = 0.07f;
        var center = crank.Position;
        AddRing(ref solid, center + new Vector3(DriveSide, 0f, 0f), crank.RingRadius * 0.78f, crank.RingRadius, 0.003f, plain ?? Metal, world);
        for (var i = 0; i < 4; i++)
        {
            var arm = CyclePose.Around(pose.Cranks + (MathF.PI * ((0.5f * i) + 0.25f)));
            Rod(ref solid, center + new Vector3(DriveSide, 0f, 0f), center + new Vector3(DriveSide, 0f, 0f) + (arm * crank.RingRadius * 0.8f), 0.006f, ThinSides, plain ?? Metal, world);
        }

        Rod(ref solid, center - new Vector3(ArmOffset, 0f, 0f), center + new Vector3(ArmOffset, 0f, 0f), 0.013f, TubeSides, plain ?? Metal, world);
        for (var side = -1f; side <= 1f; side += 2f)
        {
            var pedal = pose.Pedal(side);
            var root = center + new Vector3(side * ArmOffset, 0f, 0f);
            Rod(ref solid, root, pedal with { X = root.X }, 0.011f, ThinSides, plain ?? Dark, world);
            solid.AddBox(Matrix4x4.CreateTranslation(pedal) * world, new Vector3(0.045f, 0.009f, 0.04f), plain ?? Dark);
        }
    }

    /// <summary>Chain and cassette.</summary>
    public static void AddChain(ref PropMeshBuilder solid, CycleDefinition cycle, in CyclePose pose, Vector3? plain, in Matrix4x4 world)
    {
        const float CogRadius = 0.045f; // Where the chain runs.
        if (cycle.Motor is { } motor)
        {
            AddMotorChain(ref solid, motor, pose, plain, world);
            return;
        }

        var crank = cycle.Pedals!.Crank;
        var side = new Vector3(DriveSide, 0f, 0f);
        var ring = crank.Position + side;
        var cog = pose.RearHub + side;
        var cassette = cycle.Frame.RearShock ? 0.095f : 0.06f;
        solid.AddCylinder(Matrix4x4.CreateTranslation(cog - new Vector3(0.012f, 0f, 0f)) * world, cassette, 0.004f, DiscSegments, plain ?? Dark, plain ?? Metal, plain ?? Metal);
        solid.AddCylinder(Matrix4x4.CreateTranslation(cog) * world, CogRadius, 0.004f, DiscSegments, plain ?? Dark, plain ?? Metal, plain ?? Metal);
        var idler = cog + new Vector3(0f, -0.13f, -0.03f); // Of the derailleur.
        Rod(ref solid, ring + new Vector3(0f, crank.RingRadius, 0f), cog + new Vector3(0f, CogRadius, 0f), 0.004f, 4, plain ?? Metal, world);
        Rod(ref solid, ring - new Vector3(0f, crank.RingRadius, 0f), idler, 0.004f, 4, plain ?? Metal, world);
        Rod(ref solid, idler, cog - new Vector3(0f, CogRadius * 0.5f, 0f), 0.011f, 4, plain ?? Dark, world);
    }

    /// <summary>With its post.</summary>
    public static void AddSaddle(ref PropMeshBuilder solid, CycleFrameDefinition frame, Vector3? plain, in Matrix4x4 world)
    {
        var top = frame.Saddle.Position;
        var color = plain ?? Dark;
        Rod(ref solid, frame.SeatTop.Position, top - new Vector3(0f, 0.025f, 0f), 0.014f, TubeSides, plain ?? Metal, world);
        solid.AddBox(Matrix4x4.CreateTranslation(top + new Vector3(0f, -0.014f, 0.07f)) * world, new Vector3(0.07f, 0.014f, 0.055f), color);
        solid.AddBox(Matrix4x4.CreateTranslation(top + new Vector3(0f, -0.014f, -0.055f)) * world, new Vector3(0.025f, 0.012f, 0.075f), color);
    }

    /// <summary>With its stem.</summary>
    /// <param name="front">What turns with it, to world.</param>
    public static void AddHandlebar(ref PropMeshBuilder solid, CycleDefinition cycle, Vector3? plain, in Matrix4x4 front)
    {
        var bar = cycle.Handlebar;
        var at = bar.Position;
        var color = plain ?? Dark;
        var post = cycle.Frame.HeadTop.Position + (cycle.Frame.SteeringAxis * 0.03f);
        Rod(ref solid, cycle.Frame.HeadTop.Position, post, 0.017f, TubeSides, color, front);
        Rod(ref solid, post, at, 0.016f, TubeSides, color, front);
        Span<Vector3> path = stackalloc Vector3[8];
        for (var side = -1f; side <= 1f; side += 2f)
        {
            if (bar.AeroSpeed > 0f)
            {
                var pad = bar.AeroPad(side);
                var tip = bar.AeroGrip(side);
                var rail = pad.Y - 0.012f;
                Rod(ref solid, new Vector3(pad.X, at.Y, at.Z), new Vector3(pad.X, rail, at.Z), 0.009f, ThinSides, color, front);
                solid.AddBox(Matrix4x4.CreateTranslation(pad - new Vector3(0f, 0.004f, 0f)) * front, new Vector3(0.04f, 0.006f, 0.05f), color);
                Rod(ref solid, new Vector3(pad.X, rail, pad.Z + 0.04f), tip with { Z = tip.Z - 0.05f, Y = rail }, 0.011f, TubeSides, color, front);
            }

            var end = side * bar.HalfWidth;
            if (!bar.Drop)
            {
                var tip = at + new Vector3(end, 0f, HandlebarDefinition.SweepBack);
                var grip = Vector3.Lerp(at, tip, 0.68f);
                Rod(ref solid, at, tip, 0.012f, TubeSides, color, front);
                Rod(ref solid, grip, tip, 0.017f, TubeSides, plain ?? Metal * 0.4f, front);
                continue;
            }

            path[0] = at;
            path[1] = at + new Vector3(end * 0.88f, 0f, 0f);
            path[2] = at + new Vector3(end, 0f, -0.03f);
            path[3] = at + new Vector3(end, -0.015f, -0.075f);
            path[4] = at + new Vector3(end, -0.06f, -0.095f);
            path[5] = at + new Vector3(end, -0.105f, -0.07f);
            path[6] = at + new Vector3(end, -0.125f, -0.02f);
            path[7] = at + new Vector3(end, -0.127f, 0.04f);
            for (var i = 0; i < path.Length; i++)
            {
                path[i] = Vector3.Transform(path[i], front);
            }

            solid.AddTube(path, 0.013f, TubeSides, color, capped: true);
            var hood = at + new Vector3(end, 0.005f, -HandlebarDefinition.HoodReach - 0.02f);
            solid.AddBox(Matrix4x4.CreateRotationX(0.35f) * Matrix4x4.CreateTranslation(hood) * front, new Vector3(0.014f, 0.02f, 0.045f), color);
            Rod(ref solid, hood + new Vector3(0f, 0f, -0.035f), hood + new Vector3(0f, -0.1f, -0.02f), 0.006f, 4, plain ?? Metal, front);
        }
    }

    /// <summary>On the left, down on the ground or folded along the chainstay.</summary>
    public static void AddStand(ref PropMeshBuilder solid, CycleDefinition cycle, bool down, Vector3? plain, in Matrix4x4 world)
    {
        const float Out = 0.2f;
        var root = cycle.Middle + new Vector3(-0.045f, 0.005f, 0.07f);
        var foot = down
            ? new Vector3(-Out, Out * MathF.Tan(cycle.RestLean * (MathF.PI / 180f)), root.Z + 0.03f)
            : root + new Vector3(-0.03f, 0.02f, 0.27f);
        Rod(ref solid, root, foot, 0.008f, ThinSides, plain ?? Metal, world);
    }

    /// <summary>Flat ring about the X axis: its four faces.</summary>
    private static void AddRing(ref PropMeshBuilder solid, Vector3 center, float inner, float outer, float halfWidth, Vector3 color, in Matrix4x4 world)
    {
        var across = new Vector3(halfWidth, 0f, 0f);
        for (var i = 0; i < WheelSegments; i++)
        {
            var a = CyclePose.Around(MathF.Tau * i / WheelSegments);
            var b = CyclePose.Around(MathF.Tau * (i + 1) / WheelSegments);
            var inside = Vector3.Transform(center + ((a + b) * 0.25f * (inner + outer)), world);
            var (a0, a1, b0, b1) = (center + (a * inner), center + (a * outer), center + (b * inner), center + (b * outer));
            Face(ref solid, a1 - across, b1 - across, b1 + across, a1 + across, world);
            Face(ref solid, a0 - across, b0 - across, b0 + across, a0 + across, world);
            Face(ref solid, a0 - across, a1 - across, b1 - across, b0 - across, world);
            Face(ref solid, a0 + across, a1 + across, b1 + across, b0 + across, world);

            void Face(ref PropMeshBuilder solid, Vector3 p0, Vector3 p1, Vector3 p2, Vector3 p3, in Matrix4x4 world) => solid.AddQuad(
                Vector3.Transform(p0, world), Vector3.Transform(p1, world), Vector3.Transform(p2, world), Vector3.Transform(p3, world), inside, color);
        }
    }

    private static void Rod(ref PropMeshBuilder solid, Vector3 a, Vector3 b, float radius, int sides, Vector3 color, in Matrix4x4 world) =>
        solid.AddRod(Vector3.Transform(a, world), Vector3.Transform(b, world), radius, sides, color);
}

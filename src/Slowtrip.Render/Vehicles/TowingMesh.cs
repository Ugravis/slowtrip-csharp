using System.Numerics;
using Slowtrip.Render.Props;
using Slowtrip.Vehicles.Definitions;

namespace Slowtrip.Render.Vehicles;

/// <summary>Dev solids of winches, tow points and hitches, as few triangles as they read with, modelled facing forward (-Z) and turned to their side.</summary>
internal static class TowingMesh
{
    private const int DrumSegments = 12;
    private const int RingPoints = 11;
    private const int RingSides = 5;
    private const int PlateSegments = 18;

    private static readonly Vector3 DrumColor = new(0.13f, 0.14f, 0.16f);
    private static readonly Vector3 BasicColor = new(0.55f, 0.06f, 0.06f);
    private static readonly Vector3 HitchColor = new(0.36f, 0.38f, 0.42f);
    private static readonly Vector3 LightColor = new(0.62f, 0.63f, 0.65f);

    /// <summary>A drum across the bumper, half out of it.</summary>
    public static void AddWinch(ref PropMeshBuilder solid, WinchDefinition winch, in Matrix4x4 body) =>
        solid.AddCylinder(Matrix4x4.CreateTranslation(winch.Position) * body, WinchDefinition.DrumRadius, WinchDefinition.DrumHalfWidth, DrumSegments, DrumColor, DrumColor, DrumColor);

    /// <summary>A ring, on a block or at the end of a thin rod.</summary>
    public static void AddTowPoint(ref PropMeshBuilder solid, TowPointDefinition point, in Matrix4x4 body)
    {
        var world = point.Side.Facing() * Matrix4x4.CreateTranslation(point.Position) * body;
        var center = new Vector3(0f, 0f, -point.Reach);
        if (point.Kind == TowPointKind.Light)
        {
            solid.AddRod(Vector3.Transform(Vector3.Zero, world), Vector3.Transform(center + new Vector3(0f, 0f, 0.032f), world), 0.01f, RingSides, LightColor);
            Ring(ref solid, world, center, 0.032f, 0.01f, LightColor);
            return;
        }

        solid.AddBox(Matrix4x4.CreateTranslation(0f, 0f, -0.0125f) * world, new Vector3(point.HalfSize, point.HalfSize, 0.0125f), BasicColor);
        Ring(ref solid, world, center, 0.052f, 0.014f, BasicColor);
    }

    /// <summary>What trailers go on: a ball or a hook at the end of a bar, a ball on the floor of a bed, or the plate of a fifth wheel.</summary>
    /// <param name="height">Of the point a trailer turns about: a plate on a lift goes up and down.</param>
    public static void AddHitch(ref PropMeshBuilder solid, VehicleDefinition d, HitchDefinition hitch, float height, in Matrix4x4 body)
    {
        var at = new Vector3(0f, height, -hitch.Forward);
        if (hitch.Kind.IsFifthWheel())
        {
            const float Thickness = 0.03f; // Half.
            var plate = Matrix4x4.CreateRotationZ(MathF.PI * 0.5f) * Matrix4x4.CreateTranslation(at - new Vector3(0f, Thickness, 0f)) * body;
            solid.AddCylinder(plate, 0.46f, Thickness, PlateSegments, HitchColor, HitchColor, HitchColor);
            var foot = MathF.Min(d.FrameTop, height - (4f * Thickness));
            var stand = (height - (2f * Thickness) - foot) * 0.5f;
            for (var side = -1f; side <= 1f; side += 2f)
            {
                solid.AddBox(Matrix4x4.CreateTranslation(side * 0.34f, foot + stand, at.Z) * body, new Vector3(0.05f, stand, 0.16f), DrumColor);
            }

            return;
        }

        if (hitch.Kind == HitchKind.Gooseneck)
        {
            var plate = new Vector3(0.15f, 0.01f, 0.15f);
            solid.AddBox(Matrix4x4.CreateTranslation(at with { Y = d.Cargo.Bottom + plate.Y }) * body, plate, HitchColor);
            Ball(ref solid, at, height - d.Cargo.Bottom, body);
            return;
        }

        // A square bar from under the body's rear end.
        var rear = -d.Chassis.BodyForward + (d.Chassis.Length * 0.5f);
        var start = rear - 0.2f;
        if (hitch.Kind == HitchKind.Ball)
        {
            var end = at.Z + 0.04f;
            solid.AddBox(Matrix4x4.CreateTranslation(0f, height - 0.09f, (start + end) * 0.5f) * body, new Vector3(0.03f, 0.02f, MathF.Max(end - start, 0.02f) * 0.5f), DrumColor);
            Ball(ref solid, at, 0.09f, body);
            return;
        }

        if (hitch.Kind == HitchKind.UnderslungHook)
        {
            // Under the frame: a bar across between two plates that come down from the rails, just ahead of the hook.
            const float Ahead = 0.2f;
            const float PlateX = 0.445f;
            var z = at.Z - Ahead;
            var half = (d.FrameTop - height) * 0.5f;
            for (var side = -1f; side <= 1f; side += 2f)
            {
                solid.AddBox(Matrix4x4.CreateTranslation(side * PlateX, height + half, z) * body, new Vector3(0.012f, half, 0.1f), DrumColor);
            }

            solid.AddBox(Matrix4x4.CreateTranslation(0f, height, z) * body, new Vector3(PlateX, 0.05f, 0.04f), DrumColor);
            start = z;
        }

        AddPintle(ref solid, at, start, hitch.Kind == HitchKind.Combined, body);
    }

    /// <summary>
    /// Pintle hook: a plate at the end of the bar, a lower jaw that curves up through the drawbar's eye, and a latch
    /// closing over it. With <paramref name="ball"/>, the lower jaw ends in a tow ball.
    /// </summary>
    private static void AddPintle(ref PropMeshBuilder solid, Vector3 at, float start, bool ball, in Matrix4x4 body)
    {
        const float PlateBack = 0.105f; // Its rear face, ahead of the jaw's tip.
        var plate = at.Z - PlateBack - 0.01f;
        solid.AddBox(Matrix4x4.CreateTranslation(0f, at.Y, (start + plate) * 0.5f) * body, new Vector3(0.035f, 0.035f, MathF.Max(plate - start, 0.02f) * 0.5f), DrumColor);
        solid.AddBox(Matrix4x4.CreateTranslation(0f, at.Y, plate) * body, new Vector3(0.065f, 0.085f, 0.01f), HitchColor);

        // Heights and distances from the point the trailer turns about: up, back.
        var tip = ball ? -0.02f : 0.045f;
        Jaw(ref solid, [new(-0.05f, -PlateBack), new(-0.085f, -0.055f), new(-0.065f, 0f), new(tip, 0f)], 0.02f, HitchColor, body);
        Jaw(ref solid, [new(0.055f, -PlateBack), new(0.09f, -0.07f), new(0.095f, -0.03f), new(0.06f, 0.01f)], 0.018f, BasicColor, body);
        if (ball)
        {
            solid.AddSphere(Vector3.Transform(at, body), 0.03f, 6, 10, LightColor);
        }

        void Jaw(ref PropMeshBuilder mesh, scoped ReadOnlySpan<Vector2> path, float thickness, Vector3 color, in Matrix4x4 world)
        {
            Span<Vector3> points = stackalloc Vector3[path.Length];
            for (var i = 0; i < path.Length; i++)
            {
                points[i] = Vector3.Transform(at + new Vector3(0f, path[i].X, path[i].Y), world);
            }

            mesh.AddTube(points, thickness, 6, color, capped: true);
        }
    }

    /// <summary>A ring at <paramref name="center"/>, lying flat: a drawbar's eye.</summary>
    public static void AddEye(ref PropMeshBuilder solid, Vector3 center, float radius, float thickness, Vector3 color, in Matrix4x4 body)
    {
        Ring(ref solid, Matrix4x4.CreateRotationZ(MathF.PI * 0.5f) * Matrix4x4.CreateTranslation(center) * body, Vector3.Zero, radius, thickness, color);
    }

    private static void Ball(ref PropMeshBuilder solid, Vector3 center, float post, in Matrix4x4 body)
    {
        solid.AddRod(Vector3.Transform(center - new Vector3(0f, post, 0f), body), Vector3.Transform(center, body), 0.018f, RingSides, LightColor);
        solid.AddSphere(Vector3.Transform(center, body), 0.03f, 6, 10, LightColor);
    }

    private static void Ring(ref PropMeshBuilder solid, in Matrix4x4 world, Vector3 center, float radius, float thickness, Vector3 color)
    {
        Span<Vector3> ring = stackalloc Vector3[RingPoints];
        for (var i = 0; i < RingPoints; i++)
        {
            var (sin, cos) = MathF.SinCos(MathF.Tau * i / (RingPoints - 1));
            ring[i] = Vector3.Transform(center + new Vector3(0f, sin * radius, cos * radius), world);
        }

        solid.AddTube(ring, thickness, RingSides, color);
    }
}

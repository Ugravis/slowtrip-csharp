using System.Numerics;
using Slowtrip.Render.Props;
using Slowtrip.Vehicles.Definitions;
using Slowtrip.Vehicles.Simulation;

namespace Slowtrip.Render.Vehicles;

/// <summary>Dev solids of what a trailer has and a vehicle has not: what it is towed by, and the legs it stands on.</summary>
internal static class TrailerMesh
{
    private const int Sides = 6;
    private const int WheelSegments = 12;
    private const float BarRadius = 0.035f;
    private const float LegRadius = 0.05f;
    private const float PinRadius = 0.045f;
    private const float PinLength = 0.09f; // Under the plate it rests on.
    private const float RubbingPlateRadius = 0.42f;
    private const float RubbingPlateHalf = 0.012f;
    private const int RubbingPlateSegments = 18;
    private const float JockeyRadius = 0.11f;

    private static readonly Vector3 BarColor = new(0.30f, 0.31f, 0.34f);
    private static readonly Vector3 LegColor = new(0.45f, 0.47f, 0.50f);
    private static readonly Vector3 CouplerColor = new(0.62f, 0.63f, 0.65f);
    private static readonly Vector3 RubberColor = new(0.10f, 0.10f, 0.11f);

    public static void Add(ref PropMeshBuilder solid, Vehicle vehicle, TrailerDefinition trailer, in Matrix4x4 world)
    {
        if (trailer.Coupling == CouplingKind.Gooseneck)
        {
            AddPost(ref solid, vehicle.Definition, vehicle.Coupler, vehicle.PostFoot, world);
        }
        else
        {
            AddCoupler(ref solid, vehicle.Definition, trailer, vehicle.Coupler, world);
        }

        AddSheaths(ref solid, trailer.Legs, world);
        AddLegs(ref solid, trailer.Legs, vehicle.LegFoot(0), vehicle.LegFoot(1), world);
    }

    /// <summary>A gooseneck's post, that slides in a sheath under the neck, and the socket that covers the ball.</summary>
    /// <param name="postFoot">Height of the middle of the ball it covers, or would.</param>
    internal static void AddPost(ref PropMeshBuilder solid, VehicleDefinition d, Vector3 coupler, float postFoot, in Matrix4x4 world)
    {
        const float Sheath = 0.18f; // Shorter than the post at its highest.
        const float Socket = 0.1f;
        const float Covers = 0.03f; // Below the middle of the ball.
        var top = coupler with { Y = d.NoseBottom };
        var foot = top with { Y = postFoot - Covers };
        Rod(ref solid, top, top with { Y = top.Y - Sheath }, 0.085f, BarColor, world);
        Rod(ref solid, top with { Y = top.Y - 0.05f }, foot with { Y = foot.Y + 0.02f }, 0.055f, LegColor, world);
        Rod(ref solid, foot with { Y = foot.Y + Socket }, foot, 0.07f, CouplerColor, world);
    }

    internal static void AddCoupler(ref PropMeshBuilder solid, VehicleDefinition d, TrailerDefinition trailer, Vector3 at, in Matrix4x4 world)
    {
        switch (trailer.Coupling)
        {
            case CouplingKind.Ball or CouplingKind.Hook or CouplingKind.LowDrawbar:
                // At the end of the drawbar, part of the frame: what goes on the ball or in the hook.
                if (trailer.Coupling == CouplingKind.Ball)
                {
                    solid.AddBox(Matrix4x4.CreateTranslation(at + new Vector3(0f, 0.04f, 0.04f)) * world, new Vector3(0.045f, 0.035f, 0.1f), CouplerColor);
                }
                else
                {
                    TowingMesh.AddEye(ref solid, at, 0.075f, 0.022f, CouplerColor, world);
                }

                break;
            default:
                // The kingpin, in the middle of the round plate that rests on the fifth wheel.
                var flat = Matrix4x4.CreateRotationZ(MathF.PI * 0.5f) * Matrix4x4.CreateTranslation(at + new Vector3(0f, RubbingPlateHalf, 0f)) * world;
                solid.AddCylinder(flat, RubbingPlateRadius, RubbingPlateHalf, RubbingPlateSegments, BarColor, CouplerColor, CouplerColor);
                Rod(ref solid, at with { Y = d.NoseBottom + 0.01f }, at - new Vector3(0f, PinLength, 0f), PinRadius, CouplerColor, world);
                break;
        }
    }

    /// <summary>What a pair of legs slides in, and the bar between them; nothing for a jockey wheel.</summary>
    internal static void AddSheaths(ref PropMeshBuilder solid, LandingLegsDefinition legs, in Matrix4x4 world)
    {
        if (legs.Offset <= 0f)
        {
            return;
        }

        for (var side = -1f; side <= 1f; side += 2f)
        {
            var top = new Vector3(side * legs.Offset, legs.Top, -legs.Forward);
            Rod(ref solid, top, Vector3.Lerp(top, top with { Y = legs.RaisedHeight }, 0.9f), LegRadius * 1.4f, BarColor, world);
        }

        var brace = MathF.Min(legs.Top, legs.RaisedHeight + 0.15f);
        Rod(ref solid, new Vector3(-legs.Offset, brace, -legs.Forward), new Vector3(legs.Offset, brace, -legs.Forward), BarRadius * 0.7f, BarColor, world);
    }

    /// <summary>What moves of them, down to the feet at <paramref name="left"/> and <paramref name="right"/>, heights in vehicle space.</summary>
    internal static void AddLegs(ref PropMeshBuilder solid, LandingLegsDefinition legs, float left, float right, in Matrix4x4 world)
    {
        if (legs.Offset <= 0f)
        {
            // A jockey wheel on the drawbar.
            var foot = new Vector3(0f, left, -legs.Forward);
            var hub = foot + new Vector3(0f, JockeyRadius, 0f);
            Rod(ref solid, foot with { Y = MathF.Max(legs.Top, hub.Y + 0.1f) }, hub, LegRadius * 0.5f, LegColor, world);
            solid.AddCylinder(Matrix4x4.CreateTranslation(hub) * world, JockeyRadius, 0.035f, WheelSegments, RubberColor, LegColor, LegColor);
            return;
        }

        for (var side = 0; side < 2; side++)
        {
            var foot = new Vector3((side == 0 ? -1f : 1f) * legs.Offset, side == 0 ? left : right, -legs.Forward);
            var top = foot with { Y = legs.Top };
            Rod(ref solid, top with { Y = top.Y - 0.05f }, foot, LegRadius, LegColor, world); // From inside its sheath: their ends would fight.
            solid.AddBox(Matrix4x4.CreateTranslation(foot + new Vector3(0f, 0.015f, 0f)) * world, new Vector3(0.13f, 0.015f, 0.13f), LegColor);
        }
    }

    private static void Rod(ref PropMeshBuilder solid, Vector3 a, Vector3 b, float radius, Vector3 color, in Matrix4x4 world) =>
        solid.AddRod(Vector3.Transform(a, world), Vector3.Transform(b, world), radius, Sides, color);
}

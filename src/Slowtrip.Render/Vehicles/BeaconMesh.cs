using System.Numerics;
using Slowtrip.Render.Props;
using Slowtrip.Vehicles.Definitions;

namespace Slowtrip.Render.Vehicles;

/// <summary>
/// Dev look of a rotating beacon: a base and an amber dome, straight then rounded at the top like that of a classic halogen one, which never change, and an upright plate in its middle, its mirror, that spins and
/// flashes while it is lit and stands still otherwise. No light is cast. Allocation-free.
/// </summary>
internal static class BeaconMesh
{
    private const int Sides = 12;
    private const int CapRings = 3;
    private const float BaseRadius = 0.085f;
    private const float BaseHeight = 0.05f;
    private const float DomeRadius = 0.075f;
    private const float WallHeight = 0.095f; // Its straight part...
    private const float CapHeight = 0.045f; // ...and the rounded one.
    private const float DomeAlpha = 0.42f;
    private const float PlateBottom = 0.012f; // Over the base.
    private const float PlateTop = 0.1f;
    private const float PlateHalfWidth = 0.042f;
    private const int Turns = 2; // Per Period...
    private const int Flashes = 3; // ...not a multiple: the flashes do not always come at the same angles.

    /// <summary>Seconds after which the motion repeats.</summary>
    public const float Period = 1f;

    /// <summary>Vertices of <see cref="AddPlates"/>, at most.</summary>
    public static int PlateVertexCount => 2 * 6;

    private static readonly Vector3 BaseColor = new(0.14f, 0.15f, 0.17f);
    private static readonly Vector3 DomeColor = new(1f, 0.45f, 0.04f);
    private static readonly Vector3 PlateColor = new(0.80f, 0.36f, 0.05f); // Off: a mirror seen through the amber dome.
    private static readonly Vector3 DimColor = new(1f, 0.55f, 0.10f);
    private static readonly Vector3 FlashColor = new(1f, 0.95f, 0.70f);

    public static void Add(ref PropMeshBuilder solid, ref PropMeshBuilder shell, BeaconDefinition beacon, in Matrix4x4 world)
    {
        var alpha = shell.Alpha;
        shell.Alpha = DomeAlpha;
        Span<Vector3> wall = stackalloc Vector3[2];
        for (var i = 0; i < beacon.Count; i++)
        {
            var foot = beacon.Position(i);
            var top = foot + new Vector3(0f, BaseHeight, 0f);
            solid.AddRod(Vector3.Transform(foot, world), Vector3.Transform(top, world), BaseRadius, Sides, BaseColor);
            var shoulder = top + new Vector3(0f, WallHeight, 0f);
            wall[0] = Vector3.Transform(top, world);
            wall[1] = Vector3.Transform(shoulder, world);
            shell.AddTube(wall, DomeRadius, Sides, DomeColor);
            shell.AddDome(Matrix4x4.CreateTranslation(shoulder) * world, DomeRadius, CapHeight, CapRings, Sides, DomeColor);
        }

        shell.Alpha = alpha;
    }

    /// <summary>
    /// The plates, one face each, seen from both sides: opaque but in the translucent mesh, after every dome: these would hide them, dark at night.
    /// </summary>
    /// <param name="time">Seconds it has been lit for, within <see cref="Period"/>.</param>
    public static void AddPlates(ref PropMeshBuilder shell, BeaconDefinition beacon, float time, bool lit, in Matrix4x4 world)
    {
        var alpha = shell.Alpha;
        shell.Alpha = 1f;
        shell.Emissive = lit;
        for (var i = 0; i < beacon.Count; i++)
        {
            var phase = (time / Period) + (0.5f * i); // The two of a pair flash in turn.
            var pulse = 0.5f + (0.5f * MathF.Cos(MathF.Tau * Flashes * phase));
            var color = lit ? Vector3.Lerp(DimColor, FlashColor, pulse * pulse) : PlateColor; // Short flashes.
            var place = Matrix4x4.CreateRotationY(-MathF.Tau * Turns * phase) * Matrix4x4.CreateTranslation(beacon.Position(i) + new Vector3(0f, BaseHeight, 0f)) * world;
            shell.AddQuad(
                Vector3.Transform(new Vector3(-PlateHalfWidth, PlateBottom, 0f), place),
                Vector3.Transform(new Vector3(PlateHalfWidth, PlateBottom, 0f), place),
                Vector3.Transform(new Vector3(PlateHalfWidth, PlateTop, 0f), place),
                Vector3.Transform(new Vector3(-PlateHalfWidth, PlateTop, 0f), place),
                Vector3.Transform(-Vector3.UnitZ, place),
                color);
        }

        shell.Emissive = false;
        shell.Alpha = alpha;
    }
}

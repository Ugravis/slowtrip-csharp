using System.Numerics;
using Slowtrip.Vehicles.Display;

namespace Slowtrip.Render.Holograms;

/// <summary>
/// Smoke of a <see cref="BlueprintRide"/> as light: one soft disc per puff, each a hologram part turned to the eye. The
/// geometry never changes: one draw call, no upload. Allocation-free after <see cref="Build"/>.
/// </summary>
public static class SmokeHologram
{
    private const float Glow = 2.6f; // Of a disc facing the eye, which the shader leaves dim.
    private const float NearStart = 0.4f; // m from the eye: puffs vanish before they fill the view...
    private const float NearEnd = 1.8f; // ...and are whole from here.

    public static void Build(HologramMesh mesh)
    {
        mesh.Clear();
        for (var i = 0; i < RideSmoke.MaxPuffs; i++)
        {
            mesh.AddDisc(i);
        }
    }

    /// <summary>Puts the discs where the puffs are.</summary>
    /// <param name="shows">0 to 1, all of them.</param>
    public static void Place(ReadOnlySpan<RidePuff> puffs, Vector3 eye, Vector3 color, float shows, Span<HologramPart> parts)
    {
        for (var i = 0; i < RideSmoke.MaxPuffs; i++)
        {
            parts[i] = default; // No size: nothing to draw.
            if (i >= puffs.Length)
            {
                continue;
            }

            ref readonly var puff = ref puffs[i];
            var toEye = eye - puff.Center;
            var distance = toEye.Length();
            var opacity = shows * puff.Opacity * Math.Clamp((distance - NearStart) / (NearEnd - NearStart), 0f, 1f);
            if (opacity <= 0f)
            {
                continue;
            }

            var facing = toEye / distance;
            var right = Vector3.Normalize(Vector3.Cross(MathF.Abs(facing.Y) < 0.99f ? Vector3.UnitY : Vector3.UnitX, facing));
            var up = Vector3.Cross(facing, right);
            parts[i].World = new Matrix4x4(
                right.X * puff.Radius, right.Y * puff.Radius, right.Z * puff.Radius, 0f,
                up.X * puff.Radius, up.Y * puff.Radius, up.Z * puff.Radius, 0f,
                facing.X, facing.Y, facing.Z, 0f,
                puff.Center.X, puff.Center.Y, puff.Center.Z, 1f);
            parts[i].Color = new Vector4(color, opacity);
            parts[i].State = new Vector4(0f, 0f, Glow, 0f);
        }
    }
}

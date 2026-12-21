using System.Numerics;

namespace Slowtrip.Render;

/// <summary>Packs normals and colors into the 32-bit vertex attributes the shaders read.</summary>
public static class VertexPacking
{
    /// <summary>xyz to signed bytes (BYTE4_NORM); the w byte is left 0.</summary>
    public static uint PackSnorm(Vector3 n) =>
        (uint)(byte)(sbyte)MathF.Round(n.X * 127f)
        | ((uint)(byte)(sbyte)MathF.Round(n.Y * 127f) << 8)
        | ((uint)(byte)(sbyte)MathF.Round(n.Z * 127f) << 16);

    /// <summary>RGB to unsigned bytes (UBYTE4_NORM), alpha 255.</summary>
    public static uint PackUnorm(Vector3 c) => PackUnorm(c, 1f);

    /// <summary>RGB and alpha to unsigned bytes (UBYTE4_NORM).</summary>
    public static uint PackUnorm(Vector3 c, float alpha) =>
        (uint)MathF.Round(Math.Clamp(c.X, 0f, 1f) * 255f)
        | ((uint)MathF.Round(Math.Clamp(c.Y, 0f, 1f) * 255f) << 8)
        | ((uint)MathF.Round(Math.Clamp(c.Z, 0f, 1f) * 255f) << 16)
        | ((uint)MathF.Round(Math.Clamp(alpha, 0f, 1f) * 255f) << 24);
}

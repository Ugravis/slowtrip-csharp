using System.Numerics;
using System.Runtime.InteropServices;

namespace Slowtrip.Render.Vehicles;

/// <summary>Vertex of the unit shaft, as <c>shaft.vert.hlsl</c> reads it.</summary>
[StructLayout(LayoutKind.Sequential)]
public struct ShaftVertex
{
    /// <summary>xyz: from the end, in radii, the shaft along Z. w: which end, 0 or 1.</summary>
    public Vector4 Place;

    /// <summary>xyz: normal. w: turns round the axis.</summary>
    public Vector4 Normal;

    public static readonly unsafe uint Size = (uint)sizeof(ShaftVertex);
}

/// <summary>A shaft of any length and radius: a smooth tube. Built once.</summary>
public static class ShaftMesh
{
    private const int Sides = 14;

    /// <summary>Triangle list, wound counter-clockwise seen from outside.</summary>
    public static ShaftVertex[] Build()
    {
        var mesh = new List<ShaftVertex>();
        for (var i = 0; i < Sides; i++)
        {
            var a = Side(i, 0f);
            var b = Side(i + 1, 0f);
            var c = Side(i + 1, 1f);
            var d = Side(i, 1f);
            mesh.AddRange([a, b, c, a, c, d]);
        }

        return [.. mesh];
    }

    private static ShaftVertex Side(int index, float end)
    {
        var turns = index / (float)Sides; // Up to 1, not back to 0: the stripes wind across the seam.
        var (sin, cos) = MathF.SinCos(turns * MathF.Tau);
        return new ShaftVertex { Place = new Vector4(cos, sin, 0f, end), Normal = new Vector4(cos, sin, 0f, turns) };
    }
}

using System.Numerics;
using System.Runtime.InteropServices;

namespace Slowtrip.Render.Vehicles;

/// <summary>Vertex of the unit shaft, as <c>shaft.vert.hlsl</c> reads it.</summary>
[StructLayout(LayoutKind.Sequential)]
public struct ShaftVertex
{
    /// <summary>xyz: from the end, in radii, the shaft along Z. w: which end, 0 or 1.</summary>
    public Vector4 Place;

    /// <summary>xyz: normal. w: turns round the axis, -1 on the joints.</summary>
    public Vector4 Normal;

    public static readonly unsafe uint Size = (uint)sizeof(ShaftVertex);
}

/// <summary>A shaft of any length and radius: a smooth tube and a universal joint, a cross, at each end. Built once.</summary>
public static class ShaftMesh
{
    private const int Sides = 14;
    private const float JointAt = 0.6f; // Middle of the joints, from the ends.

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

        for (var end = 0f; end <= 1f; end++)
        {
            var z = end == 0f ? JointAt : -JointAt;
            AddBox(mesh, new Vector3(1.75f, 0.6f, 0.6f), z, end);
            AddBox(mesh, new Vector3(0.6f, 1.75f, 0.5f), z, end); // Thinner: no faces in the same plane.
        }

        return [.. mesh];
    }

    private static ShaftVertex Side(int index, float end)
    {
        var turns = index / (float)Sides; // Up to 1, not back to 0: the stripes wind across the seam.
        var (sin, cos) = MathF.SinCos(turns * MathF.Tau);
        return new ShaftVertex { Place = new Vector4(cos, sin, 0f, end), Normal = new Vector4(cos, sin, 0f, turns) };
    }

    private static void AddBox(List<ShaftVertex> mesh, Vector3 half, float z, float end)
    {
        for (var axis = 0; axis < 3; axis++)
        {
            for (var sign = -1f; sign <= 1f; sign += 2f)
            {
                var n = Unit(axis) * sign;
                var u = Unit((axis + 1) % 3);
                var v = Vector3.Cross(n, u);
                var a = Corner(n - u - v);
                var b = Corner(n + u - v);
                var c = Corner(n + u + v);
                var d = Corner(n - u + v);
                mesh.AddRange([a, b, c, a, c, d]);

                ShaftVertex Corner(Vector3 at) => new()
                {
                    Place = new Vector4((at * half) + new Vector3(0f, 0f, z), end),
                    Normal = new Vector4(n, -1f),
                };
            }
        }
    }

    private static Vector3 Unit(int axis) => axis switch
    {
        0 => Vector3.UnitX,
        1 => Vector3.UnitY,
        _ => Vector3.UnitZ,
    };
}

using System.Numerics;
using Slowtrip.Vehicles.Definitions;

namespace Slowtrip.Vehicles.Simulation;

/// <summary>
/// The triangle of a ram that turns something about an axis across the vehicle: the axis, its anchor on what holds it, its anchor on what it moves. Two
/// sides never change; the ram is the third, and its length gives the angle. For beds, booms, hatches... Pure arithmetic.
/// </summary>
public readonly struct RamLinkage
{
    private readonly float _squares; // Of the two sides that do not change, summed.
    private readonly float _product; // Twice their product.
    private readonly float _rest; // Angle between them at 0, rad.

    /// <param name="pivot">The axis, in the space of the ram's anchors.</param>
    public RamLinkage(RamDefinition ram, Vector3 pivot)
    {
        var from = ram.Base.Position - pivot;
        var to = ram.Tip.Position - pivot;
        var (a, b) = (new Vector2(-from.Z, from.Y), new Vector2(-to.Z, to.Y));
        _squares = a.LengthSquared() + b.LengthSquared();
        _product = 2f * a.Length() * b.Length();
        _rest = MathF.IEEERemainder(MathF.Atan2(b.Y, b.X) - MathF.Atan2(a.Y, a.X), MathF.Tau);
    }

    /// <summary>It can push that far, radians: it neither starts nor ends in line with the axis.</summary>
    public bool Reaches(float angle) => _rest > 0.02f && _rest + angle < MathF.PI - 0.02f;

    /// <summary>Between its anchors, m, when what it moves has turned by <paramref name="angle"/>, radians.</summary>
    public float LengthAt(float angle) => MathF.Sqrt(_squares - (_product * MathF.Cos(_rest + angle)));

    public float AngleAt(float length) => MathF.Acos(Math.Clamp((_squares - (length * length)) / _product, -1f, 1f)) - _rest;
}

/// <summary>Where a ram is: its barrel from <paramref name="Base"/> to <paramref name="Mouth"/>, its rod from <paramref name="Heel"/>, in the barrel, to <paramref name="Tip"/>.</summary>
public readonly record struct RamPose(Vector3 Base, Vector3 Mouth, Vector3 Heel, Vector3 Tip)
{
    /// <param name="moved">Takes what the ram moves from where it is with the ram all the way in to where it is now.</param>
    public static RamPose Of(RamDefinition ram, in Matrix4x4 moved) => Of(ram, moved, Vector3.Distance(ram.Base.Position, ram.Tip.Position));

    /// <summary>The same for one that is not all the way in where its anchors are defined, but <paramref name="shut"/> long, anchor to anchor, when it is.</summary>
    public static RamPose Of(RamDefinition ram, in Matrix4x4 moved, float shut)
    {
        var from = ram.Base.Position;
        var tip = Vector3.Transform(ram.Tip.Position, moved);
        var way = Vector3.Normalize(tip - from);
        return new RamPose(from, from + (way * (shut - RamDefinition.RodEnd)), tip - (way * (shut - (RamDefinition.LeastDeadLength * 0.5f))), tip);
    }
}

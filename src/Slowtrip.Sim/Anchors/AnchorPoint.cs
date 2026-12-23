using System.Numerics;

namespace Slowtrip.Sim.Anchors;

/// <summary>What a fixed anchor is made of.</summary>
public enum AnchorKind : byte
{
    Bollard,
    Rock,
    Stump,
    Tree,
}

/// <summary>A fixed point of the map a winch cable can be hooked to. It never moves, whatever pulls on it.</summary>
/// <param name="Position">Where the cable ends, in world space: in the middle of the prop.</param>
/// <param name="Radius">Of the prop around it, m.</param>
/// <param name="Offered">False for a prop left out by <see cref="AnchorField.Thin"/>, next to a better one.</param>
public readonly record struct AnchorPoint(AnchorKind Kind, Vector3 Position, float Radius, bool Offered = true)
{
    /// <summary>Put there to be winched from: kept ahead of the natural props around.</summary>
    public bool IsBuilt => Kind == AnchorKind.Bollard;
}

using System.Numerics;

namespace Slowtrip.Sim.Interactables;

/// <summary>
/// Shape of a <see cref="InteractableKind.SupplyDepot"/>, in its own space: crates, wrapped pallets and drums in the open,
/// behind a <see cref="CargoBay"/>. No walls, no roof.
/// </summary>
public static class SupplyDepot
{
    /// <summary>In <see cref="Boxes"/>: so many crates, then so many wrapped pallets, then the drums.</summary>
    public const int Crates = 6;

    public const int Pallets = 3;

    private static readonly LocalBox[] Shapes =
    [
        new(new Vector3(0f, 0.5f, 0f), new Vector3(0.6f, 0.5f, 0.5f)),
        new(new Vector3(-1.4f, 0.45f, 0.1f), new Vector3(0.55f, 0.45f, 0.5f)),
        new(new Vector3(-1.35f, 1.25f, 0.1f), new Vector3(0.4f, 0.35f, 0.4f)),
        new(new Vector3(-0.7f, 0.5f, 1.5f), new Vector3(0.6f, 0.5f, 0.5f)),
        new(new Vector3(0.7f, 0.5f, 1.5f), new Vector3(0.6f, 0.5f, 0.5f)),
        new(new Vector3(0f, 1.4f, 1.5f), new Vector3(0.5f, 0.4f, 0.45f)),
        new(new Vector3(3f, 0.8f, 0.4f), new Vector3(0.6f, 0.8f, 0.5f)),
        new(new Vector3(4.6f, 0.8f, 0.4f), new Vector3(0.6f, 0.8f, 0.5f)),
        new(new Vector3(3.8f, 0.6f, 2f), new Vector3(0.6f, 0.6f, 0.5f)),
        new(new Vector3(-3.6f, 0.44f, 0.2f), new Vector3(0.3f, 0.44f, 0.3f)),
        new(new Vector3(-4.35f, 0.44f, 0.2f), new Vector3(0.3f, 0.44f, 0.3f)),
        new(new Vector3(-4f, 0.44f, 0.9f), new Vector3(0.3f, 0.44f, 0.3f)),
    ];

    /// <summary>Everything that stands there, for collisions and drawing.</summary>
    public static ReadOnlySpan<LocalBox> Boxes => Shapes;

    public static Interactable Create(Vector3 ground, Vector2 heading) => new(InteractableKind.SupplyDepot, ground, heading, CargoBay.Reach);
}

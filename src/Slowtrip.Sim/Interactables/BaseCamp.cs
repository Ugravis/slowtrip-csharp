using System.Numerics;

namespace Slowtrip.Sim.Interactables;

/// <summary>
/// Shape of a <see cref="InteractableKind.BaseCamp"/>, in its own space: an expedition's tents, ridges along Z and doors
/// towards the <see cref="CargoBay"/>, behind the crates of its deliveries, and a flag.
/// </summary>
public static class BaseCamp
{
    /// <summary>In <see cref="Boxes"/>: so many crates, then the flag's mast, then the tents.</summary>
    public const int Crates = 3;

    public const int Mast = Crates;

    private static readonly LocalBox[] Shapes =
    [
        new(new Vector3(0f, 0.4f, 0f), new Vector3(0.55f, 0.4f, 0.45f)),
        new(new Vector3(1.15f, 0.35f, 0.1f), new Vector3(0.4f, 0.35f, 0.4f)),
        new(new Vector3(0.1f, 1.05f, 0f), new Vector3(0.35f, 0.25f, 0.3f)),
        new(new Vector3(-1.6f, 2.5f, 0.6f), new Vector3(0.04f, 2.5f, 0.04f)),
        new(new Vector3(-5.6f, 0.75f, 4f), new Vector3(1.2f, 0.75f, 1.5f)),
        new(new Vector3(5.6f, 0.75f, 4f), new Vector3(1.2f, 0.75f, 1.5f)),
        new(new Vector3(-6f, 0.75f, 8.5f), new Vector3(1.2f, 0.75f, 1.5f)),
        new(new Vector3(6f, 0.75f, 8.5f), new Vector3(1.2f, 0.75f, 1.5f)),
        new(new Vector3(0f, 1.3f, 7f), new Vector3(2.3f, 1.3f, 3f)), // The mess tent.
    ];

    /// <summary>Everything that stands there, for collisions and drawing. Tents: the box around them.</summary>
    public static ReadOnlySpan<LocalBox> Boxes => Shapes;

    public static ReadOnlySpan<LocalBox> Tents => Shapes.AsSpan(Mast + 1);

    public static Interactable Create(Vector3 ground, Vector2 heading) => new(InteractableKind.BaseCamp, ground, heading, CargoBay.Reach);
}

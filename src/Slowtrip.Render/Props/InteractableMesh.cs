using Slowtrip.Sim.Interactables;

namespace Slowtrip.Render.Props;

/// <summary>Dev look of any <see cref="Interactable"/>, whatever its kind.</summary>
public static class InteractableMesh
{
    /// <summary>Vertices <see cref="Build"/> adds to the opaque mesh.</summary>
    public static int SolidVertices(InteractableKind kind) => kind == InteractableKind.RepairStation ? RepairStationMesh.SolidVertices : FuelStationMesh.SolidVertices;

    /// <summary>Vertices <see cref="Build"/> adds at most to the translucent mesh.</summary>
    public static int ShellVertices(InteractableKind kind) => kind == InteractableKind.RepairStation ? 0 : FuelStationMesh.ShellVertices;

    /// <param name="solid">Of an opaque <see cref="PropRenderer"/>.</param>
    /// <param name="shell">Of a translucent one.</param>
    public static void Build(ref PropMeshBuilder solid, ref PropMeshBuilder shell, in Interactable station)
    {
        if (station.Kind == InteractableKind.RepairStation)
        {
            RepairStationMesh.Build(ref solid, station);
        }
        else
        {
            FuelStationMesh.Build(ref solid, ref shell, station);
        }
    }
}

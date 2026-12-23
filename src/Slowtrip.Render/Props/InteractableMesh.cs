using Slowtrip.Sim.Interactables;

namespace Slowtrip.Render.Props;

/// <summary>Dev look of any <see cref="Interactable"/>, whatever its kind.</summary>
public static class InteractableMesh
{
    /// <summary>Vertices <see cref="Build"/> adds to the opaque mesh.</summary>
    public static int SolidVertices(InteractableKind kind) => kind switch
    {
        InteractableKind.FuelPump => FuelStationMesh.SolidVertices,
        InteractableKind.RepairStation => RepairStationMesh.SolidVertices,
        InteractableKind.SupplyDepot => SupplyDepotMesh.SolidVertices,
        InteractableKind.BaseCamp => BaseCampMesh.SolidVertices,
        _ => throw new ArgumentOutOfRangeException(nameof(kind)),
    };

    /// <summary>Vertices <see cref="Build"/> adds at most to the translucent mesh.</summary>
    public static int ShellVertices(InteractableKind kind) => kind == InteractableKind.FuelPump ? FuelStationMesh.ShellVertices : 0;

    /// <param name="solid">Of an opaque <see cref="PropRenderer"/>.</param>
    /// <param name="shell">Of a translucent one.</param>
    public static void Build(ref PropMeshBuilder solid, ref PropMeshBuilder shell, in Interactable station)
    {
        switch (station.Kind)
        {
            case InteractableKind.FuelPump:
                FuelStationMesh.Build(ref solid, ref shell, station);
                break;
            case InteractableKind.RepairStation:
                RepairStationMesh.Build(ref solid, station);
                break;
            case InteractableKind.SupplyDepot:
                SupplyDepotMesh.Build(ref solid, station);
                break;
            case InteractableKind.BaseCamp:
                BaseCampMesh.Build(ref solid, station);
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(station));
        }
    }
}

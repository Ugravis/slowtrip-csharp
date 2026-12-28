using Slowtrip.Render.Props;
using Slowtrip.Render.Terrain;
using Slowtrip.Sim.Terrain;

namespace Slowtrip.App;

/// <summary>Launch options, from the command line.</summary>
/// <param name="Map">Map a new game starts on.</param>
/// <param name="Seed">Terrain seed.</param>
public sealed record GameOptions(MapKind Map, ulong Seed)
{
    /// <summary>Starts in game, without the start menu (benchmarks, dev).</summary>
    public bool SkipStartMenu { get; init; }

    public bool ShowChunks { get; init; }

    public bool ShowColliders { get; init; }

    /// <summary>Keeps the quick menu open without holding X (benchmarks, dev).</summary>
    public bool ShowQuickMenu { get; init; }

    /// <summary>Opens the blueprints first, over the start menu or the game (benchmarks, dev).</summary>
    public bool ShowBlueprints { get; init; }

    /// <summary>Moment of the blueprint film to hold, s; null for no film. Opens the blueprints, over the start menu on the trailer or the vehicle asked for (benchmarks, dev).</summary>
    public float? FilmMoment { get; init; }

    /// <summary>Winch anchors with their verdicts (same as F8).</summary>
    public bool ShowAnchors { get; init; }

    /// <summary>Starts at the Lab's winching station with the winch panel open (benchmarks, dev).</summary>
    public bool StartAtWinches { get; init; }

    /// <summary>Starts at the Lab's supply depot, half loaded, with the cargo panel open (benchmarks, dev).</summary>
    public bool StartAtCargo { get; init; }

    /// <summary>Id of the vehicle to start in, instead of the usual one (benchmarks, dev).</summary>
    public string? StartVehicle { get; init; }

    /// <summary>Id of a trailer to start with, attached to that vehicle or to the first that can tow it (benchmarks, dev).</summary>
    public string? StartWithTrailer { get; init; }

    /// <summary>Id of a vehicle to start with behind that one, on a tow bar (benchmarks, dev).</summary>
    public string? StartWithTowBar { get; init; }

    /// <summary>Ids of vehicles strapped on that trailer, from its front (benchmarks, dev).</summary>
    public string[] StartLoaded { get; init; } = [];

    /// <summary>Starts with the ramps of that trailer coming down (benchmarks, dev).</summary>
    public bool StartWithRamps { get; init; }

    /// <summary>Starts with the bed of the vehicle raised (benchmarks, dev).</summary>
    public bool StartTipped { get; init; }

    /// <summary>An articulated vehicle starts folded to the right (benchmarks, dev).</summary>
    public bool StartFolded { get; init; }

    /// <summary>The tracks of the vehicle's bogies are being laid (benchmarks, dev).</summary>
    public bool StartOnTracks { get; init; }

    /// <summary>Starts on foot in the interior of that vehicle, its doors open and everything on (benchmarks, dev).</summary>
    public bool StartInside { get; init; }

    /// <summary>Starts on foot, beside the vehicle unless inside it, with that in hand (benchmarks, dev).</summary>
    public HeldItem StartHolding { get; init; }

    /// <summary>Starts with the fly camera (benchmarks, dev).</summary>
    public bool StartFlying { get; init; }

    /// <summary>Starts with the ignition on (benchmarks, dev).</summary>
    public bool StartEngine { get; init; }

    public TerrainViewMode View { get; init; }

    public bool Contours { get; init; }
}

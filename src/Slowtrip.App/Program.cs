using Slowtrip.App;
using Slowtrip.App.Localization;
using Slowtrip.App.Platform;

using Slowtrip.Sim.Terrain;

// Usage: slowtrip [--play] [--map lab|world] [--benchmark <seconds>] [--seed <n>] [--chunks] [--colliders] [--quick-menu] [--winch] [--cargo] [--vehicle <id>] [--trailer <id>] [--tow-bar <id>] [--load <id>[,<id>...]] [--ramps] [--tipped] [--folded] [--tracks] [--hold flashlight|towbar] [--fly] [--engine] [--anchors]
//   --play:      starts in game, skipping the start menu (implied by --benchmark; Debug: see DevSettings).
//   --map:       map a game starts on: lab (flat grey grid, default) or world (procedural relief).
//   --benchmark: runs uncapped (no VSync) for N seconds, then prints frame statistics.
//                Uses the default seed unless --seed is given, so runs stay comparable.
//   --seed:      terrain seed. Without it (and outside benchmarks), a random seed per launch.
//   --chunks:    starts with chunk borders visible (same as F3).
//   --colliders: starts with collision shapes visible (same as F7).
//   --quick-menu: keeps the quick menu open, as if X were held (to measure or tune it).
//   --winch:     starts at the Lab's winching station with the winch panel open.
//   --cargo:     starts at the Lab's supply depot, half loaded, with the cargo panel open.
//   --vehicle:   starts in that vehicle (file name in Assets/Vehicles).
//   --trailer:   starts with that trailer attached (file name in Assets/Trailers).
//   --tow-bar:   starts with that vehicle behind on a tow bar (file name in Assets/Vehicles).
//   --load:      with those vehicles strapped on that trailer, when it carries vehicles.
//   --ramps:     with the ramps of that trailer coming down.
//   --tipped:    starts with the bed of the vehicle raised.
//   --folded:    starts with an articulated vehicle folded to the right.
//   --tracks:    starts with the tracks of the vehicle's bogies being laid.
//   --hold:      starts on foot with that in hand.
//   --fly:       starts with the fly camera.
//   --engine:    starts with the ignition on: starter, then the engine idling and its smoke.
//   --anchors:   starts with the winch anchors' verdicts visible (same as F8).
//   --view:      starts in a terrain view: normal, biomes, altitude or slope (same as F4).
//   --contours:  starts with contour lines (same as F5).
//   --info:      prints the version and the startup language, then exits without opening a window.
if (args.Contains("--info"))
{
    UiText.Load();
    Console.WriteLine($"slowtrip {typeof(Game).Assembly.GetName().Version}, language: {UiText.Language}");
    return 0;
}

var benchmarkSeconds = 0.0;
float? filmMoment = null;
ulong? seedArg = null;
string? startVehicle = null;
string? startTrailer = null;
string? startTowBar = null;
string[] startLoaded = [];
var startHolding = Slowtrip.Render.Props.HeldItem.None;
var map = MapKind.Lab;
var view = Slowtrip.Render.Terrain.TerrainViewMode.Normal;
for (var i = 0; i < args.Length - 1; i++)
{
    if (args[i] == "--benchmark")
    {
        benchmarkSeconds = double.Parse(args[i + 1], System.Globalization.CultureInfo.InvariantCulture);
    }
    else if (args[i] == "--view")
    {
        view = Enum.Parse<Slowtrip.Render.Terrain.TerrainViewMode>(args[i + 1], ignoreCase: true);
    }
    else if (args[i] == "--map")
    {
        map = Enum.Parse<MapKind>(args[i + 1], ignoreCase: true);
    }
    else if (args[i] == "--vehicle")
    {
        startVehicle = args[i + 1];
    }
    else if (args[i] == "--trailer")
    {
        startTrailer = args[i + 1];
    }
    else if (args[i] == "--tow-bar")
    {
        startTowBar = args[i + 1];
    }
    else if (args[i] == "--load")
    {
        startLoaded = args[i + 1].Split(',');
    }
    else if (args[i] == "--hold")
    {
        startHolding = Enum.Parse<Slowtrip.Render.Props.HeldItem>(args[i + 1], ignoreCase: true);
    }
    else if (args[i] == "--film")
    {
        filmMoment = float.Parse(args[i + 1], System.Globalization.CultureInfo.InvariantCulture);
    }
    else if (args[i] == "--seed")
    {
        seedArg = ulong.Parse(args[i + 1], System.Globalization.CultureInfo.InvariantCulture);
    }
}

var seed = seedArg ?? (benchmarkSeconds > 0 ? TerrainSettings.World.Seed : (ulong)Random.Shared.NextInt64());

#if DEBUG
const bool gpuDebug = true;
const bool devSkipStartMenu = DevSettings.SkipStartMenu;
#else
const bool gpuDebug = false;
const bool devSkipStartMenu = false; // DevSettings apply to Debug builds only.
#endif

var options = new GameOptions(map, seed)
{
    SkipStartMenu = devSkipStartMenu || benchmarkSeconds > 0 || args.Contains("--play"),
    ShowChunks = args.Contains("--chunks"),
    ShowColliders = args.Contains("--colliders"),
    ShowBlueprints = args.Contains("--blueprints") || filmMoment != null,
    FilmMoment = filmMoment,
    ShowQuickMenu = args.Contains("--quick-menu"),
    ShowAnchors = args.Contains("--anchors"),
    StartAtWinches = args.Contains("--winch"),
    StartAtCargo = args.Contains("--cargo"),
    StartVehicle = startVehicle,
    StartWithTrailer = startTrailer,
    StartWithTowBar = startTowBar,
    StartLoaded = startLoaded,
    StartWithRamps = args.Contains("--ramps"),
    StartTipped = args.Contains("--tipped"),
    StartFolded = args.Contains("--folded"),
    StartOnTracks = args.Contains("--tracks"),
    StartInside = args.Contains("--inside"),
    StartHolding = startHolding,
    StartFlying = args.Contains("--fly"),
    StartEngine = args.Contains("--engine"),
    View = view,
    Contours = args.Contains("--contours"),
};

try
{
    using var game = new Game(gpuDebug, options);
    if (benchmarkSeconds > 0)
    {
        game.SetVSync(false);
    }

    game.Run(benchmarkSeconds);

    if (benchmarkSeconds > 0)
    {
        Console.WriteLine($"slowtrip benchmark ({benchmarkSeconds:F0} s, seed {seed}): {game.Summary()}");
    }
    return 0;
}
catch (Exception exception)
{
    FatalError.Show(exception);
    return 1;
}

using Slowtrip.App;

using Slowtrip.Sim.Terrain;

// Usage: slowtrip [--map lab|world] [--benchmark <seconds>] [--seed <n>] [--chunks] [--colliders]
//   --map:       map to start on: lab (flat grey grid, default) or world (procedural relief).
//   --benchmark: runs uncapped (no VSync) for N seconds, then prints frame statistics.
//                Uses the default seed unless --seed is given, so runs stay comparable.
//   --seed:      terrain seed. Without it (and outside benchmarks), a random seed per launch.
//   --chunks:    starts with chunk borders visible (same as F3).
//   --colliders: starts with collision shapes visible (same as F7).
//   --view:      starts in a terrain view: normal, biomes, altitude or slope (same as F4).
//   --contours:  starts with contour lines (same as F5).
var benchmarkSeconds = 0.0;
ulong? seedArg = null;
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
    else if (args[i] == "--seed")
    {
        seedArg = ulong.Parse(args[i + 1], System.Globalization.CultureInfo.InvariantCulture);
    }
}

var seed = seedArg ?? (benchmarkSeconds > 0 ? TerrainSettings.World.Seed : (ulong)Random.Shared.NextInt64());

var showChunks = args.Contains("--chunks");

#if DEBUG
const bool gpuDebug = true;
#else
const bool gpuDebug = false;
#endif

using var game = new Game(gpuDebug, map, seed);
if (benchmarkSeconds > 0)
{
    game.SetVSync(false);
}

game.ShowChunkBorders(showChunks);
game.ShowColliders(args.Contains("--colliders"));
game.SetView(view, args.Contains("--contours"));
game.Run(benchmarkSeconds);

if (benchmarkSeconds > 0)
{
    Console.WriteLine($"slowtrip benchmark ({benchmarkSeconds:F0} s, seed {seed}): {game.Summary()}");
}

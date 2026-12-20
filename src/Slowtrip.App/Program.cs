using Slowtrip.App;

// Usage: slowtrip [--benchmark <seconds>] [--chunks]
//   --benchmark: runs uncapped (no VSync) for N seconds, then prints frame statistics.
//   --chunks:    starts with chunk borders visible (same as F3).
var benchmarkSeconds = 0.0;
for (var i = 0; i < args.Length - 1; i++)
{
    if (args[i] == "--benchmark")
    {
        benchmarkSeconds = double.Parse(args[i + 1], System.Globalization.CultureInfo.InvariantCulture);
    }
}

var showChunks = args.Contains("--chunks");

#if DEBUG
const bool gpuDebug = true;
#else
const bool gpuDebug = false;
#endif

using var game = new Game(gpuDebug);
if (benchmarkSeconds > 0)
{
    game.SetVSync(false);
}

game.ShowChunkBorders(showChunks);
game.Run(benchmarkSeconds);

if (benchmarkSeconds > 0)
{
    Console.WriteLine($"slowtrip benchmark ({benchmarkSeconds:F0} s): {game.Summary()}");
}

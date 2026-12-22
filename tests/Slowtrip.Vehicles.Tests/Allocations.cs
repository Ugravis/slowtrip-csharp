using Xunit;

namespace Slowtrip.Vehicles.Tests;

/// <summary>Checks that simulation code allocates nothing once warmed up.</summary>
internal static class Allocations
{
    private const int Attempts = 5;

    /// <summary>
    /// Runs <paramref name="action"/> until one run allocates nothing on this thread; fails when every run allocates.
    /// One run is not enough: JoltPhysicsSharp guards its handles with one process-wide ReaderWriterLockSlim,
    /// which allocates a wait event (56 bytes) the first time threads compete for it, at any moment
    /// when tests run in parallel. A recurring allocation shows in every run.
    /// </summary>
    public static void AssertNone(Action action)
    {
        var allocated = new long[Attempts];
        for (var i = 0; i < Attempts; i++)
        {
            var before = GC.GetAllocatedBytesForCurrentThread();
            action();
            allocated[i] = GC.GetAllocatedBytesForCurrentThread() - before;
            if (allocated[i] == 0)
            {
                return;
            }
        }

        Assert.Fail($"Every run allocates: {string.Join(", ", allocated)} bytes.");
    }
}

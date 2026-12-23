using System.Numerics;
using Slowtrip.Sim.Anchors;
using Slowtrip.Vehicles.Simulation;
using Slowtrip.Vehicles.Winching;
using Xunit;

namespace Slowtrip.Vehicles.Tests;

public sealed class AnchorSelectorTests : IDisposable
{
    private readonly TestWorld _world = new();
    private readonly AnchorSelector _selector = new();
    private readonly Vehicle _pickup; // At the origin, facing -Z: its winch reaches 30 m.

    public AnchorSelectorTests() => _pickup = _world.Spawn(TestWorld.Load("pickup_hd_coil_leaf"));

    public void Dispose() => _world.Dispose();

    private AnchorVerdict[] Verdicts(params AnchorPoint[] anchors)
    {
        _selector.Update(_pickup.Winches[0], [_pickup], anchors);
        return Array.ConvertAll(anchors, a =>
        {
            foreach (var c in _selector.Candidates)
            {
                if (c.Target == WinchTarget.Fixed(a))
                {
                    return c.Verdict;
                }
            }

            return AnchorVerdict.TooFar;
        });
    }

    private static AnchorPoint At(AnchorKind kind, float x, float ahead) => new(kind, new Vector3(x, 0.7f, -3.5f - ahead), 0.3f);

    [Fact]
    public void Fixed_OnlyTheReachDependsOnTheWinch()
    {
        Assert.Equal(
            [AnchorVerdict.Offered, AnchorVerdict.TooFar, AnchorVerdict.Offered, AnchorVerdict.Offered, AnchorVerdict.Crowded],
            Verdicts(At(AnchorKind.Tree, 0f, 10f), At(AnchorKind.Tree, 0f, 33f), At(AnchorKind.Tree, 0f, 0.8f), At(AnchorKind.Tree, 0f, -15f),
                At(AnchorKind.Tree, 0f, 11f) with { Offered = false }));
    }

    [Fact]
    public void Vehicles_EveryPointButItsOwn()
    {
        var other = _world.Spawn(TestWorld.Load("suv_compact"));
        other.Teleport(new Vector3(0f, 0.05f, -20f), Quaternion.Identity);
        _selector.Update(_pickup.Winches[0], [_pickup, other], []);
        Assert.Equal(8, _selector.Candidates.Length);
        foreach (var c in _selector.Candidates)
        {
            Assert.Equal(c.Target.Vehicle == _pickup ? AnchorVerdict.OwnVehicle : AnchorVerdict.Offered, c.Verdict);
        }
    }
}

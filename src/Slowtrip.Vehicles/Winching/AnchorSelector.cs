using System.Numerics;
using Slowtrip.Sim.Anchors;
using Slowtrip.Vehicles.Simulation;

namespace Slowtrip.Vehicles.Winching;

/// <summary>Whether an anchor is offered to a winch, or why not.</summary>
public enum AnchorVerdict : byte
{
    Offered,

    /// <summary>Farther than the cable reaches.</summary>
    TooFar,

    /// <summary>On the winch's own vehicle, or the one attached to it.</summary>
    OwnVehicle,

    /// <summary>Left out when the map was built: next to a better one.</summary>
    Crowded,
}

/// <summary>An anchor near a winch, and the verdict on it.</summary>
public readonly record struct AnchorCandidate(WinchTarget Target, Vector3 Position, AnchorVerdict Verdict);

/// <summary>
/// Lists the anchors a winch can reach: other vehicles' tow points, and the map's anchors, chosen beforehand
/// (<see cref="AnchorField"/>). Only the reach depends on where the winch is. Allocation-free once built.
/// </summary>
public sealed class AnchorSelector
{
    /// <summary>Rejected anchors are listed up to this many times the cable's length.</summary>
    public const float ListedReach = 1.25f;

    private readonly AnchorCandidate[] _candidates;
    private int _count;

    /// <param name="capacity">Anchors listed at most; those past it are ignored.</param>
    public AnchorSelector(int capacity = 1024) => _candidates = new AnchorCandidate[capacity];

    /// <summary>Anchors around the winch at the last <see cref="Update"/>, whatever the verdict.</summary>
    public ReadOnlySpan<AnchorCandidate> Candidates => _candidates.AsSpan(0, _count);

    public void Update(Winch winch, ReadOnlySpan<Vehicle> vehicles, ReadOnlySpan<AnchorPoint> anchors)
    {
        _count = 0;
        var from = winch.Position();
        var reach = winch.Definition.CableLength;
        foreach (var vehicle in vehicles)
        {
            if (vehicle.StrappedTo != null)
            {
                continue; // Nothing pulls it from there.
            }

            for (var i = 0; i < vehicle.Definition.TowPoints.Length; i++)
            {
                Add(WinchTarget.On(vehicle, i), from, reach, vehicle == winch.Vehicle || vehicle == winch.Vehicle.Trailer || vehicle == winch.Vehicle.TowedBy ? AnchorVerdict.OwnVehicle : AnchorVerdict.Offered);
            }
        }

        foreach (ref readonly var anchor in anchors)
        {
            Add(WinchTarget.Fixed(anchor), from, reach, anchor.Offered ? AnchorVerdict.Offered : AnchorVerdict.Crowded);
        }
    }

    private void Add(in WinchTarget target, Vector3 from, float reach, AnchorVerdict verdict)
    {
        var position = target.Position();
        var squared = Vector3.DistanceSquared(from, position);
        if (squared > reach * reach * ListedReach * ListedReach || _count == _candidates.Length)
        {
            return;
        }

        if (verdict == AnchorVerdict.Offered && squared > reach * reach)
        {
            verdict = AnchorVerdict.TooFar;
        }

        _candidates[_count++] = new AnchorCandidate(target, position, verdict);
    }
}

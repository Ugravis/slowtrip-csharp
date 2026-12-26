using System.Numerics;
using Slowtrip.Vehicles.Definitions;
using Slowtrip.Vehicles.Simulation;
using Slowtrip.Vehicles.Winching;

namespace Slowtrip.Vehicles.Towing;

/// <summary>
/// Lists the ends of vehicles a tow bar can pull now, each with the tow point the bar would go to: the nearest one it fits.
/// Allocation-free once built.
/// </summary>
public sealed class TowBarSelector(int capacity = 32)
{
    private readonly AnchorCandidate[] _points = new AnchorCandidate[capacity];
    private readonly TowBarFit[] _fits = new TowBarFit[capacity];
    private int _count;

    /// <summary>Where the base of each bar would go, on the vehicle pulled, as of the last <see cref="Update(Vehicle, ReadOnlySpan{Vehicle})"/>; all offered.</summary>
    public ReadOnlySpan<AnchorCandidate> Points => _points.AsSpan(0, _count);

    /// <summary>The bar for each of <see cref="Points"/>.</summary>
    public ReadOnlySpan<TowBarFit> Fits => _fits.AsSpan(0, _count);

    /// <summary>What the vehicle a driver is in can pull.</summary>
    public void Update(Vehicle tow, ReadOnlySpan<Vehicle> vehicles)
    {
        _count = 0;
        foreach (var towed in vehicles)
        {
            AddEnds(towed, new ReadOnlySpan<Vehicle>(in tow), Vector3.Zero, float.PositiveInfinity);
        }
    }

    /// <summary>What any vehicle can pull by an end within <paramref name="range"/> metres of someone on foot.</summary>
    public void Update(Vector3 walker, float range, ReadOnlySpan<Vehicle> vehicles)
    {
        _count = 0;
        foreach (var towed in vehicles)
        {
            AddEnds(towed, vehicles, walker, range);
        }
    }

    private void AddEnds(Vehicle towed, ReadOnlySpan<Vehicle> tows, Vector3 near, float range)
    {
        for (var end = VehicleSide.Front; end <= VehicleSide.Rear && _count < _points.Length; end++)
        {
            var position = TowBarFit.Base(towed, end);
            if (Vector3.DistanceSquared(position, near) > range * range)
            {
                continue;
            }

            var best = default(TowBarFit);
            foreach (var tow in tows)
            {
                for (var i = 0; i < tow.Definition.TowPoints.Length; i++)
                {
                    if (TowBarFit.TryFit(tow, i, towed, end, out var fit) && (best.Tow == null || fit.Length < best.Length))
                    {
                        best = fit;
                    }
                }
            }

            if (best.Tow != null)
            {
                _points[_count] = new AnchorCandidate(default, position, AnchorVerdict.Offered);
                _fits[_count++] = best;
            }
        }
    }
}

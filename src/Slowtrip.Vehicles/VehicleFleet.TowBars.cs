using System.Numerics;
using Slowtrip.Vehicles.Simulation;
using Slowtrip.Vehicles.Towing;

namespace Slowtrip.Vehicles;

/// <summary>The tow bars between vehicles: one at most on each. Only fitting one allocates.</summary>
public sealed partial class VehicleFleet
{
    /// <summary>Bars in use at once, at most.</summary>
    public const int MaxTowBars = 4;

    private readonly TowBar[] _towBars = new TowBar[MaxTowBars];
    private int _towBarCount;

    /// <summary>In the order they were fitted.</summary>
    public ReadOnlySpan<TowBar> TowBars => _towBars.AsSpan(0, _towBarCount);

    /// <summary>Fits a bar where <paramref name="fit"/> says, to the vehicles as they are now. False when it does not fit any more, or all are in use.</summary>
    public bool AttachTowBar(in TowBarFit fit)
    {
        if (_towBarCount == MaxTowBars || !TowBarFit.TryFit(fit.Tow, fit.TowPoint, fit.Towed, fit.End, out var now))
        {
            return false;
        }

        var bar = new TowBar(_world, now);
        _towBars[_towBarCount++] = bar;
        bar.Tow.TowBar = bar.Towed.TowBar = bar;
        return true;
    }

    /// <summary>Takes away the bar of a vehicle, whichever end it is at. The one pulled stays there, braked, unless someone drives it. False when it has none.</summary>
    public bool DetachTowBar(Vehicle vehicle)
    {
        if (vehicle.TowBar is not { } bar)
        {
            return false;
        }

        bar.Release(_world);
        bar.Tow.TowBar = bar.Towed.TowBar = null;
        var index = Array.IndexOf(_towBars, bar);
        Array.Copy(_towBars, index + 1, _towBars, index, --_towBarCount - index);
        _towBars[_towBarCount] = null!;
        if (!Driving || bar.Towed != Active)
        {
            bar.Towed.HandbrakeEngaged = true;
        }

        return true;
    }

    /// <summary>The bar whose tip is nearest to someone standing there, within <paramref name="range"/> metres; null when there is none.</summary>
    public TowBar? FindTowBar(Vector3 point, float range)
    {
        TowBar? best = null;
        var nearest = range * range;
        foreach (var bar in TowBars)
        {
            var distance = Vector3.DistanceSquared(bar.Fit.Tip(), point);
            if (distance < nearest)
            {
                nearest = distance;
                best = bar;
            }
        }

        return best;
    }
}

using Slowtrip.Physics;
using Slowtrip.Vehicles.Simulation;

namespace Slowtrip.Vehicles.Towing;

/// <summary>Whether what stands on a trailer's floor can be strapped, or why not.</summary>
public enum StrapVerdict : byte
{
    Ready,

    /// <summary>Nothing stands there that is not strapped yet.</summary>
    Nothing,

    /// <summary>The trailer, or what is on it, moves.</summary>
    Moving,

    /// <summary>Some wheel of it, or of what it tows, is on a ramp or on the ground.</summary>
    NotWhole,
}

/// <summary>What people do with a trailer that carries vehicles: work its ramps, strap and unstrap its loads. Checking allocates nothing.</summary>
public static class DeckLoader
{
    private const float StoppedSpeed = 0.3f; // m/s of the trailer.
    private const float StillSpeed = 0.15f; // m/s of a load over the floor.

    /// <summary>The ramps can move, even as the trailer drives: no wheel is on them.</summary>
    public static bool CanMoveRamps(Vehicle trailer, ReadOnlySpan<Vehicle> vehicles)
    {
        if (!trailer.HasDeck || trailer.StrappedTo != null)
        {
            return false;
        }

        foreach (var vehicle in vehicles)
        {
            if (vehicle != trailer && vehicle.StrappedTo == null && vehicle.IsOnRampOf(trailer))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Puts the ramps down, or away; on their way, sends them back. False when they cannot move.</summary>
    public static bool ToggleRamps(Vehicle trailer, ReadOnlySpan<Vehicle> vehicles)
    {
        if (!CanMoveRamps(trailer, vehicles))
        {
            return false;
        }

        trailer.MoveRamps(trailer.Ramps is RampState.Stowed or RampState.Stowing);
        return true;
    }

    /// <summary>The ramps up to the neck can move: it has some, and nothing is where they lie or fold.</summary>
    public static bool CanMoveNeckRamps(Vehicle trailer, ReadOnlySpan<Vehicle> vehicles)
    {
        if (!trailer.HasNeckRamps || trailer.StrappedTo != null)
        {
            return false;
        }

        foreach (var vehicle in vehicles)
        {
            if (vehicle != trailer && (vehicle.StrappedTo == trailer || vehicle.RidesOn == trailer.Body) && trailer.IsOverNeckRamps(vehicle))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Folds them on the neck, or puts them back. False when they cannot move.</summary>
    public static bool ToggleNeckRamps(Vehicle trailer, ReadOnlySpan<Vehicle> vehicles)
    {
        if (!CanMoveNeckRamps(trailer, vehicles))
        {
            return false;
        }

        trailer.MoveNeckRamps();
        return true;
    }

    /// <summary>Whether everything loose on the floor can be strapped now.</summary>
    public static StrapVerdict CanStrap(Vehicle trailer, ReadOnlySpan<Vehicle> vehicles)
    {
        var any = false;
        var still = Stands(trailer);
        foreach (var vehicle in vehicles)
        {
            if (!IsLooseOn(vehicle, trailer))
            {
                continue;
            }

            any = true;
            if (!vehicle.IsWholeOn(trailer) || ((vehicle.Trailer ?? vehicle.TowedBy) is { } other && !other.IsWholeOn(trailer)))
            {
                return StrapVerdict.NotWhole;
            }

            still &= (vehicle.Body.LinearVelocity - trailer.Body.PointVelocity(vehicle.Body.CenterOfMass)).LengthSquared() < StillSpeed * StillSpeed;
        }

        return !any ? StrapVerdict.Nothing
            : !still ? StrapVerdict.Moving
            : StrapVerdict.Ready;
    }

    /// <summary>Straps everything loose on the floor. Allocates.</summary>
    public static StrapVerdict Strap(Vehicle trailer, ReadOnlySpan<Vehicle> vehicles)
    {
        var verdict = CanStrap(trailer, vehicles);
        if (verdict != StrapVerdict.Ready)
        {
            return verdict;
        }

        foreach (var vehicle in vehicles)
        {
            if (IsLooseOn(vehicle, trailer))
            {
                trailer.StrapOn(vehicle);
            }
        }

        trailer.FinishLoads();
        return verdict;
    }

    /// <summary>The loads can be let go: the trailer stands.</summary>
    public static bool CanUnstrap(Vehicle trailer) => trailer.Loads.Count > 0 && trailer.StrappedTo == null && Stands(trailer);

    /// <summary>Lets every load go, where it is. Whether it should is up to the caller. Allocates.</summary>
    public static void UnstrapAll(Vehicle trailer)
    {
        if (trailer.Loads.Count == 0)
        {
            return;
        }

        while (trailer.Loads.Count > 0)
        {
            trailer.UnstrapFrom(trailer.Loads[^1]);
        }

        trailer.FinishLoads();
    }

    /// <summary>Lets one load go, with what it tows or is towed by.</summary>
    public static void Unstrap(Vehicle load)
    {
        if (load.StrappedTo is not { } trailer)
        {
            return;
        }

        trailer.UnstrapFrom(load);
        if ((load.Trailer ?? load.TowedBy) is { } other && other.StrappedTo == trailer)
        {
            trailer.UnstrapFrom(other);
        }

        trailer.FinishLoads();
    }

    private static bool IsLooseOn(Vehicle vehicle, Vehicle trailer) => vehicle != trailer && vehicle.StrappedTo == null && vehicle.RidesOn == trailer.Body;

    private static bool Stands(Vehicle trailer) => trailer.Body.LinearVelocity.LengthSquared() < StoppedSpeed * StoppedSpeed && !trailer.Dropping;
}

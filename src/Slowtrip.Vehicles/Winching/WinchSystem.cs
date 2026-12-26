using System.Numerics;
using Slowtrip.Physics;
using Slowtrip.Vehicles.Definitions;
using Slowtrip.Vehicles.Simulation;

namespace Slowtrip.Vehicles.Winching;

/// <summary>
/// Steps every hooked cable of a fleet, before the vehicles' own forces, and tells each vehicle what the cables
/// mean for it (<see cref="TowAssist"/>, brakes released). Costs a few comparisons while no cable is hooked. Allocation-free.
/// </summary>
internal static class WinchSystem
{
    /// <param name="driven">Vehicle with a driver: it steers and brakes by itself. Null when none has.</param>
    public static void Step(PhysicsWorld world, ReadOnlySpan<Vehicle> vehicles, Vehicle? driven, float dt)
    {
        var any = false;
        foreach (var vehicle in vehicles)
        {
            foreach (var winch in vehicle.Winches)
            {
                if (winch.Attached)
                {
                    winch.Step(world, dt);
                    any = true;
                }
            }
        }

        foreach (var vehicle in vehicles)
        {
            vehicle.CablePulling = any && IsPulledOn(vehicles, vehicle);
            vehicle.WinchPulling = any && PullsItself(vehicles, vehicle);
            vehicle.WinchAnchoring = any && vehicle == driven && !vehicle.WinchPulling && ReelsIn(vehicles, vehicle);
            var towed = vehicle.Assist.Active;
            vehicle.Assist = vehicle.TowBar is { } bar && bar.Towed == vehicle ? (vehicle != driven ? bar.Assist() : default)
                : any && vehicle != driven && vehicle.TowedBy == null && TryGetTowing(vehicles, vehicle, out var towing) ? AssistFor(vehicle, towing, dt) : default;
            if (towed && !vehicle.Assist.Active && vehicle != driven && vehicle.TowedBy == null)
            {
                vehicle.HandbrakeEngaged = true; // Unhooked with nobody at the wheel: it stays there.
            }
        }
    }

    /// <summary>Unhooks the vehicle's own cables, and those of others hooked to it.</summary>
    public static void Release(ReadOnlySpan<Vehicle> vehicles, Vehicle vehicle)
    {
        foreach (var other in vehicles)
        {
            foreach (var winch in other.Winches)
            {
                if (other == vehicle || winch.Target.Vehicle == vehicle)
                {
                    winch.Detach();
                }
            }
        }
    }

    /// <summary>The cable is hooked to it, or to its trailer: they move and brake as one.</summary>
    private static bool IsHookedTo(Winch winch, Vehicle vehicle) =>
        winch.Target.Vehicle is { } hooked && (hooked == vehicle || hooked.TowedBy == vehicle);

    /// <summary>One of its winches, or of the trailer it tows, which it works like its own.</summary>
    private static bool IsOn(Vehicle fitted, Vehicle vehicle) => fitted == vehicle || fitted.TowedBy == vehicle;

    private static bool IsPulledOn(ReadOnlySpan<Vehicle> vehicles, Vehicle vehicle)
    {
        foreach (var other in vehicles)
        {
            foreach (var winch in other.Winches)
            {
                if (winch.Tension > 0f && (IsOn(other, vehicle) || IsHookedTo(winch, vehicle)))
                {
                    return true;
                }
            }
        }

        return false;
    }

    /// <summary>A winch is pulling it towards something that holds, its own or that of a braked vehicle: braking would fight it.</summary>
    private static bool PullsItself(ReadOnlySpan<Vehicle> vehicles, Vehicle vehicle)
    {
        foreach (var other in vehicles)
        {
            foreach (var winch in other.Winches)
            {
                if (winch.Tension > 0f && (IsOn(other, vehicle)
                    ? winch.Target.Vehicle is not { HandbrakeEngaged: false }
                    : IsHookedTo(winch, vehicle) && other.HandbrakeEngaged && winch.Command == WinchCommand.ReelIn))
                {
                    return true;
                }
            }
        }

        return false;
    }

    /// <summary>A cable between it and another vehicle is coming in, whichever of the two has the winch.</summary>
    private static bool ReelsIn(ReadOnlySpan<Vehicle> vehicles, Vehicle vehicle)
    {
        foreach (var other in vehicles)
        {
            foreach (var winch in other.Winches)
            {
                if ((IsOn(other, vehicle) || IsHookedTo(winch, vehicle)) && winch.Command == WinchCommand.ReelIn && winch.Tension > 0f)
                {
                    return true;
                }
            }
        }

        return false;
    }

    /// <summary>The cable between it and another vehicle that pulls the most, whichever of the two has the winch; any one when all are loose.</summary>
    private static bool TryGetTowing(ReadOnlySpan<Vehicle> vehicles, Vehicle towed, out Winch towing)
    {
        Winch? best = null;
        foreach (var vehicle in vehicles)
        {
            foreach (var winch in vehicle.Winches)
            {
                if ((IsHookedTo(winch, towed) || (vehicle == towed && winch.Target.Vehicle != null)) && (best == null || winch.Tension > best.Tension))
                {
                    best = winch;
                }
            }
        }

        towing = best!;
        return best != null;
    }

    private static TowAssist AssistFor(Vehicle towed, Winch towing, float dt)
    {
        var own = towing.Vehicle == towed;
        var hooked = own ? towed : towing.Target.Vehicle!; // It, or its trailer.
        var cable = Vector3.Transform(own ? towing.Path.FromDirection : towing.Path.ToDirection, Quaternion.Conjugate(hooked.Body.Rotation));
        var assist = TowAssist.Compute(own ? towing.Definition.Side : towing.Target.Side, cable, towing.Slack, towing.Path.Length, towing.Closing, hooked.FullBraking, hooked.ForwardSpeed, towed.Assist, dt);
        if (hooked == towed)
        {
            return assist;
        }

        if (towing.Target.Side != VehicleSide.Rear)
        {
            return assist with { Steer = 0f };
        }

        // As it stands while the cable is loose and nothing rolls: the wheels do not turn on the spot.
        var heading = Vector3.Transform(Vector3.Transform(-Vector3.UnitZ, towed.Body.Rotation), Quaternion.Conjugate(hooked.Body.Rotation));
        return towing.Slack > 0f && MathF.Abs(hooked.ForwardSpeed) < TowAssist.SteerFromSpeed
            ? assist with { Steer = towed.Assist.Steer }
            : assist with { Steer = TowAssist.SteerReversing(cable, heading, hooked.Definition.Trailer!.CouplerForward) };
    }
}

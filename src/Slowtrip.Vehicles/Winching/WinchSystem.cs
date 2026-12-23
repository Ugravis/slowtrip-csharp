using System.Numerics;
using Slowtrip.Physics;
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
            vehicle.Assist = any && vehicle != driven && TryGetTowing(vehicles, vehicle, out var towing) ? AssistFor(vehicle, towing, dt) : default;
            if (towed && !vehicle.Assist.Active && vehicle != driven)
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

    private static bool IsPulledOn(ReadOnlySpan<Vehicle> vehicles, Vehicle vehicle)
    {
        foreach (var other in vehicles)
        {
            foreach (var winch in other.Winches)
            {
                if (winch.Tension > 0f && (other == vehicle || winch.Target.Vehicle == vehicle))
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
                if (winch.Tension > 0f && (other == vehicle
                    ? winch.Target.Vehicle is not { HandbrakeEngaged: false }
                    : winch.Target.Vehicle == vehicle && other.HandbrakeEngaged && winch.Command == WinchCommand.ReelIn))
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
                if ((other == vehicle || winch.Target.Vehicle == vehicle) && winch.Command == WinchCommand.ReelIn && winch.Tension > 0f)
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
                if ((winch.Target.Vehicle == towed || (vehicle == towed && winch.Target.Vehicle != null)) && (best == null || winch.Tension > best.Tension))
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
        var cable = Vector3.Transform(own ? towing.Path.FromDirection : towing.Path.ToDirection, Quaternion.Conjugate(towed.Body.Rotation));
        return TowAssist.Compute(own ? towing.Definition.Side : towing.Target.Side, cable, towing.Slack, towing.Path.Length, towing.Closing, towed.FullBraking, towed.ForwardSpeed, towed.Assist, dt);
    }
}

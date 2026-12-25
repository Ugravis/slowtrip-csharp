namespace Slowtrip.Vehicles.Simulation;

/// <summary>
/// What everything that swings or slides on a vehicle shares (ramps, doors): one position, its rate, a drive that is gentle at both
/// ends, and stops that throw it back. The position is an angle or a share of a course, as its owner likes. Pure arithmetic.
/// </summary>
public static class SwingMotion
{
    private const float Bounce = 0.3f; // Share of the closing speed a stop gives back.
    private const float DeadBounce = 0.25f; // Per second, under which it gives back nothing: it comes to rest.
    private const float Still = 1e-2f; // Per second.

    /// <summary>Held at a stop it has gone past: thrown back when it came fast, or taken along by a stop that moves.</summary>
    /// <param name="stopRate">Of the stop itself.</param>
    /// <param name="side">1 for a stop it is above, -1 for one it is below.</param>
    public static void Meet(ref float position, ref float rate, float stop, float stopRate, float side)
    {
        position = stop;
        var closing = (stopRate - rate) * side;
        if (closing > 0f)
        {
            rate = closing > DeadBounce ? stopRate + (side * Bounce * closing) : side * MathF.Max(stopRate * side, 0f);
        }

        rate = MathF.Abs(rate) < Still ? 0f : rate;
    }

    /// <summary>Goes to a position, gently at both ends. Returns whether it is there.</summary>
    /// <param name="fastest">Per second.</param>
    /// <param name="push">Per second squared.</param>
    /// <param name="near">Close enough to be there.</param>
    public static bool Drive(ref float position, ref float rate, float target, float fastest, float push, float near, float dt)
    {
        var left = target - position;
        var wanted = MathF.CopySign(MathF.Min(fastest, MathF.Sqrt(2f * push * MathF.Abs(left))), left);
        rate += Math.Clamp(wanted - rate, -2f * push * dt, 2f * push * dt);
        position += rate * dt;
        if (MathF.Abs(target - position) > near && (target - position) * left >= 0f) // Not there yet, or shaken off it.
        {
            return false;
        }

        position = target;
        rate = 0f;
        return true;
    }
}

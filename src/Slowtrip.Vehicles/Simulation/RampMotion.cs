namespace Slowtrip.Vehicles.Simulation;

/// <summary>What the ramps of a trailer are doing.</summary>
public enum RampState : byte
{
    Stowed,
    Deploying,

    /// <summary>Down, resting on the ground, or bouncing on it behind a trailer that moves.</summary>
    Deployed,
    Stowing,
}

/// <summary>
/// One loading ramp, a board hinged to the rear end of the floor: angles in radians above the floor's plane, positive with its far
/// end up. Down, it swings freely about its hinge and rests on the ground, which throws it up when it comes fast. Pure arithmetic.
/// </summary>
public struct RampMotion
{
    public const float Upright = MathF.PI * 0.5f;

    private const float Gravity = 9.81f;
    private const float Bounce = 0.3f; // Share of the closing speed it gives back.
    private const float DeadBounce = 0.25f; // rad/s under which it gives back nothing: it comes to rest.
    private const float MostGroundRate = 1.5f; // rad/s the ground throws it up at, at most.
    private const float MostJolt = 60f; // m/s² of its hinge, at most: a hard landing of the trailer.
    private const float Highest = 70f * (MathF.PI / 180f); // It never swings over onto the floor.
    private const float Damping = 0.6f; // 1/s, in the hinge.
    private const float Near = 0.004f; // rad from where it is turned to: there.
    private const float HeldFall = 0.35f; // Share of its weight that lets it down as it leaves its slot: the rest is held back.
    private const float FastestFall = 0.9f; // rad/s, then.

    /// <summary>Progress out of its slot, 0 stowed under the floor, 1 out: see <see cref="Slid"/>.</summary>
    public float Out;

    /// <summary>Its near end lies under the floor (0), or is hooked level with it (1).</summary>
    public float Hook;

    public float Angle;

    /// <summary>Of <see cref="Angle"/>, rad/s.</summary>
    public float Rate;

    /// <summary>The angle it lies on the ground at.</summary>
    public float Ground;

    /// <summary>Share of its length out of the slot: it starts and stops gently.</summary>
    public readonly float Slid => Ease(Out);

    /// <summary>Near end's way up to the floor, eased the same.</summary>
    public readonly float Hooked => Ease(Hook);

    /// <summary>It lies on the ground, still.</summary>
    public readonly bool Rests => Angle <= Ground + 1e-3f && Rate == 0f;

    /// <summary>Swings for a step.</summary>
    /// <param name="length">m</param>
    /// <param name="ground">Angle at which it meets the ground now.</param>
    /// <param name="jolt">Acceleration of the hinge along the floor's upward normal, m/s².</param>
    /// <param name="turn">Angular acceleration of the floor in the same sense as the ramp's angle, rad/s².</param>
    /// <param name="pressed">Something stands on it: it stays down.</param>
    public void Swing(float length, float ground, float jolt, float turn, bool pressed, float dt)
    {
        var groundRate = Math.Clamp((ground - Ground) / dt, -MostGroundRate, MostGroundRate);
        Ground = ground;
        if (pressed && Angle <= ground + (MostGroundRate * dt * 2f))
        {
            Angle = ground;
            Rate = 0f;
            return;
        }

        var pull = Gravity + Math.Clamp(jolt, -MostJolt, MostJolt);
        Rate += ((-1.5f * pull / length * MathF.Cos(Angle)) - turn - (Damping * Rate)) * dt; // A uniform board.
        Angle += Rate * dt;
        if (Angle <= ground)
        {
            Angle = ground;
            var closing = groundRate - Rate;
            if (closing > 0f)
            {
                Rate = closing > DeadBounce ? groundRate + (Bounce * closing) : MathF.Max(groundRate, 0f);
            }

            Rate = MathF.Abs(Rate) < 1e-2f ? 0f : Rate;
        }
        else if (Angle >= Highest)
        {
            Angle = Highest;
            Rate = MathF.Min(Rate, 0f);
        }
    }

    /// <summary>
    /// Tips over the lip of its slot under its own weight, held back, as far as the slot lets it, down to the ground. Returns whether it lies there.
    /// </summary>
    /// <param name="lowest">What the slot allows now, rad.</param>
    public bool Tip(float length, float ground, float lowest, float dt)
    {
        Ground = ground;
        var floor = MathF.Max(ground, lowest);
        Rate = MathF.Max(Rate - (HeldFall * 1.5f * Gravity / length * MathF.Cos(Angle) * dt), -FastestFall);
        Angle += Rate * dt;
        if (Angle <= floor)
        {
            Rate = MathF.Max((floor - Angle + (Rate * dt)) / dt, -FastestFall); // As fast as the slot opens...
            Angle = floor;
            Rate = floor == ground ? 0f : Rate; // ...and not at all on the ground.
        }

        return Angle == ground;
    }

    /// <summary>Turns to an angle, gently at both ends. Returns whether it is there.</summary>
    /// <param name="fastest">rad/s</param>
    /// <param name="push">rad/s²</param>
    public bool TurnTo(float angle, float fastest, float push, float dt)
    {
        var left = angle - Angle;
        var wanted = MathF.CopySign(MathF.Min(fastest, MathF.Sqrt(2f * push * MathF.Abs(left))), left);
        Rate += Math.Clamp(wanted - Rate, -2f * push * dt, 2f * push * dt);
        Angle += Rate * dt;
        if (MathF.Abs(angle - Angle) > Near && (angle - Angle) * left > 0f)
        {
            return false;
        }

        Angle = angle;
        Rate = 0f;
        return true;
    }

    /// <summary>Moves a progress to 0 or 1 at a steady rate. Returns whether it is there.</summary>
    public static bool MoveTo(ref float progress, float end, float step)
    {
        progress = progress < end ? MathF.Min(progress + step, end) : MathF.Max(progress - step, end);
        return progress == end;
    }

    private static float Ease(float x) => x * x * (3f - (2f * x));
}

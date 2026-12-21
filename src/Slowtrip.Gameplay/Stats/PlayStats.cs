namespace Slowtrip.Gameplay.Stats;

/// <summary>
/// Statistics of the current game, fed once per simulation step: nothing advances while the
/// simulation is frozen (pause, menus). Not persisted. A plain struct: no allocation.
/// </summary>
public struct PlayStats
{
    /// <summary>Simulated time played, in seconds.</summary>
    public double PlayTime { get; private set; }

    /// <summary>Time the driven vehicle's engine ran, in seconds.</summary>
    public double EngineTime { get; private set; }

    /// <summary>Distance travelled by the player, driving or on foot, in meters.</summary>
    public double Distance { get; private set; }

    /// <summary>Highest driving speed reached, in m/s. Walking never counts.</summary>
    public float MaxSpeed { get; private set; }

    /// <summary>One simulation step of <paramref name="dt"/> seconds.</summary>
    /// <param name="speed">Speed of the player, in m/s: the driven vehicle's, or the horizontal walking speed.</param>
    /// <param name="driving">True at the wheel: <paramref name="speed"/> then counts towards <see cref="MaxSpeed"/>.</param>
    /// <param name="engineRunning">True when the driven vehicle's engine runs.</param>
    public void Step(float dt, float speed, bool driving, bool engineRunning)
    {
        if (dt <= 0f)
        {
            return;
        }

        PlayTime += dt;
        if (speed > 0f)
        {
            Distance += speed * dt;
        }

        if (driving)
        {
            MaxSpeed = MathF.Max(MaxSpeed, speed);
            if (engineRunning)
            {
                EngineTime += dt;
            }
        }
    }

    /// <summary>Back to zero: a new game.</summary>
    public void Reset() => this = default;
}

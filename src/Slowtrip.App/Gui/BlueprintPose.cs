namespace Slowtrip.App.Gui;

/// <summary>Where the blueprints are on their way to what <see cref="BlueprintOptions"/> asks: shared by the vehicles on stage.</summary>
internal struct BlueprintPose
{
    public float Explode;
    public float Flow;

    /// <summary>How bright the lamps are, 0 to 1.</summary>
    public float Lights;

    /// <summary>What opens, comes down or rises: 0 stowed, 1 all the way.</summary>
    public float Unfold;

    /// <summary>Share of the room for the dimensions.</summary>
    public float Room;

    /// <summary>Share of the room for the names of the parts.</summary>
    public float LabelRoom;

    /// <summary>Turned by the wheels, rad.</summary>
    public float Angle;

    public float Time;

    private const float UnfoldSpeed = 0.5f; // Per second.
    private const float WheelSpeed = 1.6f; // rad/s, when shown running.

    /// <param name="rate">Of the easing, per second.</param>
    public void Update(in BlueprintOptions options, float dt, float rate)
    {
        var ease = 1f - MathF.Exp(-rate * dt);
        Time = (Time + dt) % 1000f;
        Explode += (options.Explode - Explode) * ease;
        Flow += ((options.Running ? 1f : 0f) - Flow) * ease;
        Lights += ((options.Lit ? 1f : 0f) - Lights) * ease;
        Unfold += Math.Clamp((options.Unfolded ? 1f : 0f) - Unfold, -UnfoldSpeed * dt, UnfoldSpeed * dt);
        Room += ((options.Dimensions ? 1f : 0f) - Room) * ease;
        LabelRoom += ((options.Labels ? 1f : 0f) - LabelRoom) * ease;
        Angle += WheelSpeed * Flow * dt;
    }
}

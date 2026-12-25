namespace Slowtrip.Vehicles.Display;

/// <summary>What stands open, up or down on a blueprint. The default: closed, and a trailer standing alone on its legs.</summary>
public record struct BlueprintMotion
{
    /// <summary>Legs of a trailer: 0 on the ground, 1 raised.</summary>
    public float LegsUp;

    /// <summary>Post of a gooseneck: 0 raised while it waits, 1 down on the ball.</summary>
    public float PostDown;

    /// <summary>A trailer's drawbar goes that much up for the hitch, m.</summary>
    public float DrawbarShift;

    /// <summary>A fifth wheel on a lift goes that much up, m.</summary>
    public float HitchLift;

    /// <summary>Outer doors: 0 closed, 1 open.</summary>
    public float Doors;

    /// <summary>Loading ramps: 0 stowed, 1 down on level ground.</summary>
    public float Ramps;
}

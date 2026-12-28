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

    /// <summary>A trailer is on its hitch: that one is where it has to be.</summary>
    public bool Hitched;

    /// <summary>A fifth wheel on a lift goes that much up, m.</summary>
    public float HitchLift;

    /// <summary>Outer doors: 0 closed, 1 open.</summary>
    public float Doors;

    /// <summary>Doors inside a room: 0 closed, 1 open.</summary>
    public float InnerDoors;

    /// <summary>Stands under the rear end of a floor: 0 raised, 1 on the ground.</summary>
    public float Stands;

    /// <summary>Ramps from the floor up to the neck: 0 down, 1 folded over on the neck.</summary>
    public float NeckRamps;

    /// <summary>Loading ramps: 0 stowed, 1 down on level ground.</summary>
    public float Ramps;

    /// <summary>A tipping bed: 0 lowered, 1 as high as it goes, its tailgate hanging open.</summary>
    public float Tip;

    /// <summary>An articulated vehicle: 0 straight, -1 folded all the way left, 1 right.</summary>
    public float Fold;
}

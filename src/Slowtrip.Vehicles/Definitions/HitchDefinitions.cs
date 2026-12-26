using System.Numerics;

namespace Slowtrip.Vehicles.Definitions;

/// <summary>What a vehicle tows with.</summary>
public enum HitchKind
{
    /// <summary>Tow ball behind the bumper: light trailers.</summary>
    Ball,

    /// <summary>Pintle hook: utility and heavy drawbar trailers.</summary>
    Hook,

    /// <summary>A hook whose lower jaw is a ball: takes both.</summary>
    Combined,

    /// <summary>
    /// Pintle hook low under the frame, well ahead of its rear end: the trailer follows close behind the body yet swings freely.
    /// Only a <see cref="CouplingKind.LowDrawbar"/> gets there.
    /// </summary>
    UnderslungHook,

    /// <summary>Ball on the floor of a pickup's bed, about over its rear axle. The bed then holds either goods or the trailer.</summary>
    Gooseneck,

    /// <summary>Fifth wheel of low tractors: large volume semi-trailers, their floor close to the ground.</summary>
    LowFifthWheel,

    /// <summary>Fifth wheel at the height of most road semi-trailers.</summary>
    StandardFifthWheel,

    /// <summary>Fifth wheel of tractors that leave the road: more room under the semi-trailer.</summary>
    HighFifthWheel,

    /// <summary>Fifth wheel on a lift: low and standard.</summary>
    LowStandardFifthWheel,

    /// <summary>Fifth wheel on a lift: standard and high.</summary>
    StandardHighFifthWheel,
}

/// <summary>What a trailer is towed by.</summary>
public enum CouplingKind
{
    Ball,
    Hook,

    /// <summary>The eye of a long drawbar, low enough to go under the tail of a truck: for any hook.</summary>
    LowDrawbar,

    /// <summary>A post under a raised front, that comes down on the ball in a pickup's bed.</summary>
    Gooseneck,
    LowKingpin,
    StandardKingpin,
    HighKingpin,
}

/// <summary>Which trailer goes on which hitch, and how far they turn about each other.</summary>
public static class Couplings
{
    /// <summary>Whether a hitch takes a trailer. Says nothing of the power to pull it.</summary>
    public static bool Accepts(this HitchKind hitch, CouplingKind coupling) => coupling switch
    {
        CouplingKind.Ball => hitch is HitchKind.Ball or HitchKind.Combined,
        CouplingKind.Hook => hitch is HitchKind.Hook or HitchKind.Combined,
        CouplingKind.LowDrawbar => hitch is HitchKind.Hook or HitchKind.Combined or HitchKind.UnderslungHook,
        CouplingKind.Gooseneck => hitch is HitchKind.Gooseneck,
        CouplingKind.LowKingpin => hitch is HitchKind.LowFifthWheel or HitchKind.LowStandardFifthWheel,
        CouplingKind.StandardKingpin => hitch is HitchKind.StandardFifthWheel or HitchKind.LowStandardFifthWheel or HitchKind.StandardHighFifthWheel,
        _ => hitch is HitchKind.HighFifthWheel or HitchKind.StandardHighFifthWheel,
    };

    public static bool IsFifthWheel(this HitchKind hitch) => hitch >= HitchKind.LowFifthWheel;

    /// <summary>It is pulled from ahead of its body. The others rest their front on what tows them.</summary>
    public static bool HasDrawbar(this CouplingKind coupling) => coupling <= CouplingKind.LowDrawbar;

    /// <summary>A fifth wheel on a lift, that takes two heights.</summary>
    public static bool IsLifted(this HitchKind hitch) => hitch is HitchKind.LowStandardFifthWheel or HitchKind.StandardHighFifthWheel;

    /// <summary>The coupling a lifted fifth wheel rises for.</summary>
    public static CouplingKind Raised(this HitchKind hitch) => hitch == HitchKind.LowStandardFifthWheel ? CouplingKind.StandardKingpin : CouplingKind.HighKingpin;

    /// <summary>
    /// Most the trailer turns each way, degrees: about the vertical, nose up or down, and to a side. A fifth wheel's
    /// plate rocks fore and aft but hardly sideways: tractor and trailer lean together. A low drawbar has the truck's tail
    /// just above it, and a tall trailer behind it: freer, a trailer folded by reversing tips over. A gooseneck's front has the sides of the bed just under it.
    /// </summary>
    public static (float Yaw, float Pitch, float Roll) Freedom(this CouplingKind coupling) => coupling switch
    {
        CouplingKind.Ball => (85f, 30f, 25f),
        CouplingKind.Hook => (85f, 35f, 60f),
        CouplingKind.LowDrawbar => (70f, 12f, 12f),
        CouplingKind.Gooseneck => (90f, 11f, 8f),
        _ => (100f, 15f, 5f),
    };
}

/// <summary>A hitch, on the vehicle's centreline.</summary>
public sealed record HitchDefinition
{
    /// <summary>How much lower a fifth wheel waits, m: it goes under a semi-trailer without touching it, and rises to attach it.</summary>
    public const float WaitingDrop = 0.07f;

    public required HitchKind Kind { get; init; }

    /// <summary>Height above the ground of the point a trailer turns about: the ball's or hook's middle, the plate of a fifth wheel.</summary>
    public required float Height { get; init; }

    /// <summary>Lifted fifth wheels only: height of the plate once raised, for the higher of the two couplings it takes.</summary>
    public float RaisedHeight { get; init; }

    /// <summary>Distance ahead of the origin (negative behind).</summary>
    public required float Forward { get; init; }

    /// <summary>Where a trailer of that kind turns about, in vehicle space.</summary>
    public Vector3 PositionFor(CouplingKind coupling) =>
        new(0f, Kind.IsLifted() && coupling == Kind.Raised() ? RaisedHeight : Height, -Forward);
}

/// <summary>Dev visual: what a trailer looks like over its axles.</summary>
public enum TrailerBody
{
    /// <summary>An open tray with low sides.</summary>
    Tray,

    /// <summary>A roof on posts over a deck, curtains along the sides.</summary>
    Curtain,

    /// <summary>A cylinder lying along the trailer.</summary>
    Tank,

    /// <summary>A bare floor for vehicles, with ramps (<see cref="TrailerDefinition.Deck"/>).</summary>
    Deck,

    /// <summary>Closed walls around a room people walk in (<see cref="VehicleDefinition.Interior"/>).</summary>
    Caravan,
}

/// <summary>What makes a <see cref="VehicleDefinition"/> a trailer: no engine nor driver, a coupler and legs to stand on.</summary>
public sealed record TrailerDefinition
{
    public required CouplingKind Coupling { get; init; }

    /// <summary>Height above the ground of the point it turns about, standing level.</summary>
    public required float CouplerHeight { get; init; }

    /// <summary>Distance of that point ahead of the origin.</summary>
    public required float CouplerForward { get; init; }

    public required LandingLegsDefinition Legs { get; init; }

    /// <summary>Where a drawbar starts under the frame, on hangers; null when it goes on from the front of the rails.</summary>
    public DrawbarRootDefinition? DrawbarRoot { get; init; }

    public TrailerBody Body { get; init; }

    /// <summary>Set for a trailer that carries vehicles, null for the others.</summary>
    public DeckDefinition? Deck { get; init; }

    /// <summary>Where its deep frame rails start, distance ahead of the origin: at the legs of a semi-trailer, shallow over the tractor.</summary>
    public float FrameFront(ChassisDefinition chassis) =>
        !Coupling.HasDrawbar() ? Legs.Forward : chassis.BodyForward + (chassis.Length * 0.5f) - ChassisDefinition.FrameInset;

    /// <summary>Most a drawbar is raised or lowered to meet a hitch, m: the trailer rides level behind vehicles of different heights.</summary>
    public const float DrawbarPlay = 0.2f;

    /// <summary>How far its drawbar goes up (or down) for a hitch at <paramref name="hitchHeight"/>. A semi-trailer has none.</summary>
    public float DrawbarShift(float hitchHeight) =>
        Coupling.HasDrawbar() ? Math.Clamp(hitchHeight - CouplerHeight, -DrawbarPlay, DrawbarPlay) : 0f;

    /// <summary>In vehicle space, its drawbar level.</summary>
    public Vector3 Coupler => new(0f, CouplerHeight, -CouplerForward);

    /// <summary>From its rear to its body's front or its coupler, whichever is ahead, m.</summary>
    public float OverallLength(ChassisDefinition chassis) => Front(chassis) - Rear(chassis);

    /// <summary>Distance of the middle of its <see cref="OverallLength"/> ahead of the origin.</summary>
    public float MiddleForward(ChassisDefinition chassis) => (Front(chassis) + Rear(chassis)) * 0.5f;

    private float Front(ChassisDefinition chassis) => MathF.Max(chassis.BodyForward + (chassis.Length * 0.5f), CouplerForward);

    private static float Rear(ChassisDefinition chassis) => chassis.BodyForward - (chassis.Length * 0.5f);
}

/// <summary>The rear end of a low drawbar's two beams, hung under the rails.</summary>
public sealed record DrawbarRootDefinition
{
    /// <summary>Height of the beams above the ground.</summary>
    public required float Height { get; init; }

    /// <summary>Distance ahead of the origin.</summary>
    public required float Forward { get; init; }
}

/// <summary>What holds the front of a trailer standing alone: a pair of legs, or a single jockey wheel on the centreline.</summary>
public sealed record LandingLegsDefinition
{
    /// <summary>Distance of each leg from the centreline; 0 for a single one.</summary>
    public float Offset { get; init; }

    /// <summary>Distance ahead of the origin.</summary>
    public required float Forward { get; init; }

    /// <summary>Height above the ground of the feet once raised.</summary>
    public required float RaisedHeight { get; init; }

    /// <summary>Height above the ground they hang from.</summary>
    public required float Top { get; init; }
}

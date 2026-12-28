namespace Slowtrip.Vehicles.Definitions;

/// <summary>Looks only: what is between the belts, under the body.</summary>
public enum TrackChassisKind
{
    /// <summary>A closed hull, watertight.</summary>
    Hull,

    /// <summary>Two rails, like a truck's.</summary>
    Rails,

    /// <summary>A block under a turntable, and two straight beams across to the track frames.</summary>
    Beams,

    /// <summary>One narrow case, on the middle.</summary>
    Case,
}

/// <summary>How a tracked vehicle turns: what makes one belt run faster than the other.</summary>
public enum TrackSteering
{
    /// <summary>The belt inside the turn is let go by its clutch, then braked: it turns about that belt and loses speed. Old bulldozers.</summary>
    ClutchBrake,

    /// <summary>Double differential: what one belt loses the other gains, at the same mean speed. Turns on the spot out of gear.</summary>
    Differential,

    /// <summary>A hydraulic motor per belt, each at its own speed, also one against the other.</summary>
    CounterRotation,
}

/// <summary>What the belts are made of: looks only, the grip is in <see cref="TireDefinition.Friction"/>.</summary>
public enum TrackMaterial
{
    /// <summary>Steel plates with a cleat across each.</summary>
    Steel,

    /// <summary>Steel links under rubber pads.</summary>
    SteelPads,

    Rubber,
}

/// <summary>Which of the wheels the belts go round drives them.</summary>
public enum TrackSprocket
{
    Front,
    Rear,

    /// <summary><see cref="TracksDefinition.Top"/>: the belt is a triangle.</summary>
    Top,
}

/// <summary>
/// The two belts of a tracked vehicle. The road wheels that carry it are its <see cref="VehicleDefinition.Axles"/>, whose
/// <see cref="AxleDefinition.Track"/> is the distance between the middles of the belts. Front to rear, each belt goes round
/// <see cref="Front"/>, the road wheels, <see cref="Rear"/>, then <see cref="Top"/> or the return rollers.
/// </summary>
public sealed record TracksDefinition
{
    public required TrackSteering Steering { get; init; }

    public required TrackMaterial Material { get; init; }

    public required TrackSprocket Sprocket { get; init; }

    public required float BeltWidth { get; init; }

    /// <summary>From the wheels to the ground.</summary>
    public float BeltThickness { get; set; } = 0.05f;

    /// <summary>Length of a link, or between two bars of a rubber belt.</summary>
    public float LinkPitch { get; set; } = 0.16f;

    /// <summary>One belt and all that turns with it, kg.</summary>
    public required float BeltMass { get; init; }

    public required TrackWheelDefinition Front { get; init; }

    public required TrackWheelDefinition Rear { get; init; }

    /// <summary>The high sprocket of a triangular belt; null for a belt that comes back over return rollers.</summary>
    public TrackWheelDefinition? Top { get; init; }

    /// <summary>Looks only: small rollers under the top run, evenly spaced between <see cref="Front"/> and <see cref="Rear"/>.</summary>
    public int ReturnRollers { get; init; }

    /// <summary>Fastest turn on the spot, or about a braked belt, degrees per second.</summary>
    public float PivotRate { get; set; } = 40f;

    /// <summary>
    /// Friction left sideways to a belt in a turn, as a share of that lengthways: its links slide and plough. Whole while it goes straight.
    /// </summary>
    public float TurnGrip { get; set; } = 0.55f;

    /// <summary>Underside of the hull between the belts. The body above them starts at <see cref="ChassisDefinition.CollisionBottom"/>.</summary>
    public required float HullBottom { get; init; }

    /// <summary>Of the ring a body turns on, between it and the hull, m.</summary>
    public const float TurntableHeight = 0.1f;

    /// <summary>Looks only.</summary>
    public TrackChassisKind Chassis { get; init; }

    /// <summary>Looks only: radius of the ring the body turns on, on the middle of the hull, m; 0 when it is fixed to it.</summary>
    public float TurntableRadius { get; init; }

    /// <summary>Track frames that rock about a shaft of the hull; null when the road wheels are held by the hull itself.</summary>
    public TrackFrameDefinition? Frames { get; init; }

    /// <summary>The wheel that drives the belt.</summary>
    public TrackWheelDefinition Driving => Sprocket switch
    {
        TrackSprocket.Front => Front,
        TrackSprocket.Rear => Rear,
        _ => Top!,
    };

    /// <summary>
    /// What it takes to bend and drag the belts round their wheels, as a share of the weight: for the fuel only, the pull of the powertrain being what is
    /// left of it. Several times as much for steel links made to work as for belts made for speed.
    /// </summary>
    public float Friction { get; set; } = 0.12f;

    /// <summary>Highest point of the belts.</summary>
    public float Highest
    {
        get
        {
            var top = MathF.Max(Front.Height + Front.Radius, Rear.Height + Rear.Radius);
            return MathF.Max(top, Top != null ? Top.Height + Top.Radius : 0f) + BeltThickness;
        }
    }
}

/// <summary>A wheel at an end of the belts, or on top: clear of level ground.</summary>
public sealed record TrackWheelDefinition
{
    /// <summary>Distance ahead of the origin (negative behind).</summary>
    public required float Forward { get; init; }

    /// <summary>Height of its centre above the ground.</summary>
    public required float Height { get; init; }

    /// <summary>Without the belt.</summary>
    public required float Radius { get; init; }
}

/// <summary>
/// The road wheels of each side are on a frame that pitches about a shaft across the hull, and a balance bar joins the two:
/// one goes nose up as much as the other goes nose down.
/// </summary>
public sealed record TrackFrameDefinition
{
    /// <summary>The shaft, distance ahead of the origin.</summary>
    public required float PivotForward { get; init; }

    /// <summary>How far each frame can pitch, degrees.</summary>
    public required float MaxAngle { get; init; }
}

/// <summary>
/// Hydrostatic transmission: a pump on the engine and a motor per belt, or one for all the wheels. The speed goes from zero to its most without gears, and the push is what
/// the pressure allows, then the engine's power. The only entry of <see cref="PowertrainDefinition.Gears"/>, with the final drive, sets the
/// top speed; low range (<see cref="DrivelineDefinition.LowRangeRatio"/>) is the motors' other displacement.
/// </summary>
public sealed record HydrostaticDefinition
{
    /// <summary>Most the two belts, or all the wheels, push with together, at the relief pressure, N. In low range if there is one.</summary>
    public required float Pull { get; init; }

    /// <summary>Seconds for the pump to go from nothing to its full flow.</summary>
    public float StrokeTime { get; set; } = 1.2f;

    /// <summary>Looks only: the tank of hydraulic oil.</summary>
    public required PartBoxDefinition OilTank { get; init; }

    /// <summary>Speed the engine holds while it works, as a share of its rev limiter.</summary>
    public float WorkRpm { get; set; } = 0.9f;
}

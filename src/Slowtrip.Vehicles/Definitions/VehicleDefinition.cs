using System.Numerics;

namespace Slowtrip.Vehicles.Definitions;

/// <summary>
/// Description of a vehicle model, loaded from JSON; treat as read-only once loaded. Optional values
/// with a default use <c>set</c>: the JSON source generator would reset <c>init</c> ones to zero. Lengths in meters, masses in kg,
/// torques in N·m, angles in degrees.
/// <para>
/// Vehicle space: X right, Y up, -Z forward. Origin on the ground, midway between the frontmost
/// and rearmost axles, at nominal ride height (static load on level ground).
/// </para>
/// </summary>
public sealed record VehicleDefinition
{
    /// <summary>Stable identifier, e.g. "pickup_ifs".</summary>
    public required string Id { get; init; }

    /// <summary>Localization key of the display name.</summary>
    public required string NameKey { get; init; }

    /// <summary>Total mass, wheels included, without goods.</summary>
    public required float Mass { get; init; }

    /// <summary>
    /// What it takes to roll it while another vehicle's cable is on it, over its tires' own resistance, as a share
    /// of its weight: the wheels turn its axles and gearboxes.
    /// </summary>
    public float TowDrag { get; set; } = 0.012f;

    public required ChassisDefinition Chassis { get; init; }

    /// <summary>Front to rear.</summary>
    public required AxleDefinition[] Axles { get; init; }

    /// <summary>Required, like the engine, the fuel, the cargo box and the durability, unless this is a <see cref="Trailer"/> or a <see cref="Cycle"/>.</summary>
    public PowertrainDefinition Powertrain { get; set; } = PowertrainDefinition.None;

    /// <summary>Looks only: the performance is in <see cref="Powertrain"/>.</summary>
    public EngineDefinition Engine { get; set; } = EngineDefinition.None;

    public FuelDefinition Fuel { get; set; } = FuelDefinition.None;

    /// <summary><see cref="CargoDefinition.None"/> for a trailer that carries no goods.</summary>
    public CargoDefinition Cargo { get; set; } = CargoDefinition.None;

    /// <summary>Damage points the vehicle takes before its engine breaks. A given hit costs the same points to all: the sturdier, the more.</summary>
    public float Durability { get; init; }

    /// <summary>Set for a trailer, null for a vehicle that drives.</summary>
    public TrailerDefinition? Trailer { get; init; }

    /// <summary>Set for a two-wheeler, bicycle or motorcycle: it has a rider. Null for others.</summary>
    public CycleDefinition? Cycle { get; init; }

    /// <summary>Set for a vehicle on tracks: its <see cref="Axles"/> are then its road wheels, none of them steered nor driven. Null for others.</summary>
    public TracksDefinition? Tracks { get; init; }

    /// <summary>What turns on it; null for nothing.</summary>
    public TurretDefinition? Turret { get; init; }

    /// <summary>The bed its goods lie in tips; null for one that does not.</summary>
    public TipperDefinition? Tipper { get; init; }

    /// <summary>Set for a vehicle in two frames that steers by folding: none of its <see cref="Axles"/> is then steered. Null for others.</summary>
    public ArticulationDefinition? Articulation { get; init; }

    /// <summary>Tracks that go over the wheels of its bogies; null when it takes none.</summary>
    public BogieTracksDefinition? BogieTracks { get; init; }

    /// <summary>More torque on demand; null without.</summary>
    public BoostDefinition? Boost { get; init; }

    /// <summary>It has an engine, and what goes with it: fuel, ignition, damage. Neither a trailer nor a bicycle does.</summary>
    public bool HasEngine => Trailer == null && Cycle?.Pedals == null;

    /// <summary>Most the engine gives, its boost included, N·m.</summary>
    public float PeakTorque => Powertrain.MaxTorque * (Boost?.Torque ?? 1f);

    /// <summary>Hits wear its engine, up to breaking it. Not a two-wheeler's: they throw its rider.</summary>
    public bool TakesDamage => HasEngine && Cycle == null;

    /// <summary>What it weighs without goods, as simulated: with the rider of a two-wheeler, kg.</summary>
    public float RunningMass => Mass + (Cycle?.RiderMass ?? 0f);

    /// <summary>What it tows trailers with; none by default.</summary>
    public HitchDefinition[] Hitches { get; set; } = [];

    /// <summary>Driver-selectable driveline options; none fitted by default.</summary>
    public DrivelineDefinition Driveline { get; set; } = new();

    public TireDefinition Tire { get; set; } = new();

    public required LightsDefinition Lights { get; init; }

    public DriverDefinition Driver { get; set; } = new();

    /// <summary>Set for a body people walk in, null for one that is all driver's seat.</summary>
    public InteriorDefinition? Interior { get; init; }

    public HandlingDefinition Handling { get; set; } = new();

    /// <summary>None by default; at most one per bumper, the front one first.</summary>
    public WinchDefinition[] Winches { get; set; } = [];

    /// <summary>Where the cables of other vehicles hook.</summary>
    public TowPointDefinition[] TowPoints { get; set; } = [];

    public int WheelCount => Axles.Length * 2;

    /// <summary>
    /// Top of the ladder frame's rails, where the body sits: 0.25 m over the front wheel centres at ride height. A trailer's
    /// is where its body is, or right under the floor of the room it carries.
    /// </summary>
    public float FrameTop => Trailer != null ? (Interior != null ? Interior.Floor - FloorUnderside : Chassis.CollisionBottom) : Tracks != null ? Chassis.CollisionBottom : Axles[0].Wheel.Radius + 0.25f;

    /// <summary>Underside of the rails. Deeper under a trailer, down to 0.3 m over its wheel centres.</summary>
    public float FrameBottom => Trailer != null ? MathF.Min(FrameTop - 0.08f, Axles[0].Wheel.Radius + 0.3f) : FrameTop - 0.11f;

    private const float FloorUnderside = InteriorDefinition.FloorThickness + 0.002f; // Hidden, so that the two do not flicker.

    /// <summary>
    /// Top of the frame as drawn: <see cref="FrameTop"/>, or in a body that comes down around it, just under the driver's floor. That of a
    /// van carries its floor.
    /// </summary>
    public float RailsTop => Chassis.LadderFrame || Trailer != null ? FrameTop
        : Category == VehicleCategory.Van ? Driver.FloorHeight - FloorUnderside
        : MathF.Min(FrameTop, Driver.FloorHeight - 0.01f);

    /// <summary>Ends of the body's frame, distances ahead of the origin: a trailer's goes no further than its drawbar, that of an articulated vehicle stops short of the hinge.</summary>
    public (float Front, float Rear) RailEnds
    {
        get
        {
            const float ShortOfHinge = 0.3f;
            var (front, rear) = (Trailer?.FrameFront(Chassis) ?? (Chassis.BodyForward + (Chassis.Length * 0.5f)), Chassis.BodyForward - (Chassis.Length * 0.5f));
            if (Chassis.Undercarriage.Length > 0)
            {
                (front, rear) = Chassis.UndercarriageEnds; // The body turns on it.
            }

            return Articulation is not { } hinge ? (front, rear)
                : hinge.HingedAhead ? (MathF.Min(front, hinge.Forward - ShortOfHinge), rear) : (front, MathF.Max(rear, hinge.Forward + ShortOfHinge));
        }
    }

    /// <summary>Dev visual: top of the coil springs, in towers a little above the rails; beside them under the floor of a van.</summary>
    public float SpringTop => Category == VehicleCategory.Van ? RailsTop - 0.03f : FrameTop + 0.12f;

    public float RailsBottom => Chassis.LadderFrame || Trailer != null ? FrameBottom : RailsTop - 0.1f;

    /// <summary>It carries goods.</summary>
    public bool HasCargo => Cargo.MaxWeight > 0;

    /// <summary>Goods go in and out of it at depots and camps: not those of a tank, for now.</summary>
    public bool LoadsGoods => HasCargo && Cargo.Liquid == null;

    /// <summary>Its bodywork is one volume around a room or a van's hold.</summary>
    public bool IsOneVolume => Category == VehicleCategory.Van || Interior != null;

    /// <summary>Bottom of the bodywork as it looks: on its frame, or down to <see cref="ChassisDefinition.CollisionBottom"/> around it, without one or with a room on it.</summary>
    public float BodyBottom => Chassis.LadderFrame && Interior == null ? FrameTop : Chassis.CollisionBottom;

    /// <summary>Bottom of its front end: that of the <see cref="ChassisDefinition.Neck"/> if it has one.</summary>
    public float NoseBottom => Chassis.Neck?.Bottom ?? BodyBottom;

    /// <summary>Width on the ground, wheels included.</summary>
    public float OverallWidth
    {
        get
        {
            var width = Chassis.Width;
            foreach (var axle in Axles)
            {
                width = MathF.Max(width, axle.Track + (Tracks?.BeltWidth ?? axle.Wheel.Width));
            }

            return width;
        }
    }

    /// <summary>The hull between the belts of a vehicle on tracks, under its body. Built once: it is drawn every frame.</summary>
    public BodyBoxDefinition? Hull => field ??= Tracks is not { } tracks ? null : new BodyBoxDefinition
    {
        Length = MathF.Min(Chassis.Length, tracks.Front.Forward - tracks.Rear.Forward + tracks.Front.Radius),
        Width = Axles[0].Track - tracks.BeltWidth - (2f * HullGap),
        Bottom = tracks.HullBottom,
        Top = Chassis.CollisionBottom - (tracks.TurntableRadius > 0f ? TracksDefinition.TurntableHeight : 0f),
        Forward = (tracks.Front.Forward + tracks.Rear.Forward) * 0.5f,
    };

    private const float HullGap = 0.05f; // From the hull to a belt, m.

    /// <summary>Front end, distance ahead of the origin: that of the body or of what sticks out of it, belts or drawbar.</summary>
    public float FrontEnd => Trailer != null ? Trailer.MiddleForward(Chassis) + (Trailer.OverallLength(Chassis) * 0.5f)
        : MathF.Max(MathF.Max(MathF.Max(Chassis.BodyForward + (Chassis.Length * 0.5f), Chassis.UndercarriageEnds.Front), HingedEnds.Front), Tracks is { } t ? t.Front.Forward + t.Front.Radius + t.BeltThickness : float.MinValue);

    /// <summary>The same for the rear one.</summary>
    public float RearEnd => Trailer != null ? Trailer.MiddleForward(Chassis) - (Trailer.OverallLength(Chassis) * 0.5f)
        : MathF.Min(MathF.Min(MathF.Min(Chassis.BodyForward - (Chassis.Length * 0.5f), Chassis.UndercarriageEnds.Rear), MathF.Min(HingedEnds.Rear, Tipper?.BedRear ?? float.MaxValue)), Tracks is { } t ? t.Rear.Forward - t.Rear.Radius - t.BeltThickness : float.MaxValue);

    /// <summary>Of the hinged frame of an <see cref="Articulation"/>, its wheels included, distances ahead of the origin; nowhere without one.</summary>
    private (float Front, float Rear) HingedEnds
    {
        get
        {
            var (front, rear) = Articulation?.Ends ?? (float.MinValue, float.MaxValue);
            for (var a = 0; a < Axles.Length; a++)
            {
                if (IsHinged(a))
                {
                    front = MathF.Max(front, Axles[a].Forward + Axles[a].Wheel.Radius);
                    rear = MathF.Min(rear, Axles[a].Forward - Axles[a].Wheel.Radius);
                }
            }

            return (front, rear);
        }
    }

    /// <summary>The axle is on the hinged frame of an <see cref="Articulation"/>.</summary>
    public bool IsHinged(int axle) => Articulation is { } hinge && Axles[axle].Forward > hinge.Forward == hinge.HingedAhead;

    /// <summary>What is that far ahead of the origin is on the hinged frame of an <see cref="Articulation"/>: the engine, a tank, goods... not the cab, that may reach over the hinge.</summary>
    public bool IsHingedAt(float forward) => Articulation is { } hinge && forward > hinge.Forward == hinge.HingedAhead;

    /// <summary>The engine and what goes with it are on the hinged frame.</summary>
    public bool EngineHinged => IsHingedAt(Engine.Block.Forward);

    /// <summary>The goods are.</summary>
    public bool CargoHinged => HasCargo && IsHingedAt(Cargo.Forward);

    /// <summary>What is fitted at that end is on the hinged frame of an <see cref="Articulation"/>. What is on its sides never is.</summary>
    public bool IsHinged(VehicleSide side) => Articulation is { } hinge && side == (hinge.HingedAhead ? VehicleSide.Front : VehicleSide.Rear);

    /// <summary>Length on the ground, all included.</summary>
    public float OverallLength => FrontEnd - RearEnd;

    /// <summary>How far its body reaches from the axis it turns about on its undercarriage, m; 0 when it does not.</summary>
    public float SwingRadius
    {
        get
        {
            if (Turret is not { CarriesBody: true } turret)
            {
                return 0f;
            }

            var radius = Reach(0f, Chassis.Width, Chassis.BodyForward, Chassis.Length);
            foreach (var box in Chassis.Boxes)
            {
                radius = MathF.Max(radius, Reach(box.Offset, box.Width, box.Forward, box.Length));
            }

            return radius;

            float Reach(float offset, float width, float forward, float length) =>
                new Vector2(MathF.Abs(offset) + (width * 0.5f), MathF.Abs(forward - turret.Forward) + (length * 0.5f)).Length();
        }
    }

    /// <summary>Width, length it takes parked: beside others, room to turn its body all the way round.</summary>
    public Vector2 Footprint => new(MathF.Max(OverallWidth, (OverallWidth * 0.5f) + SwingRadius), OverallLength);

    /// <summary>Middle of that, distance ahead of the origin.</summary>
    public float MiddleForward => (FrontEnd + RearEnd) * 0.5f;

    /// <summary>Half the width of the cab: from its middle to its side windows.</summary>
    public float CabHalfWidth => (Chassis.Width * 0.5f) - Chassis.CabInset;

    /// <summary>What broad sort of vehicle it is.</summary>
    public VehicleCategory Category => Trailer != null ? VehicleCategory.Trailer
        : Cycle != null ? (Cycle.Motor != null ? VehicleCategory.Motorcycle : VehicleCategory.Cycle)
        : Tracks != null ? VehicleCategory.Tracked
        : Articulation != null ? VehicleCategory.Articulated
        : Array.Exists(Hitches, h => h.Kind.IsFifthWheel()) ? VehicleCategory.Tractor
        : Mass >= HeavyMass ? VehicleCategory.Truck
        : !Chassis.LadderFrame && Chassis.Height >= VanHeight ? VehicleCategory.Van
        : Chassis.LadderFrame ? VehicleCategory.Pickup
        : VehicleCategory.Car;

    /// <summary>From there on, kg, it is a truck: the limit of a car licence.</summary>
    public const float HeavyMass = 3500f;

    private const float VanHeight = 2.2f; // m.

    /// <summary>Distance between the frontmost and the rearmost axle.</summary>
    public float Wheelbase => Axles[0].Forward - Axles[^1].Forward;

    /// <summary>
    /// The point the vehicle turns about, distance ahead of the origin: the middle of the axles that do not
    /// steer (rear-steered ones held straight).
    /// </summary>
    public float FixedSteerPivot
    {
        get
        {
            var sum = 0f;
            var count = 0;
            foreach (var axle in Axles)
            {
                if (!axle.FrontSteered)
                {
                    sum += axle.Forward;
                    count++;
                }
            }

            return count > 0 ? sum / count : Axles[^1].Forward;
        }
    }

    /// <summary>The engine drives this axle, always or once four-wheel drive is engaged: it has a differential.</summary>
    public bool HasDifferential(int axle) => Cycle == null && (Axles[axle].Driven || Driveline.FourWheelDrive)
        && (Axles[axle].Suspension.Kind != SuspensionKind.WheelBogie || BogiePartner(axle) > axle); // One for a pair: gears in the beams do the rest.

    /// <summary>Middle of what carries an axle, distance ahead of the origin: the pivot of its bogie if it is on one.</summary>
    public float SupportForward(int axle)
    {
        var partner = BogiePartner(axle);
        return partner < 0 ? Axles[axle].Forward : (Axles[axle].Forward + Axles[partner].Forward) * 0.5f;
    }

    /// <summary>Between the two wheels of one side of a bogie, m; 0 for an axle that is not on one.</summary>
    public float BogieSpan(int axle)
    {
        var partner = BogiePartner(axle);
        return partner < 0 ? 0f : MathF.Abs(Axles[axle].Forward - Axles[partner].Forward);
    }

    /// <summary>Wheelbase as makers give it: that of a vehicle in two frames goes from the middle of what carries one to that of the other, which is what it turns by, m.</summary>
    public float AxleBase => Articulation != null ? FoldingBase : Wheelbase;

    /// <summary>Between the middles of what carries the front and the rear end, m.</summary>
    public float FoldingBase => SupportForward(0) - SupportForward(Axles.Length - 1);

    /// <summary>
    /// The other axle of the bogie <paramref name="axle"/> belongs to, -1 when it is not on one. Consecutive
    /// <see cref="SuspensionKind.Bogie"/> axles, or <see cref="SuspensionKind.TrackBogie"/> or <see cref="SuspensionKind.WheelBogie"/> ones, pair up from the front.
    /// </summary>
    public int BogiePartner(int axle)
    {
        var kind = Axles[axle].Suspension.Kind;
        if (kind is not (SuspensionKind.Bogie or SuspensionKind.TrackBogie or SuspensionKind.WheelBogie))
        {
            return -1;
        }

        var before = 0;
        while (axle - before > 0 && Axles[axle - before - 1].Suspension.Kind == kind && IsHinged(axle - before - 1) == IsHinged(axle))
        {
            before++;
        }

        return before % 2 == 0 ? axle + 1 : axle - 1;
    }

}

/// <summary>Broad sorts of vehicles: what the UI has a picture for.</summary>
public enum VehicleCategory
{
    Car,
    Pickup,
    Van,
    Truck,

    /// <summary>A truck made to pull semi-trailers.</summary>
    Tractor,
    Trailer,

    /// <summary>A bicycle.</summary>
    Cycle,
    Motorcycle,

    /// <summary>On tracks, whatever its mass.</summary>
    Tracked,

    /// <summary>On wheels, in two frames, whatever its mass.</summary>
    Articulated,
}

/// <summary>Driving aids, on top of the physics: how forgiving the vehicle is.</summary>
public sealed record HandlingDefinition
{
    /// <summary>
    /// Share of the overturning moment of a turn taken off the body, 0 (none) to 1. For tall vehicles
    /// their suspension alone does not keep upright. Banks and obstacles get no help.
    /// </summary>
    public float RollAssist { get; set; }

    /// <summary>
    /// Steering stops short of overturning the vehicle: most side acceleration full lock may ask for, as a
    /// share of what tips it (half track over centre of mass height). Lower for tall vehicles.
    /// </summary>
    public float SteerTipShare { get; set; } = 0.9f;

    /// <summary>Angle between heading and travel held at full steering while drifting; 0: this vehicle does not drift.</summary>
    public float DriftAngle { get; set; } = 30f;

    /// <summary>Friction left to the fixed axles' tires while drifting, as a share.</summary>
    public float DriftGrip { get; set; } = 0.6f;

    /// <summary>Steering speed towards lock, in locks per second.</summary>
    public float SteerRate { get; set; } = 2.5f;

    /// <summary>Steering speed back to centre, in locks per second.</summary>
    public float SteerReturnRate { get; set; } = 4f;
}

/// <summary>Body and frame: collision box, mass distribution, dev visual proportions.</summary>
public sealed record ChassisDefinition
{
    public required float Length { get; init; }

    public required float Width { get; init; }

    /// <summary>Roof height above the ground.</summary>
    public required float Height { get; init; }

    /// <summary>Height of the collision box's underside: what scrapes on rocks.</summary>
    public required float CollisionBottom { get; init; }

    /// <summary>Forward offset of the body's centre from the origin (overhangs differ front and rear).</summary>
    public float BodyForward { get; init; }

    public required float CenterOfMassHeight { get; init; }

    /// <summary>Forward offset of the centre of mass from the origin.</summary>
    public float CenterOfMassForward { get; init; }

    /// <summary>Centre of mass in vehicle space, from <see cref="CenterOfMassHeight"/> and <see cref="CenterOfMassForward"/>.</summary>
    public System.Numerics.Vector3 CenterOfMass => new(0f, CenterOfMassHeight, -CenterOfMassForward);

    /// <summary>Visual and collision: length of the cab, which sits on the lower body, centred on it.</summary>
    public float CabLength { get; set; } = 2f;

    /// <summary>Visual and collision: forward offset of the cab's centre from the body's centre.</summary>
    public float CabForward { get; set; }

    /// <summary>Visual and collision: how much narrower than the body the cab is, on each side.</summary>
    public float CabInset { get; set; } = 0.08f;

    /// <summary>Visual and collision: how far to the right of the centreline the middle of the cab is (negative left).</summary>
    public float CabOffset { get; init; }

    /// <summary>Visual and collision: top of the lower body, where the cab starts.</summary>
    public float BeltHeight { get; set; } = 1.3f;

    /// <summary>Visual and collision: length of bare frame at the rear, that the lower body does not cover (tractors).</summary>
    public float BareFrame { get; set; }

    /// <summary>Rails end this far inside the body, m.</summary>
    public const float FrameInset = 0.10f;

    /// <summary>Height of the plate that closes a <see cref="BareFrame"/> at the rear, down from the top of the rails.</summary>
    public const float FrameEndHeight = 0.25f;

    /// <summary>Visual and collision: the front of a trailer, raised over what tows it; null for a straight body.</summary>
    public NeckDefinition? Neck { get; init; }

    /// <summary>Length of the lower body: all but the <see cref="BareFrame"/> and the <see cref="Neck"/>.</summary>
    public float LowerLength => Length - BareFrame - (Neck?.Length ?? 0f);

    /// <summary>Forward offset of the lower body's centre from the origin.</summary>
    public float LowerForward => BodyForward + ((BareFrame - (Neck?.Length ?? 0f)) * 0.5f);

    /// <summary>Visual and collision: volumes on top of the two above (cargo box, rear wing...).</summary>
    public BodyBoxDefinition[] Boxes { get; set; } = [];

    /// <summary>Visual and collision: the frame under a body that turns on it (<see cref="TurretDefinition.CarriesBody"/>), without tracks. Empty for others.</summary>
    public BodyBoxDefinition[] Undercarriage { get; set; } = [];

    /// <summary>Ends of the <see cref="Undercarriage"/>, distances ahead of the origin; nowhere without one.</summary>
    public (float Front, float Rear) UndercarriageEnds => BodyBoxDefinition.Ends(Undercarriage);

    /// <summary>Dev visual: the body sits on its frame. Without it (car, van) the frame is part of the body, which goes down to <see cref="CollisionBottom"/>.</summary>
    public bool LadderFrame { get; set; } = true;

    /// <summary>Aerodynamic drag area Cd·A, m².</summary>
    public float DragArea { get; set; } = 1.3f;

    /// <summary>Aerodynamic downforce area Cl·A, m², pushing at the centre of mass.</summary>
    public float DownforceArea { get; set; }

    /// <summary>Highest point of the body, <see cref="Boxes"/> included.</summary>
    public float OverallHeight
    {
        get
        {
            var top = Height;
            foreach (var box in Boxes)
            {
                top = MathF.Max(top, box.Top);
            }

            return top;
        }
    }
}

/// <summary>A box of the body, centred on the vehicle's centreline unless <see cref="Offset"/>.</summary>
public sealed record BodyBoxDefinition
{
    public required float Length { get; init; }

    public required float Width { get; init; }

    /// <summary>Height of its underside above the ground.</summary>
    public required float Bottom { get; init; }

    /// <summary>Height of its top above the ground.</summary>
    public required float Top { get; init; }

    /// <summary>Distance of its centre ahead of the origin (negative behind).</summary>
    public required float Forward { get; init; }

    /// <summary>Distance of its centre to the right of the centreline (negative left).</summary>
    public float Offset { get; init; }

    /// <summary>Dev visual: curtains along its sides, on the posts that hold its roof (<see cref="CurtainBays"/>).</summary>
    public bool Curtain { get; init; }

    /// <summary>Of several boxes together, distances ahead of the origin; nowhere for none.</summary>
    public static (float Front, float Rear) Ends(BodyBoxDefinition[] boxes)
    {
        var (front, rear) = (float.MinValue, float.MaxValue);
        foreach (var box in boxes)
        {
            front = MathF.Max(front, box.Forward + (box.Length * 0.5f));
            rear = MathF.Min(rear, box.Forward - (box.Length * 0.5f));
        }

        return (front, rear);
    }

    /// <summary>How many bays the posts of a curtain-sided body divide its length into.</summary>
    public static int CurtainBays(float length) => (int)MathF.Ceiling(length / LongestBay);

    private const float LongestBay = 3.5f;
}

public enum SuspensionKind
{
    /// <summary>Each wheel moves on its own (double wishbone, MacPherson...).</summary>
    Independent,

    /// <summary>Both wheels on one beam: one wheel rising tilts the other down (articulation).</summary>
    SolidAxle,

    /// <summary>
    /// Tandem: two beam axles, one behind the other, on one leaf pack per side. The pack pivots on the frame
    /// midway between them and its ends rest on the axles: one axle rising pushes the other down, and both
    /// carry the same load. Goes by pairs of consecutive axles.
    /// </summary>
    Bogie,

    /// <summary>
    /// Tracks: two road wheels of the same side, one behind the other, on a beam that rocks about its middle, on a spring. The two sides
    /// are independent. Goes by pairs of consecutive axles.
    /// </summary>
    TrackBogie,

    /// <summary>Tracks: no suspension. The spring stands for how little the frame, the rollers and the belt give.</summary>
    Rigid,

    /// <summary>Both wheels on one beam bolted to the frame: only the tires give. The spring stands for how little the steel does, right at the wheels.</summary>
    FixedAxle,

    /// <summary>
    /// Both wheels on one beam that rocks freely about a pin along the vehicle, in the middle of the frame, up to stops: all wheels stay on the ground
    /// without springs, and both carry the same load. The spring stands for how little the pin gives.
    /// </summary>
    OscillatingAxle,

    /// <summary>
    /// Two wheels of the same side, one behind the other, on a beam that rocks freely about its middle, up to stops; the gears that drive both are in it. The middle
    /// is bolted to the frame: the two sides are independent, and without springs. The spring stands for how little the steel gives. Goes by pairs of consecutive axles.
    /// </summary>
    WheelBogie,
}

public enum SpringKind
{
    Coil,

    /// <summary>Leaf pack: interleaf friction adds hysteresis on top of the damper.</summary>
    Leaf,

    /// <summary>
    /// Air bellows. Valves keep the ride height whatever the load: the pressure, and so the rate, goes with it.
    /// The air stiffens as it is squeezed.
    /// </summary>
    Air,

    /// <summary>
    /// Rubber torsion axle: a tube across the frame, in which each wheel's trailing arm twists on rubber cords. The rubber
    /// is the spring, stiffer as it twists, and most of the damper: it gives back less than it takes.
    /// Independent wheels only.
    /// </summary>
    RubberTorsion,

    /// <summary>Tracks: a steel bar across the hull, twisted by the arm the road wheel trails on. Neither friction nor progression.</summary>
    TorsionBar,
}

public sealed record AxleDefinition
{
    /// <summary>Distance ahead of the origin (negative behind).</summary>
    public required float Forward { get; init; }

    /// <summary>Distance between the two wheel centres.</summary>
    public required float Track { get; init; }

    public required SuspensionDefinition Suspension { get; init; }

    public required WheelDefinition Wheel { get; init; }

    /// <summary>
    /// Lock angle of the virtual centre wheel; 0 for a fixed axle. The frontmost axle's sets how tight the
    /// vehicle turns; the other steered axles follow the same circle.
    /// </summary>
    public float MaxSteer { get; init; }

    /// <summary>Steers against the front axles, while <see cref="DrivelineDefinition.RearSteer"/> is on.</summary>
    public bool RearSteer { get; init; }

    /// <summary>Steers with the driver at any speed.</summary>
    public bool FrontSteered => MaxSteer > 0f && !RearSteer;

    public bool Driven { get; init; }

    /// <summary>Service brake torque per wheel at full pedal.</summary>
    public float BrakeTorque { get; set; } = 2000f;

    /// <summary>Parking brake torque per wheel; 0 when not fitted on this axle.</summary>
    public float HandbrakeTorque { get; init; }

    /// <summary>
    /// Load its tires are made for, kg for the axle, when far more than it carries empty: they squash
    /// <see cref="TireDefinition.RatedDeflection"/> under it. Unset: the empty vehicle's.
    /// </summary>
    public float RatedLoad { get; init; }
}

public sealed record SuspensionDefinition
{
    public required SuspensionKind Kind { get; init; }

    public required SpringKind Spring { get; init; }

    /// <summary>Both wheels on one beam.</summary>
    public bool IsBeam => Kind is SuspensionKind.SolidAxle or SuspensionKind.Bogie or SuspensionKind.FixedAxle or SuspensionKind.OscillatingAxle;

    /// <summary>Nothing springs it: its spring stands for how little steel gives.</summary>
    public bool IsUnsprung => Kind is SuspensionKind.Rigid or SuspensionKind.FixedAxle or SuspensionKind.OscillatingAxle or SuspensionKind.WheelBogie;

    /// <summary>Share of the spring's force that friction inside it adds on the way up and takes on the way down.</summary>
    public float Friction => Spring switch
    {
        SpringKind.Leaf => LeafFriction,
        SpringKind.RubberTorsion => 0.15f,
        _ => 0f,
    };

    /// <summary>How much stiffer the spring gets as it bends: its force at full travel is 1 + this times a linear one's.</summary>
    public float Progression => Spring switch
    {
        SpringKind.Air => 0.5f,
        SpringKind.RubberTorsion => 0.8f,
        _ => 0f,
    };

    /// <summary>Spring rate at the spring, N/m; at rest for a progressive one. Bogie: at each end of a pack.</summary>
    public required float Stiffness { get; set; }

    /// <summary>Damper rate at the spring, N·s/m.</summary>
    public required float Damping { get; set; }

    /// <summary>Wheel travel from full droop to full bump.</summary>
    public required float Travel { get; init; }

    /// <summary>Beam axles only: lateral distance between the two springs (narrower than the track). Fixed axle: the track. Oscillating axle: between the stops it rocks onto.</summary>
    public float SpringTrack { get; init; }

    /// <summary>Oscillating axle and wheel bogie only: how far it rocks either way, degrees.</summary>
    public float Swing { get; init; }

    /// <summary>The same: compression of a wheel less that of the other one when the beam is on a stop, m.</summary>
    /// <param name="track">Between the two wheels: the track, or the <see cref="VehicleDefinition.BogieSpan"/>.</param>
    public float SwingTravel(float track) => track * MathF.Tan(Swing * (MathF.PI / 180f));

    /// <summary>Independent only: distance from the centreline to the wishbones' pivots.</summary>
    public float ArmPivot { get; set; } = 0.49f;

    /// <summary>Anti-roll bar rate, N/m of left-right travel difference, empty: it stiffens with the springs under a load.</summary>
    public float AntiRoll { get; set; }

    /// <summary>
    /// Height above the ground where tire side forces reach the body (roll centre: Panhard rod or leaves on
    /// a solid axle, arm geometry on independent ones): the closer to the centre of mass, the less it leans. Unset: the wheel centre for a solid axle, 0.1 m
    /// otherwise.
    /// </summary>
    public float? RollCenterHeight { get; init; }

    /// <summary>Leaf only: interleaf friction, as a fraction of the spring force.</summary>
    public float LeafFriction { get; set; } = 0.08f;

    /// <summary>Leaf only, dev visual: main leaf length, eye to eye.</summary>
    public float LeafLength { get; set; } = 1.24f;

    /// <summary>Leaf only, dev visual: leaf width.</summary>
    public float LeafWidth { get; set; } = 0.064f;
}

public sealed record WheelDefinition
{
    public required float Radius { get; init; }

    public required float Width { get; init; }

    /// <summary>Spin inertia of wheel, tire, hub and brake, kg·m².</summary>
    public float Inertia { get; set; } = 2f;

    /// <summary>Rim flange radius; unset: 55 % of <see cref="Radius"/> (a 17-inch rim in a 31-inch tire).</summary>
    public float? RimRadius { get; init; }

    public float RimFlangeRadius => RimRadius ?? (0.55f * Radius);
}

public sealed record TireDefinition
{
    /// <summary>Peak friction coefficient on the reference surface.</summary>
    public float Friction { get; set; } = 0.9f;

    /// <summary>Longitudinal force per unit slip ratio, per newton of load.</summary>
    public float LongitudinalStiffness { get; set; } = 10f;

    /// <summary>Lateral force per radian of slip angle, per newton of load.</summary>
    public float LateralStiffness { get; set; } = 8f;

    /// <summary>Rolling resistance coefficient.</summary>
    public float RollingResistance { get; set; } = 0.015f;

    // Everything above is at the reference (road) pressure, PressureDefinition.Road.

    /// <summary>Pressures it can be set to.</summary>
    public PressureDefinition Pressure { get; set; } = new();

    /// <summary>Dev visual: depth of the tread blocks, m; a few mm for a slick.</summary>
    public float TreadDepth { get; set; } = 0.025f;

    /// <summary>Vertical deflection at the nominal wheel load and the reference pressure, m: sets the tire's spring rate.
    /// Defaults fitted to bench measurements of an LT235/85R16 all-terrain tire: 32 mm at 2 bar and 48 mm at 1 bar under 5.2 kN.</summary>
    public float RatedDeflection { get; set; } = 0.028f;

    /// <summary>Share of the spring rate the carcass keeps with no air in it: a flat tire still carries load.</summary>
    public float CarcassStiffness { get; set; } = 0.29f;

    /// <summary>Rubber damping as a time constant, s: damping = rated spring rate × this. Small: the tire takes a hit before the damper does.</summary>
    public float DampingTime { get; set; } = 0.03f;

    /// <summary>Deflection at which the rim meets the ground, as a fraction of the sidewall height (radius minus rim flange).</summary>
    public float RimContact { get; set; } = 0.7f;

    /// <summary>
    /// Share of the spring rate left on an edge: the footprint, hence the air's lift, grows far slower
    /// round a rock than on a face, so the same load squashes the tire deeper and it wraps the rock. About half on a bar as wide as
    /// the tire (same measurements), less on a rock.
    /// </summary>
    public float EdgeStiffness { get; set; } = 0.45f;

    /// <summary>Friction gained on rock at the lowest pressure (wider footprint; other grounds: see TirePressure), lost (negative) at the highest.</summary>
    public float LowPressureGrip { get; set; } = 0.35f;

    public float HighPressureGrip { get; set; } = -0.10f;

    /// <summary>Lateral stiffness change at the lowest pressure (vaguer), at the highest (stiffer).</summary>
    public float LowPressureLateral { get; set; } = -0.20f;

    public float HighPressureLateral { get; set; } = 0.05f;

    /// <summary>Rolling resistance change on hard ground at the lowest pressure (steep rise), at the highest (its minimum).</summary>
    public float LowPressureRolling { get; set; } = 3f;

    public float HighPressureRolling { get; set; } = -0.15f;

    /// <summary>Inflation rates, bar/s: a central system, or the pump of a bicycle.</summary>
    public float DeflateRate { get; set; } = 0.6f;

    public float InflateRate { get; set; } = 0.3f;
}

public sealed record PowertrainDefinition
{
    /// <summary>That of a trailer.</summary>
    public static readonly PowertrainDefinition None = new() { MaxTorque = 0f, Gears = [], ReverseGear = 1f, FinalDrive = 1f };

    /// <summary>Peak engine torque.</summary>
    public required float MaxTorque { get; init; }

    /// <summary>Middle of the torque plateau.</summary>
    public float PeakTorqueRpm { get; set; } = 2000f;

    public float IdleRpm { get; set; } = 750f;

    /// <summary>Rev limiter.</summary>
    public float MaxRpm { get; set; } = 4000f;

    /// <summary>Crankshaft, flywheel and torque converter inertia, kg·m².</summary>
    public float EngineInertia { get; set; } = 0.25f;

    /// <summary>Forward gear ratios, first to top.</summary>
    public required float[] Gears { get; init; }

    public required float ReverseGear { get; init; }

    public required float FinalDrive { get; init; }

    public float ShiftUpRpm { get; set; } = 3000f;

    public float ShiftDownRpm { get; set; } = 1400f;

    /// <summary>Torque converter multiplication at stall.</summary>
    public float ConverterStallRatio { get; set; } = 1.7f;

    /// <summary>Converter stall speed at full throttle.</summary>
    public float StallRpm { get; set; } = 2100f;

    public float Efficiency { get; set; } = 0.88f;

    /// <summary>How long a gear change cuts the drive, s.</summary>
    public float ShiftDuration { get; set; } = 0.35f;

    /// <summary>Set for a vehicle without a gearbox, on tracks or on wheels all driven; null for others.</summary>
    public HydrostaticDefinition? Hydrostatic { get; init; }
}

/// <summary>
/// What the driver gets by insisting (<see cref="Simulation.VehicleControls.Boost"/>), for as long as they do: any vehicle with an engine may have it.
/// It costs the fuel of the power it gives.
/// </summary>
public sealed record BoostDefinition
{
    /// <summary>Engine torque at full boost, times the usual one.</summary>
    public required float Torque { get; init; }

    /// <summary>Seconds to come in, or go.</summary>
    public float Rise { get; set; } = 0.35f;
}

/// <summary>
/// Driveline options the driver can switch, each one absent unless fitted. Axles marked
/// <see cref="AxleDefinition.Driven"/> are always driven; the others only in four-wheel drive.
/// </summary>
public sealed record DrivelineDefinition
{
    /// <summary>Part-time four-wheel drive: engages every axle, the transfer case locks them together (no centre differential).</summary>
    public bool FourWheelDrive { get; set; }

    /// <summary>It is engaged to start with.</summary>
    public bool FourWheelDriveOn { get; set; }

    /// <summary>Lockers: every driven axle's wheels turn together, and so do the driven axles.</summary>
    public bool DiffLocks { get; set; }

    /// <summary>Transfer case low-range reduction, e.g. 2.72; 0 when not fitted.</summary>
    public float LowRangeRatio { get; set; }

    /// <summary>Highest forward gear the gearbox uses in low range; 0 for all of them.</summary>
    public int LowRangeMaxGear { get; set; }

    /// <summary>
    /// Share of the rev limiter at which low range may engage in its top gear: asked for faster, the
    /// vehicle eases down to that speed first.
    /// </summary>
    public float RangeShiftRpm { get; set; } = 0.9f;

    /// <summary>Steering of the axles marked <see cref="AxleDefinition.RearSteer"/>, on by default; null when not fitted.</summary>
    public RearSteerDefinition? RearSteer { get; init; }
}

/// <summary>Rear axles steering against the front ones, for tighter turns at low speed. Held straight at speed: it would make the vehicle nervous.</summary>
public sealed record RearSteerDefinition
{
    /// <summary>The point the vehicle turns about with the rear steering full on, distance ahead of the origin: ahead of every rear-steered axle.</summary>
    public required float PivotForward { get; init; }

    /// <summary>Full rear steering up to this speed, m/s...</summary>
    public float FullSpeed { get; set; } = 5.5f;

    /// <summary>...none from this one on.</summary>
    public float OffSpeed { get; set; } = 8.5f;
}

/// <summary>
/// Head and tail lamps, mirrored left and right, lit together. Headlamps cast spot lights; tail
/// lamps only glow (no light cast, for performance).
/// </summary>
public sealed record LightsDefinition
{
    /// <summary>Required but for a trailer, which has none.</summary>
    public LampDefinition Head { get; set; } = LampDefinition.None;

    public required LampDefinition Tail { get; init; }

    /// <summary>Rotating beacon; null without.</summary>
    public BeaconDefinition? Beacon { get; init; }

    /// <summary>Distance at which a headlamp's light fades out completely.</summary>
    public float HeadRange { get; set; } = 40f;

    /// <summary>Half-angle of a headlamp's beam edge.</summary>
    public float HeadOuterAngle { get; set; } = 30f;

    /// <summary>Half-angle of a headlamp's full-intensity core.</summary>
    public float HeadInnerAngle { get; set; } = 14f;

    /// <summary>Beam tilt below the horizontal.</summary>
    public float HeadPitch { get; set; } = 4f;

    /// <summary>Light intensity, relative to the sun's (1).</summary>
    public float HeadIntensity { get; set; } = 1.6f;
}

/// <summary>A pair of lamps: the right one at <see cref="Offset"/>, the left one mirrored.</summary>
public sealed record LampDefinition
{
    /// <summary>Not fitted.</summary>
    public static readonly LampDefinition None = new() { Offset = 0f, Height = 0f, Forward = 0f };

    /// <summary>Lateral distance of each lamp from the centreline.</summary>
    public required float Offset { get; init; }

    /// <summary>Height above the ground.</summary>
    public required float Height { get; init; }

    /// <summary>Distance ahead of the origin (negative behind).</summary>
    public required float Forward { get; init; }

    /// <summary>Dev visual: width of the lamp's glowing face.</summary>
    public float Width { get; set; } = 0.24f;

    /// <summary>Dev visual: height of the lamp's glowing face.</summary>
    public float FaceHeight { get; set; } = 0.12f;

    /// <summary>Dev visual: lamp thickness along the vehicle's length, centred on <see cref="Forward"/>.</summary>
    public float Depth { get; set; } = 0.03f;

    /// <summary>Lamp centre in vehicle space (X right, Y up, -Z forward). <paramref name="side"/>: -1 left, 1 right.</summary>
    public System.Numerics.Vector3 Position(float side) => new(side * Offset, Height, -Forward);
}

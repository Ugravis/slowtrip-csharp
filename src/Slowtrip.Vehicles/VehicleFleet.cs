using System.Numerics;
using Slowtrip.Physics;
using Slowtrip.Vehicles.Definitions;
using Slowtrip.Vehicles.Parking;
using Slowtrip.Vehicles.Simulation;
using Slowtrip.Vehicles.Towing;
using Slowtrip.Vehicles.Winching;

namespace Slowtrip.Vehicles;

/// <summary>
/// Every vehicle of a map, in parking order (lightest first), the cycles, the one the player drives, and the trailers.
/// Owns the physics stepping: vehicle forces, one Jolt step, pose snapshots.
/// </summary>
public sealed partial class VehicleFleet
{
    /// <summary>Vehicles face +Z when parked: half a turn from vehicle space's -Z forward.</summary>
    public static readonly Quaternion ParkedRotation = Quaternion.CreateFromAxisAngle(Vector3.UnitY, MathF.PI);

    private const float SpawnLift = 0.05f; // Meters above the ground: settles onto its springs.

    /// <summary>Drop height of <see cref="Recover"/>, meters.</summary>
    public const float RecoverHeight = 1.5f;

    private const float QuietTime = 2f; // s

    /// <summary>Default of <see cref="MaxLitVehicles"/>.</summary>
    public const int DefaultMaxLitVehicles = 4;

    private readonly Vehicle[] _all; // The motor vehicles, the cycles, then the trailers.
    private readonly bool[] _kept; // Per vehicle, during a reset: left where it is.
    private readonly int _wheeled; // The first of them, not on tracks.
    private readonly int _motorized;
    private readonly int _drivable; // With the cycles.
    private readonly TrailerCoupler _coupler = new();
    private readonly Vehicle[] _decks; // The trailers that carry vehicles.
    private readonly PhysicsWorld _world;
    private long _lightSwitches; // Stamps Vehicle.HeadlightsSince: larger is newer.
    private int _maxLitVehicles = DefaultMaxLitVehicles;

    /// <param name="definitions">In parking order: see <see cref="ParkingOrder"/>.</param>
    /// <param name="groundHeight">Terrain height at a world XZ position.</param>
    /// <param name="trailers">In parking order too, in their own row.</param>
    /// <param name="cycles">Driven like the vehicles, and after them; in their own row.</param>
    /// <param name="tracked">Between the two, in their own row too.</param>
    public VehicleFleet(PhysicsWorld world, ReadOnlySpan<VehicleDefinition> definitions, ParkingLayout parking, Func<float, float, float> groundHeight, ReadOnlySpan<VehicleDefinition> trailers = default, ParkingLayout? trailerParking = null,
        ReadOnlySpan<VehicleDefinition> cycles = default, ParkingLayout? cycleParking = null, ReadOnlySpan<VehicleDefinition> tracked = default, ParkingLayout? trackedParking = null)
    {
        _world = world;
        Parking = parking;
        TrailerParking = trailerParking;
        GroundHeight = groundHeight;
        CycleParking = cycleParking;
        TrackedParking = trackedParking;
        _wheeled = definitions.Length;
        _motorized = definitions.Length + tracked.Length;
        _drivable = _motorized + cycles.Length;
        _all = new Vehicle[_drivable + trailers.Length];
        for (var i = 0; i < _all.Length; i++)
        {
            var definition = i < _wheeled ? definitions[i] : i < _motorized ? tracked[i - _wheeled] : i < _drivable ? cycles[i - _motorized] : trailers[i - _drivable];
            _all[i] = new Vehicle(definition, world, ParkedPosition(i, definition), ParkedRotation);
        }

        _safePoses = new SafePose[_all.Length];
        _kept = new bool[_all.Length];
        _decks = Array.FindAll(_all, v => v.HasDeck);
    }

    public ParkingLayout Parking { get; }

    /// <summary>The trailers' row; null without any.</summary>
    public ParkingLayout? TrailerParking { get; }

    /// <summary>The cycles' row; null without any.</summary>
    public ParkingLayout? CycleParking { get; }

    /// <summary>The row of the vehicles on tracks; null without any.</summary>
    public ParkingLayout? TrackedParking { get; }

    public Func<float, float, float> GroundHeight { get; set; }

    /// <summary>Those that can be driven: the motor vehicles, then the <see cref="Cycles"/>.</summary>
    public ReadOnlySpan<Vehicle> Vehicles => _all.AsSpan(0, _drivable);

    /// <summary>Those on tracks, when they were given apart.</summary>
    public ReadOnlySpan<Vehicle> Tracked => _all.AsSpan(_wheeled, _motorized - _wheeled);

    public ReadOnlySpan<Vehicle> Cycles => _all.AsSpan(_motorized, _drivable - _motorized);

    public ReadOnlySpan<Vehicle> Trailers => _all.AsSpan(_drivable);

    /// <summary><see cref="Vehicles"/>, then <see cref="Trailers"/>.</summary>
    public ReadOnlySpan<Vehicle> All => _all;

    public int ActiveIndex { get; private set; }

    public Vehicle Active => _all[ActiveIndex];

    /// <summary>True while the player drives <see cref="Active"/>; otherwise every vehicle is frozen.</summary>
    public bool Driving { get; private set; }

    /// <summary>The trailer <see cref="Active"/> can attach now; null when there is none, or nobody drives it.</summary>
    public Vehicle? TrailerInReach => Driving ? _coupler.FindTrailer(Active, Trailers) : null;

    /// <summary>The trailer <see cref="Active"/> could attach if it stopped where it is; null when there is none, or nobody drives it.</summary>
    public Vehicle? TrailerNearby => Driving ? _coupler.FindNearby(Active, Trailers) : null;

    /// <summary>The trailer <see cref="Active"/> has backed up to but has no hitch for; null when there is none, or nobody drives it.</summary>
    public Vehicle? TrailerIncompatible => Driving ? _coupler.FindIncompatible(Active, Trailers) : null;

    /// <summary>The trailer <see cref="Active"/> has backed up to but cannot attach over the goods in its bed; null when there is none, or nobody drives it.</summary>
    public Vehicle? TrailerBlocked => Driving ? _coupler.FindBlocked(Active, Trailers) : null;

    /// <summary><see cref="Active"/> can let its trailer go now.</summary>
    public bool CanDetachTrailer => Driving && _coupler.CanDetach(Active);

    /// <summary>A trailer is on its way to the hitch of <see cref="Active"/>.</summary>
    public bool AttachingTrailer => _coupler.IsAttaching(Active);

    /// <summary>The trailer of <see cref="Active"/> puts its legs down before it is let go.</summary>
    public bool DetachingTrailer => _coupler.IsDetaching(Active);

    /// <summary>Of either, 0..1.</summary>
    public float TrailerProgress => _coupler.Progress(Active);

    /// <summary>Detaches the trailer of <see cref="Active"/>, or attaches the one in reach. False when neither can be done now.</summary>
    public bool ToggleTrailer()
    {
        if (!CanDetachTrailer)
        {
            return Driving && _coupler.Attach(Active, Trailers);
        }

        return _coupler.Detach(Active);
    }

    /// <summary>
    /// The trailer the driver of <see cref="Active"/> can load: the one it tows, or the one it stands on, strapped or not; null when there is
    /// none that carries vehicles, or nobody drives.
    /// </summary>
    public Vehicle? DeckInCharge => !Driving ? null : Active.StrappedTo?.Bearer ?? (Active.Trailer is { HasDeck: true } trailer ? trailer : DeckUnder(Active));

    /// <summary>The trailer whose floor or ramps a vehicle stands on; null for none.</summary>
    public Vehicle? DeckUnder(Vehicle vehicle)
    {
        var carrier = vehicle.RidesOn;
        foreach (var deck in _decks)
        {
            if (carrier != null && deck.Body == carrier)
            {
                return deck;
            }
        }

        return null;
    }

    /// <summary>The nearest trailer that carries vehicles within <paramref name="range"/> metres of someone standing there; null when there is none.</summary>
    public Vehicle? FindDeck(Vector3 point, float range)
    {
        Vehicle? best = null;
        var nearest = float.MaxValue;
        foreach (var deck in _decks)
        {
            var distance = Vector3.DistanceSquared(deck.Body.CenterOfMass, point);
            if (deck.StrappedTo == null && distance < nearest && (deck.IsWithin(range, point) || deck.IsRampWithin(range, point)))
            {
                nearest = distance;
                best = deck;
            }
        }

        return best;
    }

    public bool CanMoveNeckRamps(Vehicle trailer) => DeckLoader.CanMoveNeckRamps(trailer, _all);

    /// <summary>Folds the ramps between a trailer's floor and its neck, or puts them back. False when they cannot move now.</summary>
    public bool ToggleNeckRamps(Vehicle trailer) => DeckLoader.ToggleNeckRamps(trailer, _all);

    public bool CanMoveRamps(Vehicle trailer) => DeckLoader.CanMoveRamps(trailer, _all);

    /// <summary>Puts the ramps of a trailer down, or away. False when they cannot move now.</summary>
    public bool ToggleRamps(Vehicle trailer) => DeckLoader.ToggleRamps(trailer, _all);

    /// <summary>Whether what stands loose on a trailer's floor can be strapped, or why not.</summary>
    public StrapVerdict CanStrap(Vehicle trailer) => DeckLoader.CanStrap(trailer, _all);

    /// <summary><see cref="ToggleStraps"/> would do something: strap what is loose on the floor, else let the loads go.</summary>
    public bool CanToggleStraps(Vehicle trailer) => CanStrap(trailer) == StrapVerdict.Ready || DeckLoader.CanUnstrap(trailer);

    /// <summary>
    /// Straps everything loose on a trailer's floor (then says <see cref="StrapVerdict.Ready"/>), or when there is nothing to strap, lets its loads go.
    /// Otherwise says why nothing was done. Allocates.
    /// </summary>
    public StrapVerdict ToggleStraps(Vehicle trailer)
    {
        var verdict = CanStrap(trailer);
        if (verdict == StrapVerdict.Ready)
        {
            foreach (var vehicle in _all)
            {
                if (vehicle != trailer && vehicle.RidesOn == trailer.Body)
                {
                    ReleaseCables(vehicle); // The straps hold it now.
                }
            }

            DeckLoader.Strap(trailer, _all);
            trailer.NoteLoadChange();
            KeepDriver();
            return verdict;
        }

        if (DeckLoader.CanUnstrap(trailer))
        {
            DeckLoader.UnstrapAll(trailer);
            KeepDriver();
        }

        return verdict;

        // Whoever sits in a load stays at its wheel.
        void KeepDriver()
        {
            if (Driving)
            {
                Active.Unfreeze();
            }
        }
    }

    /// <summary>
    /// Light budget: at most this many vehicles with their headlamps on. Switching on one more
    /// switches off the one lit the longest ago.
    /// </summary>
    public int MaxLitVehicles
    {
        get => _maxLitVehicles;
        set
        {
            _maxLitVehicles = Math.Max(value, 0);
            EnforceLightBudget();
        }
    }

    /// <summary>Lightest first; ties by id, so the order is stable.</summary>
    public static VehicleDefinition[] ParkingOrder(IEnumerable<VehicleDefinition> definitions) =>
        [.. definitions.OrderBy(d => d.Mass).ThenBy(d => d.Id, StringComparer.Ordinal)];

    /// <summary>
    /// Makes another vehicle the active one. The previous one is frozen (see <see cref="Vehicle.Freeze"/>);
    /// while <see cref="Driving"/>, the new one takes the driver.
    /// </summary>
    public void Select(int index)
    {
        index = ((index % _drivable) + _drivable) % _drivable;
        if (index == ActiveIndex)
        {
            return;
        }

        Active.Freeze();
        ActiveIndex = index;
        if (Driving)
        {
            Active.Unfreeze();
        }
    }

    /// <summary>The player takes the wheel of <see cref="Active"/>.</summary>
    public void Enter()
    {
        Driving = true;
        Active.Unfreeze();
    }

    /// <summary>The player leaves <see cref="Active"/>, which freezes: handbrake on, engine off, lights unchanged.</summary>
    public void Leave()
    {
        if (Driving)
        {
            Driving = false;
            Active.Freeze();
        }
    }

    /// <summary>Switches a vehicle's headlamps; switching on may switch off the oldest lit vehicle (<see cref="MaxLitVehicles"/>).</summary>
    public void SetHeadlights(Vehicle vehicle, bool on)
    {
        if (vehicle.HeadlightsOn == on)
        {
            return;
        }

        vehicle.HeadlightsOn = on;
        if (on)
        {
            vehicle.HeadlightsSince = ++_lightSwitches;
            EnforceLightBudget();
        }
    }

    public void ToggleHeadlights(Vehicle vehicle) => SetHeadlights(vehicle, !vehicle.HeadlightsOn);

    /// <summary>Vehicles with their headlamps on.</summary>
    public int LitCount
    {
        get
        {
            var count = 0;
            foreach (var vehicle in Vehicles)
            {
                count += vehicle.HeadlightsOn ? 1 : 0;
            }

            return count;
        }
    }

    public void SelectNext(int step) => Select(ActiveIndex + step);

    public int IndexOf(string id)
    {
        for (var i = 0; i < _drivable; i++)
        {
            if (_all[i].Definition.Id == id)
            {
                return i;
            }
        }

        return -1;
    }

    /// <summary>Feet of whoever walks about, world space: doors do not close on them. Null for nobody.</summary>
    public Vector3? Walker { get; set; }

    /// <summary>True once no vehicle nor trailer moves.</summary>
    public bool AllAsleep
    {
        get
        {
            foreach (var vehicle in _all)
            {
                if (vehicle.Body.IsActive)
                {
                    return false;
                }
            }

            return true;
        }
    }

    /// <summary>One fixed step: rescues, cables, vehicle forces, physics, pose snapshots.</summary>
    public void Tick(float dt)
    {
        WatchFalls(dt);
        PrepareDecks(dt);
        foreach (var bar in TowBars)
        {
            bar.Settle(dt);
        }

        WinchSystem.Step(_world, _all, Driving ? Active : null, dt);
        _coupler.Step(_world, dt);
        foreach (var vehicle in _all) // Trailers last: they follow what tows them.
        {
            vehicle.Step(_world, dt);
        }

        _world.Step(dt);
        foreach (var bar in TowBars)
        {
            bar.Measure(dt);
        }

        foreach (var vehicle in _all)
        {
            vehicle.EndStep();
            vehicle.StepInterior(dt, Walker);
        }
    }

    /// <summary>
    /// Floors go where their trailers are, and the vehicles close to one look for it under their wheels; the others cost no
    /// more than without any.
    /// </summary>
    private void PrepareDecks(float dt)
    {
        const float Margin = 1f;
        if (_decks.Length == 0)
        {
            return;
        }

        foreach (var deck in _decks)
        {
            deck.PlacePlatforms();
        }

        foreach (var vehicle in _all)
        {
            if (vehicle.StrappedTo != null)
            {
                continue;
            }

            var near = false;
            var length = MathF.Max(vehicle.Definition.Chassis.Length, vehicle.Definition.OverallLength) * 0.5f;
            foreach (var deck in _decks)
            {
                var d = deck.Definition;
                var reach = (d.Chassis.Length * 0.5f) + d.Trailer!.Deck!.Ramps.Length + length + Margin;
                near |= deck != vehicle && deck != vehicle.Trailer && Vector3.DistanceSquared(deck.BodyCenter, vehicle.BodyCenter) < reach * reach;
            }

            vehicle.Scope = new GroundScope(near, vehicle.Body, vehicle.Trailer?.Body);
            if (near && vehicle.RidesOn is { } carrier)
            {
                vehicle.StirWith(carrier);
            }
        }

        foreach (var deck in _decks)
        {
            if (!deck.Body.IsActive)
            {
                continue;
            }

            var origin = deck.Body.Position;
            var up = Vector3.Transform(Vector3.UnitY, deck.Body.Rotation);
            var forward = Vector3.Transform(-Vector3.UnitZ, deck.Body.Rotation);
            var (weight, moment) = (0f, 0f);
            foreach (var vehicle in _all)
            {
                if (vehicle != deck && vehicle.StrappedTo == null && vehicle.Scope.Platforms)
                {
                    var on = vehicle.WeightOn(deck.Body, origin, up, forward);
                    weight += on.Weight;
                    moment += on.Moment;
                }
            }

            deck.LevelForRide(weight, moment, dt);
            if (deck.SeeksRampLimits)
            {
                deck.ClearRampLimits();
                foreach (var vehicle in _all)
                {
                    if (vehicle != deck && (vehicle.Bearer == deck || vehicle.RidesOn == deck.Body))
                    {
                        deck.LimitRamps(vehicle);
                    }
                }
            }

            RestTogether(deck, dt);
        }
    }

    /// <summary>
    /// A vehicle left hanging off a floor and the trailer under it nudge each other for ever. Once all that is parked there, tow
    /// included, has been all but still for <see cref="QuietTime"/>, it goes to sleep as one.
    /// </summary>
    private void RestTogether(Vehicle deck, float dt)
    {
        var quiet = deck.IsQuiet && deck.TowedBy is null or { IsQuiet: true };
        foreach (var vehicle in _all)
        {
            quiet &= !IsAgainst(vehicle, deck) || !vehicle.Body.IsActive || vehicle.IsQuiet;
        }

        deck.QuietFor = quiet ? deck.QuietFor + dt : 0f;
        if (deck.QuietFor < QuietTime)
        {
            return;
        }

        deck.QuietFor = 0f;
        foreach (var vehicle in _all)
        {
            if (vehicle == deck || vehicle == deck.TowedBy || IsAgainst(vehicle, deck))
            {
                vehicle.Sleep();
            }
        }

        static bool IsAgainst(Vehicle vehicle, Vehicle deck) => vehicle != deck && vehicle.StrappedTo == null && vehicle.Scope.Platforms && vehicle.IsWithin(0.5f, deck);
    }

    /// <summary>Unhooks the vehicle's own cables, those of others hooked to it, and its tow bar. Moving a vehicle by hand does it first.</summary>
    public void ReleaseCables(Vehicle vehicle)
    {
        WinchSystem.Release(_all, vehicle);
        DetachTowBar(vehicle);
    }

    /// <summary>Moves a vehicle, and its trailer straight behind it, still attached.</summary>
    private void Move(Vehicle vehicle, Vector3 position, Quaternion rotation, float lift, bool drop)
    {
        DeckLoader.Unstrap(vehicle);
        ReleaseCables(vehicle);
        if (_coupler.IsAttaching(vehicle) || _coupler.IsDetaching(vehicle))
        {
            _coupler.Cancel(_world);
        }

        if (vehicle.Trailer is { } trailer)
        {
            ReleaseCables(trailer);
            TrailerCoupler.PlaceBehind(vehicle, ref position, rotation, GroundHeight, lift, out var behind, out var tilted);
            Put(trailer, behind, tilted, drop);
            vehicle.ResetJoint();
        }

        Put(vehicle, position, rotation, drop);

        static void Put(Vehicle moved, Vector3 at, Quaternion facing, bool drop)
        {
            if (drop)
            {
                moved.Drop(at, facing);
            }
            else
            {
                moved.Teleport(at, facing);
            }
        }
    }

    /// <summary>Every trailer unloaded and detached, those on their way to a hitch too.</summary>
    private void DetachAll()
    {
        _coupler.Cancel(_world);
        foreach (var deck in _decks)
        {
            DeckLoader.UnstrapAll(deck);
        }

        foreach (var vehicle in Vehicles)
        {
            vehicle.Detach(_world);
        }
    }

    /// <summary>Recovery: puts a vehicle, with its trailer, back on its wheels, <see cref="RecoverHeight"/> above the ground where it is, same heading; off the map, it comes back onto it. The driver can shift it while it falls (<see cref="Vehicle.Drop"/>).</summary>
    public void Recover(Vehicle vehicle)
    {
        var bearer = vehicle.Bearer; // Strapped, it stays so: what carries it is put back on its wheels.
        vehicle = bearer.TowedBy ?? bearer;
        var position = vehicle.Body.Position;
        if (Bounds is { } bounds && !bounds.Contains(new Vector2(position.X, position.Z)))
        {
            Rescue(vehicle, bounds);
            return;
        }

        var forward = Vector3.Transform(-Vector3.UnitZ, vehicle.Body.Rotation);
        var yaw = MathF.Atan2(-forward.X, -forward.Z); // About +Y, 0 facing -Z.
        position.Y = GroundHeight(position.X, position.Z) + RecoverHeight;
        Move(vehicle, position, Quaternion.CreateFromAxisAngle(Vector3.UnitY, yaw), RecoverHeight, drop: true);
    }

    /// <summary>
    /// Puts <paramref name="vehicle"/> at rest on the ground at <paramref name="xz"/>, facing
    /// <paramref name="heading"/> (unit XZ direction), its trailer behind it. Engine and lights stay as they are.
    /// </summary>
    public void Place(Vehicle vehicle, Vector2 xz, Vector2 heading)
    {
        var yaw = MathF.Atan2(-heading.X, -heading.Y); // About +Y, 0 facing -Z.
        var position = new Vector3(xz.X, GroundHeight(xz.X, xz.Y) + SpawnLift, xz.Y);
        Move(vehicle, position, Quaternion.CreateFromAxisAngle(Vector3.UnitY, yaw), SpawnLift, drop: false);
    }

    /// <summary>Puts every vehicle and trailer back in its slot, at rest.</summary>
    public void ResetToParking()
    {
        DetachAll();
        ForgetSafePoses();
        for (var i = 0; i < _all.Length; i++)
        {
            ReleaseCables(_all[i]);
            _all[i].Straighten();
            _all[i].Teleport(ParkedPosition(i, _all[i].Definition), ParkedRotation);
        }
    }

    /// <summary>
    /// Initial state: every vehicle in its slot, frozen, engine and lights off; <paramref name="activeIndex"/>
    /// active. <see cref="Driving"/> is kept: the active vehicle takes the driver again.
    /// </summary>
    /// <param name="keepUntouched">
    /// True: vehicles still parked as they were left are not put back, nor woken. Waking the whole fleet costs many times a normal step until it has settled.
    /// </param>
    public void Reset(int activeIndex, bool keepUntouched = false)
    {
        for (var i = 0; i < _all.Length; i++)
        {
            _kept[i] = keepUntouched && _all[i].IsUntouched; // Before anything is let go, which may move them.
        }

        DetachAll();
        ForgetSafePoses();
        for (var i = 0; i < _all.Length; i++)
        {
            ReleaseCables(_all[i]);
            if (_kept[i])
            {
                _all[i].ResetFittings();
                continue;
            }

            _all[i].ResetState(ParkedPosition(i, _all[i].Definition), ParkedRotation);
        }

        ActiveIndex = ((activeIndex % _drivable) + _drivable) % _drivable;
        if (Driving)
        {
            Active.Unfreeze();
        }
    }

    private void EnforceLightBudget()
    {
        var lit = LitCount;
        while (lit > _maxLitVehicles)
        {
            Vehicle? oldest = null;
            foreach (var vehicle in Vehicles)
            {
                if (vehicle.HeadlightsOn && (oldest == null || vehicle.HeadlightsSince < oldest.HeadlightsSince))
                {
                    oldest = vehicle;
                }
            }

            oldest!.HeadlightsOn = false;
            lit--;
        }
    }

    /// <summary>The middle of its length, drawbar included, on the middle of the slot: its origin is between its axles, which may be far from it.</summary>
    private Vector3 ParkedPosition(int slot, VehicleDefinition definition)
    {
        var middle = definition.MiddleForward;
        var row = slot < _wheeled ? Parking.SlotCenters[slot]
            : slot < _motorized ? TrackedParking!.SlotCenters[slot - _wheeled]
            : slot < _drivable ? CycleParking!.SlotCenters[slot - _motorized]
            : TrailerParking!.SlotCenters[slot - _drivable];
        var c = row - new Vector2(0f, middle);
        return new Vector3(c.X, GroundHeight(c.X, c.Y) + SpawnLift, c.Y);
    }
}

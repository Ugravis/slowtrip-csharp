using System.Numerics;
using Hexa.NET.ImGui;
using Slowtrip.App.Input;
using Slowtrip.App.Localization;
using Slowtrip.App.Vehicles;
using Slowtrip.Gameplay.Characters;
using Slowtrip.Gameplay.Geometry;
using Slowtrip.Gameplay.Interaction;
using Slowtrip.Physics;
using Slowtrip.Render;
using Slowtrip.Render.Lighting;
using Slowtrip.Render.Props;
using Slowtrip.Render.Terrain;
using Slowtrip.Render.Text;
using Slowtrip.Render.Vehicles;
using Slowtrip.Sim;
using Slowtrip.Sim.Anchors;
using Slowtrip.Sim.Cargo;
using Slowtrip.Sim.Courses;
using Slowtrip.Sim.Interactables;
using Slowtrip.Sim.Terrain;
using Slowtrip.Vehicles;
using Slowtrip.Vehicles.Definitions;
using Slowtrip.Vehicles.Interiors;
using Slowtrip.Vehicles.Parking;
using Slowtrip.Vehicles.Refueling;
using Slowtrip.Vehicles.Simulation;

namespace Slowtrip.App;

/// <summary>What the use key (E) does at the wheel, by priority: the first possible one is selected.</summary>
public enum VehicleAction
{
    AttachTrailer,
    Refuel,
    Repair,
    LoadCargo,
}

/// <summary>
/// One loaded map: its simulation state (terrain, physics, vehicles, the player on foot) and its GPU resources.
/// Only the shown map has one: leaving a map disposes of it, and coming back starts it over.
/// </summary>
public sealed class MapSession : IDisposable
{
    private const float LabGridSpacing = 1f;
    private const float MannequinInset = 1f; // Meters behind the spawn's front edge.
    private const float SlotMargin = 0.5f; // Around the largest vehicle, per side.
    private const float SlotWidth = 4.5f; // The same in every row but the two-wheelers': just enough for the excavator to turn its body beside its neighbours.
    private const float SpawnBorder = 2f; // Flat ground around the parking row.
    private const float TrailerRowGap = 15f; // From the vehicles' row back to the trailers': room to reverse to one.
    private const float TrackedRowGap = TrailerRowGap; // From the trailers' row back to that of the vehicles on tracks...
    private const float CycleRowGap = TrailerRowGap; // ...and from there back to the cycles'.
    private const float MannequinSpace = 4f; // Flat ground ahead of the parking row, for the mannequin.
    private const float LabelLift = 1.1f; // Sign centre above the tallest vehicle's roof.
    private const float LabelTextHeight = 0.2f;
    private const float LabelSideMargin = 0.15f; // Between the signs of neighbouring slots.
    private const float ExitClearance = 0.45f; // Feet beside the driver's door: an opened door's width, about.
    private const float ProbeHeadroom = 50f; // Ground rays start this far above the highest terrain.
    private const float ConeHeight = 0.7f;
    private const int ConeSegments = 12;
    private const float PaintTextAlpha = 0.9f; // Painted text, a little see-through.

    // Traffic cone: one box for its shape, 3 kg, centre of mass low.
    private static readonly DynamicBodyDesc ConeBody = new(
        [new ColliderBox(new Vector3(0f, ConeHeight * 0.5f, 0f), new Vector3(0.15f, ConeHeight * 0.5f, 0.15f))],
        [],
        new Vector3(0f, 0.2f, 0f), 3f, new Vector3(0.3f, ConeHeight, 0.3f), 0.8f);

    /// <summary>Fuel pump of the Lab map, from the spawn's centre: far on the right (-X) of the parked vehicles, clear of the lanes and skid pad.</summary>
    private static readonly Vector2 PumpOffset = new(-70f, -15f);

    /// <summary>Repair station, past the fuel pump on the way to the lanes: its bay carries on from the pump's near lane.</summary>
    private static readonly Vector2 RepairOffset = new(-70f, 8f);

    /// <summary>The Lab's supply depot and base camp, and the road between them; null elsewhere.</summary>
    private readonly SupplyRoute? _supplyRoute;

    private const int LongestText = 64; // Bytes of a localized ground text.

    private static readonly (FuelStationText Place, TextId Words)[] StationTexts =
    [
        (FuelStationText.Name, TextId.FuelStation),
        (FuelStationText.FillerRight, TextId.FuelStationFillerRight),
        (FuelStationText.FillerLeft, TextId.FuelStationFillerLeft),
    ];

    private readonly Vector2[] _footprints;
    private readonly Vector2[] _trailerFootprints;
    private readonly Vector2[] _cycleFootprints;
    private readonly Vector2[] _trackedFootprints;
    private readonly Vector2 _parkingSize;
    private readonly Vector2 _trailerParkingSize;
    private readonly Vector2 _cycleParkingSize;
    private readonly Vector2 _trackedParkingSize;
    private readonly VehicleCatalog _catalog;
    private readonly Vector3[] _labelAnchors; // In the order of the fleet.
    private readonly float _labelLift;
    private readonly float _trailerLabelLift;
    private readonly float _cycleLabelLift;
    private readonly float _trackedLabelLift;
    private readonly OrientedBox[] _boxes; // The vehicles', the trailers', then those of each interactable.
    private readonly int[] _boxOwners; // Fleet index, for each of the vehicles'.
    private readonly int _vehicleBoxCount;
    private readonly ColliderBox[] _targets; // Of the interior last asked for.
    private readonly OrientedBox[] _targetBoxes;
    private readonly int[] _targetOwners;
    private float _carriedYaw;
    private bool _fell;
    private Vector3 _roomPosition; // Of the vehicle the player is inside, at the last step.
    private Quaternion _roomRotation = Quaternion.Identity;
    private readonly int _movingBoxCount; // With the trailers'.
    private readonly Interactable[] _interactables = []; // Lab map only: the World holds nothing but the spawn.
    private readonly CargoSite?[] _cargoSites = []; // Per interactable: its goods, null for those without.
    private readonly CourseMesh? _roadPaint;
    private readonly int[] _interactableBox = []; // First of each interactable's in _boxes.
    private readonly CourseMesh[] _stationPaint = [];
    private readonly Func<float, float, float> _groundHeight; // Cached: a method group allocates a delegate per use.
    private int _fixedVertices; // Prop vertices before the cones.
    private bool _conesMoved = true; // Cone meshes need a rebuild.
    private int _paintedLanguage = -1; // Language of the ground text, -1 before it is painted.

    public MapSession(GpuContext gpu, in TerrainSettings settings, VehicleCatalog catalog)
    {
        var definitions = catalog.Definitions;
        var trailers = catalog.Trailers;
        var cycles = catalog.Cycles;
        var tracked = catalog.Tracked;
        _footprints = Array.ConvertAll(definitions, Footprint);
        _trailerFootprints = Array.ConvertAll(trailers, Footprint);
        _cycleFootprints = Array.ConvertAll(cycles, Footprint);
        _trackedFootprints = Array.ConvertAll(tracked, Footprint);
        _catalog = catalog;
        _labelAnchors = new Vector3[definitions.Length + tracked.Length + cycles.Length + trailers.Length];
        _labelLift = definitions.Max(d => d.Chassis.OverallHeight) + LabelLift;
        _trailerLabelLift = trailers.Max(d => d.Chassis.OverallHeight) + LabelLift;
        _cycleLabelLift = cycles.Max(d => d.Chassis.OverallHeight) + LabelLift;
        _trackedLabelLift = tracked.Max(d => d.Chassis.OverallHeight) + LabelLift;
        _parkingSize = ParkingLayout.Measure(_footprints, SlotMargin);
        _trailerParkingSize = ParkingLayout.Measure(_trailerFootprints, SlotMargin);
        _cycleParkingSize = ParkingLayout.Measure(_cycleFootprints, SlotMargin);
        _trackedParkingSize = ParkingLayout.Measure(_trackedFootprints, SlotMargin);
        Map = new MapInstance(WithParking(settings));
        Physics = new PhysicsWorld();
        if (Map.Kind == MapKind.Lab)
        {
            Course = LabCourse.Build(Map.Spawn, TerrainSettings.LabGroundHeight);
            var homes = new Vector3[Course.Cones.Count];
            for (var i = 0; i < homes.Length; i++)
            {
                homes[i] = Course.Cones[i];
            }

            Cones = new PropBodies(Physics, ConeBody, homes);
            _supplyRoute = new SupplyRoute(OnLab(SupplyRoute.LabOffset), -Vector2.UnitX);
            _interactables = [FuelStation.Create(OnLab(PumpOffset), Vector2.UnitX), RepairStation.Create(OnLab(RepairOffset), Vector2.UnitX), // Used from the spawn's side.
                _supplyRoute.Depot, _supplyRoute.Camp];
            _cargoSites = Array.ConvertAll(_interactables, s => s.Kind switch
            {
                InteractableKind.SupplyDepot => new CargoSite(CargoSiteDefinition.Depot),
                InteractableKind.BaseCamp => new CargoSite(CargoSiteDefinition.Camp),
                _ => null,
            });
            _interactableBox = new int[_interactables.Length];
            _stationPaint = Array.ConvertAll(_interactables, s => InteractableShape.BuildPaint(s, grid: true));
            _roadPaint = _supplyRoute.BuildPaint(grid: true);
        }

        BuildStatics();

        // Obstacles stand on the terrain: where there are some, the ground is found by a ray.
        _groundHeight = Course != null ? ProbeGround : Terrain.SampleHeight;
        Fleet = new VehicleFleet(Physics, definitions, ParkingLayout.Create(_footprints, ParkingCenter(), SlotMargin), _groundHeight,
            trailers, ParkingLayout.Create(_trailerFootprints, TrailerParkingCenter(), SlotMargin),
            cycles, ParkingLayout.Create(_cycleFootprints, CycleParkingCenter(), SlotMargin),
            tracked, ParkingLayout.Create(_trackedFootprints, TrackedParkingCenter(), SlotMargin));
        Fleet.MaxLitVehicles = (SceneLights.MaxSpots - 1) / 2; // Two headlamps each, and the flashlight.
        StartVehicleIndex = Math.Max(Fleet.IndexOf(VehicleCatalog.StartVehicleId), 0);
        Fleet.Select(StartVehicleIndex);
        var boxCount = 0;
        foreach (var vehicle in Fleet.Vehicles)
        {
            boxCount += vehicle.WalkColliders.Length;
            vehicle.TracksAtFirst = Map.Kind == MapKind.Lab; // The showcase.
            vehicle.FitTracks(vehicle.TracksAtFirst);
        }

        _vehicleBoxCount = boxCount;
        _boxOwners = new int[boxCount];
        foreach (var trailer in Fleet.Trailers)
        {
            boxCount += trailer.WalkColliders.Length + trailer.WalkwayCount;
        }

        _movingBoxCount = boxCount;
        for (var i = 0; i < _interactables.Length; i++)
        {
            _interactableBox[i] = boxCount;
            boxCount += InteractableShape.Boxes(_interactables[i].Kind).Length;
        }

        _boxes = new OrientedBox[boxCount];
        for (int v = 0, b = 0; v < Fleet.Vehicles.Length; v++)
        {
            for (var c = 0; c < Fleet.Vehicles[v].WalkColliders.Length; c++)
            {
                _boxOwners[b++] = v;
            }
        }

        var targets = 0;
        foreach (var vehicle in Fleet.All)
        {
            targets = Math.Max(targets, vehicle.Interior?.MostTargets ?? 0);
        }

        _targets = new ColliderBox[targets];
        _targetBoxes = new OrientedBox[targets];
        _targetOwners = new int[targets];
        Pedestrian = new Pedestrian(new PedestrianSettings { Height = MannequinMesh.Height });
        SetBounds();

        TerrainRenderer = new TerrainRenderer(gpu, Map.Terrain);
        var coneVertices = (Cones?.Bodies.Length ?? 0) * PropMeshBuilder.ConeVertexCount(ConeSegments);
        PropRenderer = new PropRenderer(gpu, MannequinMesh.VertexCount + ((trailers.Length + cycles.Length + tracked.Length + 9) * PropMeshBuilder.BoxVertexCount) + _interactables.Sum(s => InteractableMesh.SolidVertices(s.Kind)) + _stationPaint.Sum(p => p.Indices.Length) + (_roadPaint?.Indices.Length ?? 0) + coneVertices);
        if (_interactables.Length > 0)
        {
            ShellRenderer = new PropRenderer(gpu, _interactables.Sum(s => InteractableMesh.ShellVertices(s.Kind)), translucent: true);
        }

        if (Course != null)
        {
            CourseRenderer = CreateCourseRenderer(gpu, Course);
            GroundText = new LabelRenderer(gpu, GlyphBudget(Course) + (_interactables.Length * StationTexts.Length * LongestText));
        }

        VehicleRenderer = new VehicleDevRenderer(gpu);
        SyncWithMap();
    }

    public MapInstance Map { get; }

    public TerrainMap Terrain => Map.Terrain;

    public PhysicsWorld Physics { get; }

    public VehicleFleet Fleet { get; }

    /// <summary>The player on foot: simulated while <see cref="OnFoot"/>.</summary>
    public Pedestrian Pedestrian { get; }

    /// <summary>True while the player walks; false while they are at the wheel of <see cref="VehicleFleet.Active"/>.</summary>
    public bool OnFoot { get; private set; }

    /// <summary>Boxes of every vehicle that stop people (<see cref="Vehicle.WalkColliders"/>), as of the last step on foot.</summary>
    public ReadOnlySpan<OrientedBox> VehicleBoxes => _boxes.AsSpan(0, _vehicleBoxCount);

    /// <summary>Fleet index of the vehicle each of <see cref="VehicleBoxes"/> belongs to.</summary>
    public ReadOnlySpan<int> VehicleBoxOwners => _boxOwners;

    /// <summary>Boxes of the <see cref="Interactables"/>, and of what stands with them.</summary>
    public ReadOnlySpan<OrientedBox> InteractableBoxes => _boxes.AsSpan(_movingBoxCount);

    /// <summary>What the player can use on the map (Lab map only); empty elsewhere.</summary>
    public ReadOnlySpan<Interactable> Interactables => _interactables;

    /// <summary>Goods at one of the <see cref="Interactables"/>; null where there are none to load or deliver.</summary>
    public CargoSite? CargoSiteOf(int index) => _cargoSites[index];

    /// <summary>Repairs made at a station so far.</summary>
    public int Repairs { get; private set; }

    /// <summary>The player holds the use key: <see cref="SelectedInteractable"/> works.</summary>
    public bool UseHeld { get; set; }

    /// <summary>
    /// Fixed point on a vehicle, for its interaction prompt: the centre of its lower body (first
    /// collider), as of the last step on foot.
    /// </summary>
    public Vector3 VehicleAnchor(int vehicle) => _boxes[_boxOwners.AsSpan().IndexOf(vehicle)].Center;

    /// <summary>Fixed point on an interactable, for its prompt.</summary>
    public Vector3 InteractableAnchor(int index) => _boxes[_interactableBox[index]].Center;

    /// <summary>Vehicle active when the map starts or is reset.</summary>
    public int StartVehicleIndex { get; }

    public TerrainRenderer TerrainRenderer { get; }

    public PropRenderer PropRenderer { get; }

    /// <summary>See-through parts of the <see cref="Interactables"/>, built once; null without any.</summary>
    public PropRenderer? ShellRenderer { get; }

    public VehicleDevRenderer VehicleRenderer { get; }

    /// <summary>Obstacle stations (Lab map only); null elsewhere.</summary>
    public LabCourse? Course { get; }

    /// <summary>Fixed points winches can hook to. Only the <see cref="Course"/> has some: generated maps have no props yet.</summary>
    public ReadOnlySpan<AnchorPoint> Anchors => Course != null ? Course.Anchors : default;

    /// <summary>Traffic cones of the <see cref="Course"/>; null without one.</summary>
    public PropBodies? Cones { get; }

    /// <summary>Collision boxes of each of the <see cref="Cones"/>, in its body space.</summary>
    public static ReadOnlySpan<ColliderBox> ConeColliders => ConeBody.Boxes;

    /// <summary>Static geometry and markings of the <see cref="Course"/>, built once; null without one.</summary>
    public PropRenderer? CourseRenderer { get; }

    /// <summary>Names and values painted on the ground of the <see cref="Course"/>; null without one.</summary>
    public LabelRenderer? GroundText { get; }

    /// <summary>
    /// One step of the vehicles and props alone, before the game starts: they settle on their wheels and fall asleep.
    /// True once they all have.
    /// </summary>
    public bool Settle(float dt)
    {
        Fleet.Tick(dt);
        return Fleet.AllAsleep && Cones is not { AnyActive: true };
    }

    /// <summary>One fixed simulation step: map clock, vehicles, physics, then the player on foot.</summary>
    public void Tick(float dt)
    {
        Map.Tick(dt);
        UseInteractable(dt);
        Fleet.Walker = OnFoot ? Pedestrian.Position : null;
        Fleet.Tick(dt);
        if (Fleet.Driving && Fleet.Active.RiderFell)
        {
            ExitVehicle();
            _fell = true;
        }

        if (OnFoot)
        {
            if (Inside >= 0)
            {
                CarryWith(Fleet.All[Inside].Body);
            }

            UpdateVehicleBoxes();
            Pedestrian.Step(dt, _groundHeight, _boxes);
            Inside = FindInside();
            Pedestrian.KeepLow = Inside >= 0 && Fleet.All[Inside] is var around && around.Definition.Interior!.IsInAlcove(around.ToLocal(Pedestrian.Position));
            NoteRoomPose();
        }
    }

    /// <summary>True once after a two-wheeler threw the player off: they are on foot beside it.</summary>
    public bool TakeFall()
    {
        var fell = _fell;
        _fell = false;
        return fell;
    }

    /// <summary>Index in <see cref="VehicleFleet.All"/> of the vehicle or trailer whose interior the player walks in, -1 for none.</summary>
    public int Inside { get; private set; } = -1;

    /// <summary>How far that vehicle has turned with the player in it since this was last read, radians: their view turns with it.</summary>
    public float TakeCarriedYaw()
    {
        var yaw = _carriedYaw;
        _carriedYaw = 0f;
        return yaw;
    }

    /// <summary>
    /// What the player on foot can point at on the doors and in the interior of <paramref name="index"/> in <see cref="VehicleFleet.All"/>, world space, as of
    /// the last step; empty without an interior. Valid until the next call.
    /// </summary>
    /// <param name="owners">For each box, to give <see cref="Slowtrip.Vehicles.Interiors.VehicleInterior.UseOf"/>.</param>
    /// <param name="background">First of those that only count when nothing before them is pointed at.</param>
    public ReadOnlySpan<OrientedBox> InteriorTargets(int index, Vector3 eye, out ReadOnlySpan<int> owners, out int background)
    {
        owners = default;
        background = 0;
        if (index < 0 || Fleet.All[index] is not { Interior: { } interior } vehicle)
        {
            return default;
        }

        var count = interior.Targets(index == Inside ? vehicle.ToLocal(eye) : null, _targets, _targetOwners, out background);
        for (var i = 0; i < count; i++)
        {
            ref readonly var target = ref _targets[i];
            _targetBoxes[i] = OrientedBox.FromBody(vehicle.Body.Position, vehicle.Body.Rotation, target.Center, target.HalfExtents) with { Rotation = vehicle.Body.Rotation * target.Rotation };
        }

        owners = _targetOwners.AsSpan(0, count);
        return _targetBoxes.AsSpan(0, count);
    }

    /// <summary>The driver leaves the wheel for the room behind them; the vehicle freezes. False without an interior.</summary>
    public bool GoToRear() => StandIn(Fleet.Active);

    /// <summary>The player is on foot in the room of a vehicle or a trailer. False without an interior.</summary>
    public bool StandIn(Vehicle vehicle)
    {
        if (vehicle.Definition.Interior is not { } room)
        {
            return false;
        }

        var index = Fleet.All.IndexOf(vehicle);
        PlaceOnFoot(vehicle.Body.Position + Vector3.Transform(new Vector3(room.Standing.Offset, room.Floor, -room.Standing.Forward), vehicle.Body.Rotation));
        Inside = index;
        NoteRoomPose();
        return true;
    }

    /// <summary>The player, in the room of a vehicle or a trailer, climbs into its raised bed. False when <paramref name="use"/> is not about one.</summary>
    public bool ClimbIntoBed(Vehicle vehicle, InteriorUse use)
    {
        if (vehicle.Interior?.ClimbTo(use) is not { } bed)
        {
            return false;
        }

        Pedestrian.Place(vehicle.Body.Position + Vector3.Transform(bed, vehicle.Body.Rotation), low: true);
        return true;
    }

    /// <summary>Index in <see cref="VehicleFleet.All"/> of a trailer people walk in, within <paramref name="range"/> of a point; -1 for none.</summary>
    public int RoomyTrailerNear(Vector3 point, float range)
    {
        var trailers = Fleet.Trailers;
        for (var i = 0; i < trailers.Length; i++)
        {
            if (trailers[i].Interior != null && trailers[i].IsWithin(range, point))
            {
                return Fleet.Vehicles.Length + i;
            }
        }

        return -1;
    }

    private int FindInside()
    {
        if (Inside >= 0 && Fleet.All[Inside].Holds(Pedestrian.Position))
        {
            return Inside;
        }

        for (var i = 0; i < Fleet.All.Length; i++)
        {
            if (Fleet.All[i].Holds(Pedestrian.Position))
            {
                return i;
            }
        }

        return -1;
    }

    private void NoteRoomPose()
    {
        if (Inside >= 0)
        {
            var room = Fleet.All[Inside].Body;
            (_roomPosition, _roomRotation) = (room.Position, room.Rotation);
        }
    }

    /// <summary>The vehicle the player stands in may have moved since the last step, or been put back on its wheels: they go along, and turn with it.</summary>
    private void CarryWith(PhysicsBody room)
    {
        const float Farthest = 5f; // m: farther, it was put elsewhere. They stay.
        var (position, rotation) = (_roomPosition, _roomRotation);
        if (room.Position == position && room.Rotation == rotation)
        {
            return;
        }

        var turn = room.Rotation * Quaternion.Conjugate(rotation);
        var feet = Pedestrian.Position;
        var moved = room.Position + Vector3.Transform(feet - position, turn) - feet;
        if (moved.LengthSquared() > Farthest * Farthest)
        {
            return;
        }

        Pedestrian.Carry(moved);
        var ahead = Vector3.Transform(-Vector3.UnitZ, turn);
        _carriedYaw += MathF.Atan2(-ahead.X, -ahead.Z);
    }

    /// <summary>What the use key can do for the driver now, bits of <see cref="VehicleAction"/>, and which it does.</summary>
    public ActionSelector Actions { get; } = new();

    /// <summary>What the use key does now; null for nothing.</summary>
    public VehicleAction? SelectedAction => Actions.Current >= 0 ? (VehicleAction)Actions.Current : null;

    /// <summary>Looks for what the driver can use where they are. Once a frame, before the steps. Nothing on foot.</summary>
    public void UpdateActions()
    {
        if (OnFoot || !Fleet.Driving)
        {
            Actions.Clear();
            return;
        }

        var possible = Fleet.TrailerNearby != null ? 1u << (int)VehicleAction.AttachTrailer : 0u;
        for (var i = 0; i < _interactables.Length; i++)
        {
            possible |= IsUsable(i) ? 1u << (int)ActionOf(_interactables[i].Kind) : 0u;
        }

        Actions.Update(possible, UseHeld);
    }

    /// <summary>
    /// Index of the interactable the selected action (<see cref="SelectedAction"/>) is for, or -1.
    /// </summary>
    public int SelectedInteractable() => SelectedAction is { } action ? InteractableFor(action) : -1;

    /// <summary>Index of an interactable in range that <paramref name="action"/> is for, or -1.</summary>
    public int InteractableFor(VehicleAction action)
    {
        if (Fleet.Active.IsPedalled)
        {
            return -1; // No tank, damage nor goods.
        }

        for (var i = 0; i < _interactables.Length; i++)
        {
            if (ActionOf(_interactables[i].Kind) == action && IsUsable(i))
            {
                return i;
            }
        }

        return -1;
    }

    /// <summary>In range of the driven vehicle, with damage for repairs; for goods, in range of its trailer will do.</summary>
    public bool IsUsable(int interactable)
    {
        if (OnFoot || !Fleet.Driving)
        {
            return false;
        }

        ref readonly var station = ref _interactables[interactable];
        var vehicle = Fleet.Active;
        var useful = station.Kind != InteractableKind.RepairStation || vehicle.Damage > 0f;
        var within = vehicle.IsWithin(station.Range, station.Position);
        if (_cargoSites[interactable] == null)
        {
            return useful && within;
        }

        return (within && vehicle.TakesGoods)
            || (vehicle.Trailer is { } trailer && trailer.TakesGoods && (within || trailer.IsWithin(station.Range, station.Position)));
    }

    private static VehicleAction ActionOf(InteractableKind kind) => kind switch
    {
        InteractableKind.FuelPump => VehicleAction.Refuel,
        InteractableKind.RepairStation => VehicleAction.Repair,
        _ => VehicleAction.LoadCargo,
    };

    /// <summary>The pump runs by itself, asked for once (<see cref="StartRefuelling"/>), until the tank is full or the vehicle leaves.</summary>
    public bool Refuelling { get; private set; }

    /// <summary>Fills up without the use key held.</summary>
    public void StartRefuelling() => Refuelling = InteractableFor(VehicleAction.Refuel) >= 0;

    /// <summary>At a repair station in range.</summary>
    public void RepairNow()
    {
        if (InteractableFor(VehicleAction.Repair) >= 0)
        {
            Fleet.Active.Repair();
            Repairs++;
        }
    }

    private void UseInteractable(float dt)
    {
        Refuelling &= InteractableFor(VehicleAction.Refuel) >= 0 && Fleet.Active.Fuel < Fleet.Active.Definition.Fuel.Capacity;
        if (Refuelling)
        {
            FuelPump.Fill(Fleet.Active, dt);
            return;
        }

        if (!UseHeld || SelectedInteractable() is not (>= 0 and var index))
        {
            return;
        }

        switch (_interactables[index].Kind)
        {
            case InteractableKind.FuelPump:
                FuelPump.Fill(Fleet.Active, dt);
                break;
            case InteractableKind.RepairStation:
                RepairNow();
                break;
        }
    }

    /// <summary>
    /// The driver gets out of <see cref="VehicleFleet.Active"/>, which freezes (handbrake on, engine off),
    /// and stands on the ground beside the driver's door, whatever the speed.
    /// </summary>
    public void ExitVehicle()
    {
        var vehicle = Fleet.Active;
        Fleet.Leave();
        var rotation = vehicle.Body.Rotation;
        if (vehicle.IsCycle)
        {
            var ahead = Vector3.Transform(-Vector3.UnitZ, rotation);
            rotation = Quaternion.CreateFromAxisAngle(Vector3.UnitY, MathF.Atan2(-ahead.X, -ahead.Z)); // Lying down, its left side may be the sky.
        }

        var feet = vehicle.Body.Position + Vector3.Transform(vehicle.DriverExitPoint(ExitClearance), rotation);
        feet = Pedestrian.KeepIn(feet);
        feet.Y = _groundHeight(feet.X, feet.Z);
        PlaceOnFoot(feet);
    }

    /// <summary>The player takes the wheel of vehicle <paramref name="index"/>.</summary>
    public void EnterVehicle(int index)
    {
        Fleet.Select(index);
        Fleet.Enter();
        OnFoot = false;
        Inside = -1;
    }

    /// <summary>The player stands at <paramref name="feet"/>, falling from there if in the air; any driven vehicle freezes.</summary>
    public void PlaceOnFoot(Vector3 feet)
    {
        Fleet.Leave();
        Pedestrian.Place(feet);
        OnFoot = true;
        Inside = -1;
        _carriedYaw = 0f;
        UpdateVehicleBoxes();
    }

    /// <summary>
    /// In place: chunk versions bump and the terrain remeshes over the next frames; the collision
    /// mesh is rebuilt and every vehicle goes back to its parking slot.
    /// </summary>
    public void Regenerate(in TerrainSettings settings)
    {
        Map.Regenerate(WithParking(settings));
        Physics.ClearStatic();
        BuildStatics();
        SetBounds();
        Fleet.ResetToParking();
        ResetCones();
        if (OnFoot)
        {
            var feet = Pedestrian.Position;
            PlaceOnFoot(feet with { Y = _groundHeight(feet.X, feet.Z) });
        }

        SyncWithMap();
    }

    /// <summary>
    /// Back to the starting state: vehicles parked and empty, engines and lights off, sites with their own goods, the player at the wheel
    /// of the start vehicle. The terrain stays.
    /// </summary>
    public void Reset()
    {
        Fleet.Reset(StartVehicleIndex, keepUntouched: true);
        Fleet.Enter();
        OnFoot = false;
        Pedestrian.FlashlightOn = false;
        Inside = -1;
        foreach (var site in _cargoSites)
        {
            site?.Reset();
        }

        ResetCones();
    }

    /// <summary>Index into <see cref="LabCourse.Stations"/> of the station holding <paramref name="position"/>, or -1.</summary>
    public int StationAt(Vector3 position) => Course?.Locate(new Vector2(position.X, position.Z)) ?? -1;

    /// <summary>
    /// The driven vehicle goes to the entry of station <paramref name="index"/>, at rest, facing the
    /// course; knocked-over cones go back in place.
    /// </summary>
    public void SendToStation(int index)
    {
        if (Course == null || (uint)index >= (uint)Course.Stations.Length)
        {
            return;
        }

        var station = Course.Stations[index];
        Fleet.Place(Fleet.Active, new Vector2(station.Entry.X, station.Entry.Z), station.Heading);
        ResetCones();
    }

    /// <summary>Rebuilds the cone meshes when cones moved. Once a frame, before rendering.</summary>
    public void UpdateProps()
    {
        if (Cones == null || !(_conesMoved || Cones.AnyActive))
        {
            return;
        }

        _conesMoved = false;
        var builder = PropRenderer.BeginMesh(_fixedVertices);
        foreach (var cone in Cones.Bodies)
        {
            var transform = Matrix4x4.CreateFromQuaternion(cone.Rotation) * Matrix4x4.CreateTranslation(cone.Position);
            builder.AddCone(transform, ConeHeight, 0.19f, 0.15f, 0.035f, ConeSegments, new Vector3(0.95f, 0.38f, 0.08f), new Vector3(0.92f, 0.92f, 0.9f));
        }

        PropRenderer.EndMesh(builder);
    }

    /// <summary>
    /// Paints the ground text of the course and of the interactables with <paramref name="font"/> in the current language, when
    /// it is not painted yet, the language changed or the font atlas moved. Inside the ImGui frame.
    /// </summary>
    public void PaintGroundText(ImFontPtr font)
    {
        if (Course == null || GroundText == null || (_paintedLanguage == (int)UiText.Language && !GroundText.IsStale(font)))
        {
            return;
        }

        _paintedLanguage = (int)UiText.Language;
        GroundText.Begin(Vector3.Zero, font);
        for (var i = 0; i < Course.Labels.Count; i++)
        {
            var label = Course.Labels[i];
            PaintLabel(label, label.Name is { } id ? UiText.Text(UiNames.Station(id)) : label.Text);
        }

        foreach (var station in _interactables)
        {
            if (station.Kind == InteractableKind.RepairStation)
            {
                PaintLabel(RepairStation.Label(station), UiText.Text(TextId.RepairStation));
                continue;
            }

            if (station.Kind is InteractableKind.SupplyDepot or InteractableKind.BaseCamp)
            {
                PaintLabel(CargoBay.Label(station), UiText.Text(station.Kind == InteractableKind.BaseCamp ? TextId.BaseCamp : TextId.SupplyDepot));
                continue;
            }

            foreach (var (place, words) in StationTexts)
            {
                PaintLabel(FuelStation.Label(station, place), UiText.Text(words));
            }
        }
    }

    private void PaintLabel(in CourseLabel label, ReadOnlySpan<byte> text) =>
        GroundText!.AddFlat(label.Anchor, label.Right, label.Up, text, label.Height, label.MaxWidth, PaintColor(label.Color));

    /// <summary>A sign above each parking slot with the name of the vehicle it belongs to.</summary>
    public void AddParkingLabels(LabelRenderer labels)
    {
        var vehicles = Fleet.Vehicles;
        var maxWidth = Fleet.Parking.SlotSize.X - (2f * LabelSideMargin);
        var maxCycleWidth = Fleet.CycleParking!.SlotSize.X - (2f * LabelSideMargin);
        var maxTrackedWidth = Fleet.TrackedParking!.SlotSize.X - (2f * LabelSideMargin);
        for (var i = 0; i < vehicles.Length; i++)
        {
            labels.Add(_labelAnchors[i], UiText.Text(_catalog.NameOf(vehicles[i].Definition)), LabelTextHeight, vehicles[i].IsCycle ? maxCycleWidth : vehicles[i].IsTracked ? maxTrackedWidth : maxWidth);
        }

        var trailers = Fleet.Trailers;
        maxWidth = Fleet.TrailerParking!.SlotSize.X - (2f * LabelSideMargin);
        for (var i = 0; i < trailers.Length; i++)
        {
            labels.Add(_labelAnchors[vehicles.Length + i], UiText.Text(_catalog.NameOf(trailers[i].Definition)), LabelTextHeight, maxWidth);
        }
    }

    public void Dispose()
    {
        TerrainRenderer.Dispose();
        PropRenderer.Dispose();
        ShellRenderer?.Dispose();
        CourseRenderer?.Dispose();
        GroundText?.Dispose();
        VehicleRenderer.Dispose();
        Physics.Dispose();
    }

    public void UpdateVehicleBoxes()
    {
        var b = 0;
        foreach (var v in Fleet.All)
        {
            var position = v.Body.Position;
            var rotation = v.Body.Rotation;
            foreach (var collider in v.WalkColliders)
            {
                _boxes[b++] = OrientedBox.FromBody(position, rotation, collider.Center, collider.HalfExtents) with { Rotation = rotation * collider.Rotation, Stairs = collider.Stairs };
            }

            for (var i = 0; i < v.WalkwayCount; i++)
            {
                var walkway = v.Walkway(i);
                _boxes[b++] = OrientedBox.FromBody(position, rotation, walkway.Center, walkway.HalfExtents) with { Rotation = rotation * walkway.Rotation };
            }
        }
    }

    /// <summary>Vehicles that fall off the terrain come back, and the player on foot stops at its edge.</summary>
    private void SetBounds()
    {
        const float WalkMargin = 0.5f; // m
        var bounds = Terrain.Bounds;
        Fleet.Bounds = bounds;
        Pedestrian.Area = (bounds.Min + new Vector2(WalkMargin), bounds.Max - new Vector2(WalkMargin));
    }

    /// <summary>Collision of the terrain, the course's obstacles and the interactables, which are placed on that ground.</summary>
    private void BuildStatics()
    {
        TerrainCollider.Build(Physics, Terrain);
        if (Course != null)
        {
            CourseCollider.Build(Physics, Course.Solids, i => LabCourse.SurfaceOf((StationId)i));
        }

        if (_interactables.Length > 0)
        {
            CourseCollider.Build(Physics, Array.ConvertAll(_interactables, s => InteractableShape.BuildSolid(s)), _ => SurfaceKind.Hard);
        }
    }

    /// <summary>Width of a slot, less its margins, and length on the ground, a trailer's drawbar or neck included.</summary>
    private static Vector2 Footprint(VehicleDefinition d) => d.Cycle != null ? d.Footprint : new(MathF.Max(SlotWidth, d.Footprint.X) - (2f * SlotMargin), d.Footprint.Y);

    /// <summary>Grows the flat spawn rectangle to hold the parking rows and the mannequin ahead of them.</summary>
    private TerrainSettings WithParking(in TerrainSettings settings)
    {
        var needed = new Vector2(
            MathF.Max(MathF.Max(_parkingSize.X, _trailerParkingSize.X), MathF.Max(_cycleParkingSize.X, _trackedParkingSize.X)) + (2f * SpawnBorder),
            _cycleParkingSize.Y + CycleRowGap + _trackedParkingSize.Y + TrackedRowGap + _trailerParkingSize.Y + TrailerRowGap + _parkingSize.Y + SpawnBorder + MannequinSpace);
        return settings with { SpawnSize = Vector2.Max(settings.SpawnSize, needed) };
    }

    /// <summary>Point of the Lab's flat ground, from the spawn's centre.</summary>
    private Vector3 OnLab(Vector2 offset) => new(Map.Spawn.Center.X + offset.X, TerrainSettings.LabGroundHeight, Map.Spawn.Center.Y + offset.Y);

    /// <summary>The cycles' row, centred in X, against the back (-Z) of the spawn.</summary>
    private Vector2 CycleParkingCenter()
    {
        var spawn = Map.Spawn;
        return new Vector2(spawn.Center.X, spawn.Min.Y + SpawnBorder + (_cycleParkingSize.Y * 0.5f));
    }

    /// <summary>The row of the vehicles on tracks, <see cref="CycleRowGap"/> ahead of the cycles'.</summary>
    private Vector2 TrackedParkingCenter() =>
        CycleParkingCenter() + new Vector2(0f, ((_cycleParkingSize.Y + _trackedParkingSize.Y) * 0.5f) + CycleRowGap);

    /// <summary>The trailers' row, <see cref="TrackedRowGap"/> ahead of the vehicles on tracks.</summary>
    private Vector2 TrailerParkingCenter() =>
        TrackedParkingCenter() + new Vector2(0f, ((_trackedParkingSize.Y + _trailerParkingSize.Y) * 0.5f) + TrackedRowGap);

    /// <summary>The vehicles' row, <see cref="TrailerRowGap"/> ahead of the trailers'.</summary>
    private Vector2 ParkingCenter() =>
        TrailerParkingCenter() + new Vector2(0f, ((_trailerParkingSize.Y + _parkingSize.Y) * 0.5f) + TrailerRowGap);

    /// <summary>The row of the trailers, of the vehicles on tracks or of the cycles, painted like the vehicles', whose lines the terrain shader draws: it knows one row only.</summary>
    private CourseMesh PaintSlots(ParkingLayout parking)
    {
        var slots = parking.SlotCenters;
        var half = parking.SlotSize * 0.5f;
        var paint = new GroundPaint(Terrain.SampleHeight(slots[0].X, slots[0].Y));
        var ends = new Vector2(half.X, 0f);
        const float HalfLine = TerrainView.SpawnLineWidth * 0.5f;
        const float Lift = 0.015f; // Clear of the generated terrain's facets.
        for (var i = 0; i <= slots.Length; i++)
        {
            var x = i < slots.Length ? slots[i].X + half.X : slots[^1].X - half.X;
            paint.Line(new Vector2(x, slots[0].Y - half.Y - HalfLine), new Vector2(x, slots[0].Y + half.Y + HalfLine), GroundPaint.White, TerrainView.SpawnLineWidth, Lift);
            if (i == slots.Length)
            {
                break;
            }

            for (var side = -1f; side <= 1f; side += 2f)
            {
                var middle = slots[i] + new Vector2(0f, side * half.Y);
                paint.Line(middle - ends + new Vector2(HalfLine, 0f), middle + ends - new Vector2(HalfLine, 0f), GroundPaint.White, TerrainView.SpawnLineWidth, Lift);
            }
        }

        return paint.Mesh;
    }

    /// <summary>
    /// Fits the terrain view to the map (altitude ramp over its actual height range, water level,
    /// Lab floor grid, spawn and parking outlines), and puts the mannequin and the interactables back in place.
    /// </summary>
    private void SyncWithMap()
    {
        var s = Terrain.Settings;
        var slots = Fleet.Parking.SlotCenters;
        PlaceLabels(slots, _labelLift, _labelAnchors);
        PlaceLabels(Fleet.TrackedParking!.SlotCenters, _trackedLabelLift, _labelAnchors.AsSpan(slots.Length));
        PlaceLabels(Fleet.CycleParking!.SlotCenters, _cycleLabelLift, _labelAnchors.AsSpan(slots.Length + Fleet.Tracked.Length));
        PlaceLabels(Fleet.TrailerParking!.SlotCenters, _trailerLabelLift, _labelAnchors.AsSpan(Fleet.Vehicles.Length));

        TerrainRenderer.View = TerrainRenderer.View with
        {
            AltitudeMin = MathF.Floor(Terrain.MinHeight),
            AltitudeMax = MathF.Ceiling(Terrain.MaxHeight),
            WaterLevel = s.Biomes.WaterLevel,
            GridSpacing = s.Kind == MapKind.Lab ? LabGridSpacing : 0f,
            GridOrigin = s.SpawnCenter,
            Spawn = s.Spawn,
            Parking = new SpawnZone((slots[0] + slots[^1]) * 0.5f, Fleet.Parking.Size),
            ParkingSlots = slots.Length,
        };

        var builder = PropRenderer.BeginMesh();
        builder.AddCourseMesh(PaintSlots(Fleet.TrailerParking!));
        builder.AddCourseMesh(PaintSlots(Fleet.TrackedParking!));
        builder.AddCourseMesh(PaintSlots(Fleet.CycleParking!));
        MannequinMesh.Build(ref builder, Map.SpawnFrontPoint(MannequinInset), MannequinMesh.DefaultColor);
        var shell = ShellRenderer != null ? ShellRenderer.BeginMesh() : default;
        for (var i = 0; i < _interactables.Length; i++)
        {
            var station = _interactables[i];
            InteractableMesh.Build(ref builder, ref shell, station);
            builder.AddCourseMesh(_stationPaint[i]);
            var b = _interactableBox[i];
            foreach (var box in InteractableShape.Boxes(station.Kind))
            {
                _boxes[b++] = new OrientedBox(station.ToWorld(box.Center), box.HalfExtents, station.Rotation);
            }
        }

        if (_roadPaint != null)
        {
            builder.AddCourseMesh(_roadPaint);
        }

        ShellRenderer?.EndMesh(shell);
        PropRenderer.EndMesh(builder);
        _fixedVertices = builder.Count;
        _conesMoved = true;
    }

    private void PlaceLabels(ReadOnlySpan<Vector2> slots, float lift, Span<Vector3> anchors)
    {
        for (var i = 0; i < slots.Length; i++)
        {
            anchors[i] = new Vector3(slots[i].X, Terrain.SampleHeight(slots[i].X, slots[i].Y) + lift, slots[i].Y);
        }
    }

    /// <summary>ABGR of a painted text color.</summary>
    private static uint PaintColor(Vector3 rgb)
    {
        static uint Byte(float c) => (uint)MathF.Round(Math.Clamp(c, 0f, 1f) * 255f);
        return (Byte(PaintTextAlpha) << 24) | (Byte(rgb.Z) << 16) | (Byte(rgb.Y) << 8) | Byte(rgb.X);
    }

    private void ResetCones()
    {
        Cones?.ResetAll();
        _conesMoved = true;
    }

    /// <summary>Height of the highest static surface (terrain or obstacle) under a world XZ position.</summary>
    private float ProbeGround(float x, float z)
    {
        var top = Terrain.MaxHeight + ProbeHeadroom;
        var depth = top - Terrain.MinHeight + 1f;
        return Physics.CastRayStatic(new Vector3(x, top, z), new Vector3(0f, -depth, 0f), out var hit) ? hit.Point.Y : Terrain.SampleHeight(x, z);
    }

    /// <summary>Every course triangle as non-indexed prop vertices, uploaded once.</summary>
    private static PropRenderer CreateCourseRenderer(GpuContext gpu, LabCourse course)
    {
        var count = course.Paint.Indices.Length;
        foreach (var solid in course.Solids)
        {
            count += solid.Indices.Length;
        }

        var renderer = new PropRenderer(gpu, count);
        var builder = renderer.BeginMesh();
        foreach (var solid in course.Solids)
        {
            builder.AddCourseMesh(solid);
        }

        builder.AddCourseMesh(course.Paint);
        renderer.EndMesh(builder);
        return renderer;
    }

    /// <summary>Glyph capacity of the ground text: every byte of every label, names at their longest.</summary>
    private static int GlyphBudget(LabCourse? course)
    {
        var glyphs = 0;
        foreach (var label in course?.Labels ?? [])
        {
            glyphs += label.Text?.Length ?? LongestText;
        }

        return glyphs;
    }

}

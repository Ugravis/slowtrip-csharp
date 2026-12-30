using System.Numerics;
using Hexa.NET.ImGui;
using Slowtrip.Render.Holograms;
using Slowtrip.Vehicles.Display;
using Slowtrip.Vehicles.Simulation;

namespace Slowtrip.App.Gui;

/// <summary>One vehicle on show: its hologram, the part of the window it stands in, what is pointed at. Allocates only when another vehicle comes on.</summary>
/// <param name="smoke">For its exhausts when it is shown running; null for none.</param>
/// <param name="floor">Of the projector it stands on; null for none.</param>
/// <param name="grid">Graph paper behind it in a plan, along with its dimensions; null for none.</param>
internal sealed class BlueprintStage(Hologram hologram, Hologram? smoke = null, Hologram? floor = null, Hologram? grid = null)
{
    private const float FormingSpeed = 1.5f; // Heights of the vehicle per second.
    private const float EaseRate = 9f; // Per second.
    private const float Dimmed = 0.15f; // Parts beside the one pointed at.
    private const float HeadBeamOpacity = 0.2f;
    private const float TailBeamOpacity = 0.22f;
    private const float ShortBeams = 0.45f; // Of their length, beside another vehicle: they stay on their side.
    private const float LampGlow = 1.1f; // Added to the lamps that are on.
    private const float SecondaryShare = 0.42f; // How much a vehicle shows that is only there for another one.
    private const float GhostShare = 0.4f; // Of a hidden part at full ghost.

    private readonly VehicleHologram _builder = new();
    private readonly HologramMesh _mesh = new();
    private readonly float[] _shown = new float[HologramRenderer.MaxParts]; // Eased, per part: how much it shows...
    private float _beltLength; // Of a vehicle on tracks, m.
    private readonly float[] _pointed = new float[HologramRenderer.MaxParts]; // ...and whether it is pointed at.
    private readonly RidePuff[] _puffs = new RidePuff[RideSmoke.MaxPuffs];
    private HologramMesh? _floorMesh; // The same for every vehicle.
    private HologramMesh? _gridMesh;
    private RideSmoke? _smoke; // Null for a trailer.
    private HologramMesh? _smokeMesh; // The same for every vehicle.
    private float _smokeClock; // s.
    private float _smokeShown; // Eased, with the exhaust.
    private float _on; // When its engine caught, on that clock...
    private float _off; // ...and stopped.
    private BlueprintRig? _rig;
    private bool _leads = true;
    private float _formed;

    /// <summary>Null until <see cref="Show"/>.</summary>
    public VehicleBlueprint Blueprint { get; private set; } = null!;

    public HologramView View { get; } = new();

    public BlueprintLabels Labels { get; } = new();

    /// <summary>In the window, points: left, top, right, bottom. Glides to where it is asked.</summary>
    public Vector4 Region { get; private set; }

    /// <summary>Middle of the vehicle in the window, points; glides like the region.</summary>
    public Vector2 Center { get; private set; }

    public Vector2 Min => new(Region.X, Region.Y);

    public Vector2 Max => new(Region.Z, Region.W);

    /// <summary>Part under the mouse, -1 for none.</summary>
    public int Hovered { get; set; } = -1;

    /// <summary>The vehicle itself as it is in the game now, null for a new one.</summary>
    public Vehicle? Live { get; set; }

    /// <summary>In vehicle space.</summary>
    public Vector3 CenterOfMass => Live?.CenterOfMass ?? Blueprint.Definition.Chassis.CenterOfMass;

    /// <summary>Vehicle space to that of the view: a trailer goes behind what tows it.</summary>
    public Matrix4x4 Placement { get; private set; } = Matrix4x4.Identity;

    /// <summary>What its ramps add behind it, m: the floor grows that way.</summary>
    public float Reach { get; set; }

    /// <summary>How high it is off its place, m: on the floor of a trailer taken apart.</summary>
    public float Raised { get; set; }

    /// <summary>What stands open, up or down.</summary>
    public BlueprintMotion Motion { get; set; }

    /// <summary>Bit per kind of part that is not there at all.</summary>
    public ulong Absent { get; private set; }

    /// <summary>Only there to show how another one is used: its outline, pale and without colour.</summary>
    public bool Secondary { get; set; }

    /// <summary>Where a part is, standing still, in the space of the view.</summary>
    public Vector3 CenterOf(in BlueprintPart part, float explode) => Vector3.Transform(
        part.Kind == BlueprintPartKind.CenterOfMass ? CenterOfMass : Vector3.Transform(part.Center, Blueprint.Move(part, Motion)) + (part.Explode * explode),
        Placement);

    /// <summary>How much its graph paper shows, 0 to 1...</summary>
    public float GridShown { get; private set; }

    /// <summary>...and the smallest squares of it...</summary>
    public float GridFine { get; private set; }

    /// <summary>...what it covers...</summary>
    public GridSize Grid { get; private set; }

    /// <summary>...from there.</summary>
    public Vector3 GridOrigin { get; private set; }

    public bool Formed => _formed >= Blueprint.Size.Y;

    public bool Visible
    {
        get => hologram.Visible;
        set
        {
            hologram.Visible = value;
            if (smoke != null && !value)
            {
                smoke.Visible = false;
            }

            if (floor != null && !value)
            {
                floor.Visible = false;
            }

            if (grid != null && !value)
            {
                grid.Visible = false;
            }
        }
    }

    /// <param name="rig">What it stands in, null when alone.</param>
    /// <param name="leads">It is the one picked: the floor under both is its own.</param>
    public void Show(VehicleBlueprint blueprint, BlueprintRig? rig = null, bool leads = true)
    {
        Placement = rig != null && blueprint == rig.Trailer ? rig.Placement : Matrix4x4.Identity;
        Absent = rig is { BedTaken: true } && blueprint == rig.Tow ? VehicleBlueprint.MaskOf(BlueprintPartKind.Cargo) : 0UL;
        if (blueprint != Blueprint || rig != _rig || leads != _leads)
        {
            Blueprint = blueprint;
            _beltLength = blueprint.Definition.Tracks is { } tracks ? TrackPath.LinkCount(blueprint.Definition) * tracks.LinkPitch : 0f;
            (_rig, _leads) = (rig, leads);
            _smoke = smoke != null && blueprint.Definition.HasEngine ? new RideSmoke(blueprint.Definition.Engine.Exhaust) : null;
            (_on, _off) = (float.MaxValue, 0f);
            _builder.Build(blueprint, _mesh);
            hologram.SetMesh(_mesh);
            Array.Fill(_shown, 1f);
            Array.Clear(_pointed);
            Labels.Reset();
        }

        Hovered = -1;
        Form();
    }

    /// <summary>Forms again, from the ground up.</summary>
    public void Form() => _formed = 0f;

    /// <summary>Half width of the lines, pixels.</summary>
    public static float LineWidth => 0.65f * ImGui.GetIO().DisplayFramebufferScale.Y * MathF.Max(UiTheme.Scale, 1f);

    /// <param name="center">Where the vehicle stands in it.</param>
    public void Move(Vector4 region, Vector2 center, float ease)
    {
        Region = Vector4.Lerp(Region, region, ease);
        Center = Vector2.Lerp(Center, center, ease);
    }

    /// <summary>Width, height and length of what is shown.</summary>
    public static Vector3 Size(Vector3 assembled, float explode) =>
        assembled * new Vector3(1f + (0.5f * explode), 1f + (1.7f * explode), 1f); // Exploded parts rise.

    /// <summary>The part of what is shown under a point of the window.</summary>
    public int Pick(Vector2 at, ulong kinds, float explode)
    {
        var inside = at.X >= Region.X && at.Y >= Region.Y && at.X < Region.Z && at.Y < Region.W;
        if (!inside || !Matrix4x4.Invert(Placement, out var back))
        {
            return -1;
        }

        return Blueprint.Pick(Vector3.Transform(View.Eye, back), Vector3.TransformNormal(View.Ray(at), back), kinds & ~Absent, explode, CenterOfMass, Motion);
    }

    /// <summary>Readies the hologram of this frame, once <see cref="View"/> is placed.</summary>
    /// <param name="highlight">Bit per kind of part to bring out.</param>
    /// <param name="alone">It has the window for itself: nothing to keep clear of.</param>
    /// <param name="aside">A part of another one is pointed at.</param>
    /// <param name="ride">Driven round it, null when it stands still.</param>
    public void Update(float dt, in BlueprintOptions options, in BlueprintPose pose, ulong highlight, bool alone, bool aside = false, RideBody? ride = null)
    {
        Motion = ride?.Motion ?? Motion;
        var height = Size(Blueprint.Size, pose.Explode).Y;
        var whole = height * 1.5f; // Past the top: no edge left to see.
        _formed = ride != null ? whole : MathF.Min(_formed + (height * FormingSpeed * dt), whole);

        var io = ImGui.GetIO();
        ref var frame = ref hologram.Frame;
        frame.ViewProjection = View.ViewProjection;
        frame.EyeTime = new Vector4(View.Eye, pose.Time);
        frame.Source = new Vector4(Vector3.Transform(Blueprint.Definition.Cycle?.Pedals?.Crank.Position ?? Blueprint.Layout.Engine.Center, ride?.Body ?? Placement), pose.Flow);
        frame.Screen.Z = LineWidth;
        frame.Screen.W = _formed >= whole ? float.MaxValue : _formed;
        var window = io.DisplaySize;
        hologram.Clip = alone ? new Vector4(0f, 0f, 1f, 1f) : Region / new Vector4(window.X, window.Y, window.X, window.Y);
        PlaceParts(1f - MathF.Exp(-EaseRate * dt), options, pose, highlight, alone ? 1f : ShortBeams, aside, ride);
        PlaceSmoke(dt, options, pose.Explode, ride == null);
        PlaceGrid(ride == null && _leads ? pose.Room * BlueprintOverlay.Assembled(pose.Explode) : 0f);
        PlaceFloor(ride == null && _leads);
    }

    private void PlaceFloor(bool shown)
    {
        if (floor == null)
        {
            return;
        }

        floor.Visible = shown;
        if (!shown)
        {
            return;
        }

        if (_floorMesh == null)
        {
            FloorHologram.Build(_floorMesh = new HologramMesh());
            floor.SetMesh(_floorMesh);
        }

        var middle = _rig?.Middle ?? Blueprint.Middle;
        var radius = FloorHologram.RadiusFor((_rig?.Size ?? Blueprint.Size).Z) + (Reach * 0.5f);
        floor.Frame = hologram.Frame;
        floor.Clip = hologram.Clip;
        FloorHologram.Place(middle, middle + new Vector3(0f, 0f, Reach * 0.5f), radius, BlueprintColors.Floor, 1f - (MathF.Min(View.Flatness, 1f) * 0.6f), 1f - GridShown, floor.Parts);
    }

    private void PlaceGrid(float opacity)
    {
        GridShown = 0f;
        if (grid == null)
        {
            return;
        }

        opacity *= Math.Clamp((View.Flatness - 0.7f) / 0.3f, 0f, 1f); // Only in a plan can it be read.
        grid.Visible = opacity > 0.01f;
        if (!grid.Visible)
        {
            return;
        }

        var (size, middle) = (_rig?.Size ?? Blueprint.Size, _rig?.Middle ?? Blueprint.Middle);
        var covers = GridSize.Around(size, BlueprintOverlay.Far, Reach);
        if (_gridMesh == null || covers != Grid)
        {
            Grid = covers;
            GridHologram.Build(_gridMesh ??= new HologramMesh(), covers);
            grid.SetMesh(_gridMesh);
        }

        GridShown = opacity;
        GridOrigin = middle + new Vector3(size.X * 0.5f, 0f, size.Z * -0.5f);
        GridFine = Math.Clamp(((PerMetre(middle) * GridHologram.Fine) - 3f) / 3f, 0f, 1f); // Too close together, they would make a veil.
        grid.Frame = hologram.Frame;
        grid.Clip = hologram.Clip;
        GridHologram.Place(GridOrigin, Vector3.Normalize(View.Eye - middle), BlueprintColors.Floor, opacity, GridFine, grid.Parts);
    }

    /// <summary>Points of the window in a metre, in a plan.</summary>
    private float PerMetre(Vector3 at)
    {
        View.Project(at, out var from);
        View.Project(at + Vector3.UnitX, out var x);
        View.Project(at + Vector3.UnitZ, out var z);
        return MathF.Max(Vector2.Distance(from, x), Vector2.Distance(from, z));
    }

    /// <summary>Out of the exhausts while it is shown running; the film has its own.</summary>
    private void PlaceSmoke(float dt, in BlueprintOptions options, float explode, bool standing)
    {
        if (smoke == null)
        {
            return;
        }

        smoke.Visible = standing && _smoke != null;
        if (!smoke.Visible)
        {
            (_on, _off) = (float.MaxValue, 0f);
            return;
        }

        if (_smokeMesh == null)
        {
            SmokeHologram.Build(_smokeMesh = new HologramMesh());
            smoke.SetMesh(_smokeMesh);
        }

        var running = _off == float.MaxValue;
        if (options.Running && !running)
        {
            _smokeClock = 0f;
            (_on, _off) = (0f, float.MaxValue);
        }
        else if (!options.Running && running)
        {
            _off = _smokeClock; // What is in the air drifts away.
        }

        _smokeClock += dt;
        var offset = Vector3.Zero;
        var shown = (options.Kinds & VehicleBlueprint.MaskOf(BlueprintPartKind.Exhaust)) != 0 ? 1f : options.Ghost;
        foreach (ref readonly var part in Blueprint.Parts)
        {
            offset = part.Kind == BlueprintPartKind.Exhaust ? part.Explode * explode : offset;
        }

        _smokeShown += (shown - _smokeShown) * (1f - MathF.Exp(-EaseRate * dt));
        var count = _smoke!.PlaceStanding(_smokeClock, _on, _off, offset, _puffs);
        smoke.Frame = hologram.Frame;
        smoke.Frame.Screen.W = float.MaxValue;
        smoke.Clip = hologram.Clip;
        SmokeHologram.Place(_puffs.AsSpan(0, count), View.Eye, BlueprintColors.Smoke, _smokeShown, smoke.Parts);
    }

    /// <summary>The lines across a belt, at the place it has run to: of their parts, the two around it share the light, or it jumps.</summary>
    private void PlaceBelt(in BlueprintPart track, in Matrix4x4 world, Vector3 color, float shown, float angle)
    {
        var d = Blueprint.Definition;
        var length = d.Tracks != null ? _beltLength : VehicleBlueprint.BogieTrackLength(d, Blueprint.BogieAxle(track.Index));
        var lines = angle * d.Axles[0].Wheel.Radius / (length / VehicleHologram.BeltLines);
        var place = (lines - MathF.Floor(lines)) * VehicleHologram.BeltPhases;
        var at = (int)place % VehicleHologram.BeltPhases;
        var next = (at + 1) % VehicleHologram.BeltPhases;
        var share = place - MathF.Floor(place);
        for (var phase = 0; phase < VehicleHologram.BeltPhases; phase++)
        {
            ref var state = ref hologram.Parts[VehicleHologram.BeltPart(Blueprint, track.Index, phase)];
            state.World = world;
            state.Color = new Vector4(color, phase == at ? shown * (1f - share) : phase == next ? shown * share : 0f);
            state.State = new Vector4(0f, 1f, 0f, 0f);
        }
    }

    private void PlaceParts(float ease, in BlueprintOptions options, in BlueprintPose pose, ulong highlight, float beamLength, bool aside, RideBody? ride)
    {
        var parts = Blueprint.Parts;
        var states = hologram.Parts;
        if (Hovered >= 0 && BlueprintPart.LayerOf(parts[Hovered].Kind) == BlueprintLayer.Body)
        {
            highlight |= VehicleBlueprint.PointedWith(parts[Hovered].Kind);
        }

        var angle = ride?.WheelAngle ?? pose.Angle; // In the film, the cuts and the slow motion do not wait.
        var pointing = aside || Hovered >= 0 || (highlight & Blueprint.Kinds) != 0;
        for (var i = 0; i < parts.Length; i++)
        {
            ref readonly var part = ref parts[i];
            var kind = VehicleBlueprint.MaskOf(part.Kind);
            var pointed = Hovered == i || (highlight & kind) != 0;
            var target = (options.Kinds & kind) != 0 ? 1f : options.Ghost * GhostShare;
            target = pointed ? MathF.Max(target, 0.6f) : pointing ? target * Dimmed : target; // Pointed at in the legend, a hidden part shows itself.
            if (Secondary)
            {
                target = (kind & VehicleBlueprint.Silhouette) != 0 ? SecondaryShare : 0f;
            }

            target = (Absent & kind) != 0 ? 0f : target;
            _shown[i] += (target - _shown[i]) * ease;
            _pointed[i] += ((pointed ? 1f : 0f) - _pointed[i]) * ease;

            var carries = Blueprint.Carries(part, options.FourWheel);
            var free = part.Kind is BlueprintPartKind.Wheel or BlueprintPartKind.Tire or BlueprintPartKind.Fan; // A shaft left out stands still.
            var offset = part.Kind == BlueprintPartKind.CenterOfMass ? CenterOfMass - part.Center : part.Explode * pose.Explode;
            var move = Blueprint.Move(part, Motion) * Matrix4x4.CreateTranslation(offset);
            ref var state = ref states[i];
            state.World = part.Axis != Vector3.Zero && (carries || free)
                ? Matrix4x4.CreateTranslation(-part.Center) * Matrix4x4.CreateFromAxisAngle(part.Axis, angle * part.Ratio) * Matrix4x4.CreateTranslation(part.Center) * move
                : move;
            state.World *= ride != null ? ride.Parts[i] : Placement;
            state.World.M42 += Raised;
            var color = Secondary ? BlueprintColors.Secondary : BlueprintColors.Of(part.Kind);
            var opacity = BlueprintColors.FaceOpacity(part.Kind);
            if (Live is { } live)
            {
                var alert = (part.Kind == BlueprintPartKind.Engine && live.EngineBroken)
                    || (part.Kind == BlueprintPartKind.Differential && carries && live.DiffLocked);
                color = alert ? BlueprintColors.Alert : color;
                opacity = part.Kind switch // As full as they are.
                {
                    BlueprintPartKind.FuelTank => 0.04f + (0.3f * live.FuelLevel),
                    BlueprintPartKind.Cargo => 0.02f + (0.12f * live.Cargo.Level),
                    _ => opacity,
                };
            }

            var beams = part.Kind switch
            {
                BlueprintPartKind.Headlamps => VehicleHologram.HeadBeams(Blueprint),
                BlueprintPartKind.TailLamps => VehicleHologram.TailBeams(Blueprint),
                _ => -1,
            };
            if (beams >= 0) // They go where their lamps go.
            {
                var head = part.Kind == BlueprintPartKind.Headlamps;
                states[beams].World = Matrix4x4.CreateScale(1f, 1f, beamLength, part.Center) * state.World;
                states[beams].Color = new Vector4(head ? BlueprintColors.HeadBeam : BlueprintColors.TailBeam, _shown[i] * pose.Lights);
                states[beams].State = new Vector4(0f, 0f, head ? HeadBeamOpacity : TailBeamOpacity, 0f);
                opacity += LampGlow * pose.Lights;
            }

            if (part.Kind == BlueprintPartKind.Track)
            {
                PlaceBelt(part, state.World, color, _shown[i], angle);
            }

            state.Color = new Vector4(color, _shown[i]);
            state.State = new Vector4(_pointed[i], carries ? 1f : 0f, opacity, BlueprintColors.IsShell(part.Kind) ? HologramPart.Clear : HologramPart.Hides);
        }
    }
}

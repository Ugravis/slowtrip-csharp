using System.Numerics;
using SDL;
using Slowtrip.Physics;
using Slowtrip.Render.Debug;
using Slowtrip.Render.Lighting;
using Slowtrip.Render.Props;
using Slowtrip.Render.Terrain;
using Slowtrip.Vehicles.Definitions;
using Slowtrip.Vehicles.Display;
using Slowtrip.Vehicles.Interiors;
using Slowtrip.Vehicles.Simulation;

namespace Slowtrip.Render.Vehicles;

/// <summary>The vehicle somebody drives, for <see cref="VehicleDevRenderer.Build"/>.</summary>
/// <param name="Index">Among the vehicles to build; -1 for none.</param>
/// <param name="FromInside">Seen from the driver's eyes: their head is not drawn.</param>
public readonly record struct DrivenVehicle(int Index, bool FromInside);

/// <summary>
/// Dev look of vehicles: the body as edges only, the frame as a faint translucent ladder under it,
/// arms and leaf springs in the same faint style, and wheels, axles and coil springs as shaded
/// solids, the engine and drivetrain (<see cref="DrivetrainMesh"/>), the driver's seat, steering wheel
/// and driver (<see cref="CockpitMesh"/>), plus head and tail lamps. Rebuilt every frame from poses interpolated between the last
/// two simulation steps, except vehicles at rest (<see cref="Vehicle.AtRest"/>): built once, at the
/// start of the buffers, and kept while the set of resting vehicles stays the same. Fixed capacity,
/// no allocation after construction.
/// </summary>
public sealed unsafe class VehicleDevRenderer : IDisposable
{
    private const int MaxWheelsPerVehicle = 16;
    private const int MaxShaftsPerVehicle = (MaxWheelsPerVehicle / 2 * 3) + 2; // DrivetrainLayout.ShaftCountFor.
    private const int TubeSides = 6;
    private const int CoilSegmentsPerTurn = 8;
    private const int MaxCoilPoints = 129;
    private const int SphereRings = 8;
    private const int SphereSegments = 14;
    private const int LeafSegments = 8;
    private const int BagSides = 12;

    /// <summary>Upper bound of solid vertices for one vehicle: beams, coil springs, mounts, winches, tow points and cockpit. Wheels have their own renderer.</summary>
    private const int SolidVerticesPerVehicle = 32000;

    private const float DetailedTireDistance = 30f; // m from the camera: closer, tires wrap rocks and edges.

    /// <summary>Upper bound of translucent vertices for one vehicle: frame, arms and leaf springs.</summary>
    private const int ShellVerticesPerVehicle = 8000;

    private const float FrameAlpha = 0.14f;
    private const float TankAlpha = 0.08f;
    private const float OilTankAlpha = 0.4f;
    private const int MaxTanksPerVehicle = 4;
    internal const int TankSegments = 16;
    private const float RailInner = 0.40f;
    private const float RailOuter = UnderbodyPart.FrameHalfWidth;
    private const float CrossmemberLength = 0.09f;
    internal const int MaxFrameBoxes = 5 + (MaxWheelsPerVehicle / 2);
    private const float FrameInset = ChassisDefinition.FrameInset;
    private const float SpringX = 0.55f; // Independent corners: coil spring axis, just outside the rails.

    private static readonly Vector3 FrameColor = new(0.25f, 0.27f, 0.30f);
    private static readonly Vector3 RimColor = new(0.38f, 0.39f, 0.41f);
    internal static readonly Vector3 AxleColor = new(0.40f, 0.42f, 0.46f);
    private static readonly Vector3 SpringColor = new(0.95f, 0.76f, 0.16f);
    private static readonly Vector3 RubberColor = new(0.13f, 0.13f, 0.15f);
    private static readonly Vector3 LeafColor = new(0.92f, 0.56f, 0.16f);
    private static readonly Vector3 MountColor = new(0.30f, 0.31f, 0.34f);
    private static readonly Vector3 HeadLensColor = new(0.78f, 0.80f, 0.82f);
    private static readonly Vector3 HeadGlowColor = new(1f, 0.97f, 0.88f);
    private static readonly Vector3 TailLensColor = new(0.55f, 0.05f, 0.04f);
    private static readonly Vector3 TailGlowColor = new(1f, 0f, 0.01f); // Pure red: any green reads as orange.
    private static readonly Vector3 HeadlightColor = new(1f, 0.95f, 0.85f);
    private static readonly uint EdgeColor = DebugLineRenderer.Rgba(235, 240, 248);
    private static readonly Vector3 BodyColor = new(0.92f, 0.94f, 0.97f); // EdgeColor, for faces.
    private static readonly Vector3 FlapColor = FuelMesh.Color;
    private static readonly uint CargoLineColor = DebugLineRenderer.Rgba(250, 190, 20);
    private static readonly Vector3 CargoEdgeColor = new(250f / 255f, 190f / 255f, 20f / 255f);
    private const float BarHalf = 0.0035f; // Half the thickness of the bars round the cargo and the engine, m.
    private static readonly Vector3 CargoColor = new(0.96f, 0.50f, 0.08f); // Redder than the fuel.
    private const float CargoAlpha = 0.34f;
    private const float CargoGap = 0.985f; // Just inside the edges of its box.
    private static readonly uint NeckColor = DebugLineRenderer.Rgba(165, 171, 182); // Flap to tank: discreet. Lines are not blended.
    private static readonly uint BayLineColor = DebugLineRenderer.Rgba(42, 111, 219);
    private static readonly Vector3 BayEdgeColor = new(42f / 255f, 111f / 255f, 219f / 255f);
    private const float BeaconStagger = 0.37f; // s between those of two vehicles: not all in step.
    private const float BayInset = 0.02f; // Clear of the body's own edges.
    private static readonly uint FrameEdgeColor = DebugLineRenderer.Rgba(95, 100, 110, 150);

    private readonly PropRenderer _solid;
    private readonly PropRenderer _shell;
    private readonly PropRenderer _contents; // Fuel and goods. Rebuilt every frame: their level changes in vehicles at rest too.
    private readonly DebugLineRenderer _lines;
    private readonly WheelRenderer _wheelRenderer;
    private readonly WheelInstance[] _wheelInstances; // MaxWheelsPerVehicle per vehicle index: a resting vehicle's stay as they are.
    private readonly int[] _wheelCounts; // Wheels to draw, per vehicle index.
    private readonly WheelCache[] _wheelCache;
    private readonly ShaftRenderer _shaftRenderer;
    private readonly ShaftInstance[] _shaftInstances; // MaxShaftsPerVehicle per vehicle index, the ones to draw first.
    private readonly int[] _shaftCounts; // Shafts to draw, per vehicle index.
    private readonly ShaftPose[] _shafts = new ShaftPose[MaxShaftsPerVehicle];
    private readonly DrivetrainLayout?[] _layouts; // Per vehicle index, from its first frame on.
    private readonly DrivetrainMotion?[] _motions;
    private readonly int[] _links; // Of each belt, per vehicle index; 0 until first shown.
    private readonly ExhaustSmoke _smoke;
    private readonly SmokeRenderer _smokeRenderer;
    private int _vehicleCount;
    private readonly float[] _beaconTimes; // s each beacon has been lit for, within BeaconMesh.Period, per vehicle index.
    private PhysicsWorld? _physics; // Of this frame: tracks find their ground in it.
    private DrivenVehicle _driven = new(-1, false);
    private SteeringMotion _steering; // Of the driven vehicle.
    private readonly WheelPose[] _wheels = new WheelPose[MaxWheelsPerVehicle];

    // Prefix of the buffers holding the vehicles at rest, and what it was built from.
    private bool _cacheValid;
    private ulong _cachedRest; // Bit per vehicle index.
    private ulong _cachedLit; // Headlamps of those, when built.
    private ulong _cachedFourWheel; // Their four-wheel drive and diff locks: the differentials' colours.
    private ulong _cachedLocked;
    private uint _cachedInteriors; // Sum of their interiors' revisions, which only go up.
    private int _cachedSolid;
    private int _cachedShell;
    private int _cachedLines;

    public VehicleDevRenderer(GpuContext gpu, int maxVehicles = 40)
    {
        _solid = new PropRenderer(gpu, maxVehicles * SolidVerticesPerVehicle);
        _shell = new PropRenderer(gpu, maxVehicles * ShellVerticesPerVehicle, translucent: true);
        _contents = new PropRenderer(gpu, maxVehicles * ((MaxTanksPerVehicle * FuelMesh.CylinderVertexCount(TankSegments)) + PropMeshBuilder.BoxVertexCount + DrivetrainMesh.EngineVertexCount), translucent: true);
        _lines = new DebugLineRenderer(gpu, maxVehicles * 1500);
        _wheelRenderer = new WheelRenderer(gpu);
        _wheelInstances = new WheelInstance[maxVehicles * MaxWheelsPerVehicle];
        _wheelCounts = new int[maxVehicles];
        _wheelCache = new WheelCache[maxVehicles];
        _shaftRenderer = new ShaftRenderer(gpu);
        _shaftInstances = new ShaftInstance[maxVehicles * MaxShaftsPerVehicle];
        _shaftCounts = new int[maxVehicles];
        _layouts = new DrivetrainLayout?[maxVehicles];
        _motions = new DrivetrainMotion?[maxVehicles];
        _links = new int[maxVehicles];
        _beaconTimes = new float[maxVehicles];
        for (var i = 0; i < maxVehicles; i++)
        {
            _beaconTimes[i] = i * BeaconStagger % BeaconMesh.Period;
        }

        _smoke = new ExhaustSmoke(maxVehicles);
        _smokeRenderer = new SmokeRenderer(gpu, _smoke.Puffs.Length);
    }

    public int Triangles
    {
        get
        {
            var wheels = 0;
            var shafts = 0;
            for (var v = 0; v < _vehicleCount; v++)
            {
                wheels += _wheelCounts[v];
                shafts += _shaftCounts[v];
            }

            return _solid.Triangles + _shell.Triangles + _contents.Triangles + (wheels * _wheelRenderer.TrianglesPerWheel) + (shafts * _shaftRenderer.TrianglesPerShaft) + _smokeRenderer.Triangles;
        }
    }

    /// <summary>
    /// Builds every vehicle, trailers last, at <paramref name="alpha"/> between the last two steps, and fills
    /// <paramref name="lights"/>, after those already there, with the headlamps that are on (two spots per vehicle, while the budget lasts).
    /// A driver sits in the <paramref name="driven"/> one, which is never at rest.
    /// Tires near <paramref name="eye"/> are shaped by rays in <paramref name="world"/>; <paramref name="dt"/>, the frame's duration, eases them.
    /// </summary>
    public void Build(ReadOnlySpan<Vehicle> vehicles, DrivenVehicle driven, PhysicsWorld world, Vector3 eye, float alpha, float dt, ref SceneLights lights)
    {
        _physics = world;
        UpdateSteering(vehicles, driven, alpha, dt);
        BuildWheels(vehicles, world, eye, alpha, dt);
        ulong rest = 0, lit = 0, fourWheel = 0, locked = 0;
        var interiors = 0u;
        var count = Math.Min(vehicles.Length, 64);
        for (var i = 0; i < count; i++)
        {
            var still = vehicles[i].AtRest && vehicles[i].Interior is not { Moving: true } && !vehicles[i].BodyworkMoving && vehicles[i].BogieTracks is not { Moving: true } && vehicles[i].Tipper is not { Moving: true };
            rest |= still ? 1ul << i : 0ul;
            interiors += still && vehicles[i].Interior is { } interior ? interior.Revision : 0u;
            lit |= vehicles[i].HeadlightsOn ? 1ul << i : 0ul;
            fourWheel |= vehicles[i].FourWheelDrive ? 1ul << i : 0ul;
            locked |= vehicles[i].DiffLocked ? 1ul << i : 0ul;
        }

        // Resting vehicles: the cached prefix while the same ones rest with the same lamps and driveline; else rebuilt first.
        PropMeshBuilder solid, shell;
        if (_cacheValid && rest == _cachedRest && (lit & rest) == _cachedLit && (fourWheel & rest) == _cachedFourWheel && (locked & rest) == _cachedLocked && interiors == _cachedInteriors)
        {
            solid = _solid.BeginMesh(_cachedSolid);
            shell = _shell.BeginMesh(_cachedShell);
            _lines.Truncate(_cachedLines);
        }
        else
        {
            solid = _solid.BeginMesh();
            shell = _shell.BeginMesh();
            _lines.Clear();
            for (var i = 0; i < count; i++)
            {
                if ((rest & (1ul << i)) != 0)
                {
                    AddVehicle(ref solid, ref shell, vehicles[i], i, alpha, dt);
                }
            }

            _cacheValid = true;
            _cachedRest = rest;
            _cachedLit = lit & rest;
            _cachedFourWheel = fourWheel & rest;
            _cachedLocked = locked & rest;
            _cachedInteriors = interiors;
            _cachedSolid = solid.Count;
            _cachedShell = shell.Count;
            _cachedLines = _lines.VertexCount;
        }

        for (var i = 0; i < vehicles.Length; i++)
        {
            if (i >= 64 || (rest & (1ul << i)) == 0)
            {
                AddVehicle(ref solid, ref shell, vehicles[i], i, alpha, dt);
            }
        }

        AddBeaconPlates(ref shell, vehicles, alpha, dt);
        _solid.EndMesh(solid);
        _shell.EndMesh(shell);
        var contents = _contents.BeginMesh();
        var motorized = 0;
        for (var i = 0; i < vehicles.Length; i++)
        {
            var vehicle = vehicles[i];
            if (!vehicle.IsTrailer)
            {
                motorized = i + 1; // Trailers come last. Bicycles among them never smoke.
            }

            if (vehicle.IsPedalled)
            {
                continue;
            }

            if (!vehicle.IsTrailer)
            {
                AddEngine(ref contents, vehicle, i, alpha);
                AddFuel(ref contents, vehicle, alpha);
            }
            else
            {
                AddTankerFuel(ref contents, vehicle, alpha);
            }

            AddCargo(ref contents, vehicle, alpha);
        }

        _contents.EndMesh(contents);
        _smoke.Update(vehicles[..motorized], alpha, dt);
        _smokeRenderer.Build(_smoke, eye);

        foreach (var vehicle in vehicles)
        {
            if (vehicle.HeadlightsOn && !vehicle.IsTrailer)
            {
                vehicle.InterpolateBodywork(alpha, out var position, out var rotation);
                AddHeadlights(ref lights, vehicle.Definition.Lights, position, rotation);
            }
        }

        foreach (var vehicle in vehicles)
        {
            if (vehicle.Interior != null) // After every headlamp: these only take what is left of the budget.
            {
                InteriorMesh.AddLights(ref lights, vehicle, eye, alpha);
            }
        }
    }

    /// <summary>What may move in the beacons, after the kept prefix: a vehicle at rest stays in it with its beacon on. Off, each stops where it is.</summary>
    private void AddBeaconPlates(ref PropMeshBuilder shell, ReadOnlySpan<Vehicle> vehicles, float alpha, float dt)
    {
        var count = Math.Min(vehicles.Length, _beaconTimes.Length);
        for (var i = 0; i < count; i++)
        {
            var vehicle = vehicles[i];
            if (vehicle.Definition.Lights.Beacon is not { } beacon)
            {
                continue;
            }

            var lit = vehicle.BeaconLit;
            ref var time = ref _beaconTimes[i];
            if (lit)
            {
                time = (time + dt) % BeaconMesh.Period;
            }

            if (shell.Count + BeaconMesh.PlateVertexCount <= _shell.Capacity)
            {
                vehicle.InterpolateBodywork(alpha, out var position, out var rotation);
                BeaconMesh.AddPlates(ref shell, beacon, time, lit, Matrix4x4.CreateFromQuaternion(rotation) * Matrix4x4.CreateTranslation(position));
            }
        }
    }

    private void UpdateSteering(ReadOnlySpan<Vehicle> vehicles, DrivenVehicle driven, float alpha, float dt)
    {
        if (driven.Index >= 0)
        {
            var vehicle = vehicles[driven.Index];
            var target = WheelAngle(vehicle, alpha);
            if (driven.Index != _driven.Index)
            {
                _steering.Reset(target);
            }

            _steering.Update(target, vehicle.Controls.Steer != 0f, dt);
        }

        _driven = driven;
    }

    /// <summary>Turn of the steering wheel the front wheels ask for, radians.</summary>
    private static float WheelAngle(Vehicle vehicle, float alpha) =>
        vehicle.InterpolateSteering(alpha) * vehicle.Definition.Driver.Wheel.LockAngle * (MathF.PI / 180f);

    public void Upload(SDL_GPUCopyPass* copyPass)
    {
        _solid.Upload(copyPass);
        _shell.Upload(copyPass);
        _contents.Upload(copyPass);
        _lines.Upload(copyPass);
        _wheelRenderer.Upload(copyPass);
        _shaftRenderer.Upload(copyPass);
        _smokeRenderer.Upload(copyPass);
    }

    /// <summary>Opaque parts. Draw with the other opaque geometry.</summary>
    public void DrawOpaque(SDL_GPUCommandBuffer* cmd, SDL_GPURenderPass* pass, in Matrix4x4 viewProjection, in TerrainLighting lighting, in SceneLights lights)
    {
        _solid.Draw(cmd, pass, viewProjection, lighting, lights);
        _wheelRenderer.Begin(cmd, pass, viewProjection, lighting, lights);
        for (var v = 0; v < _vehicleCount; v++)
        {
            _wheelRenderer.Draw(cmd, pass, _wheelInstances.AsSpan(v * MaxWheelsPerVehicle, _wheelCounts[v]));
        }

        _shaftRenderer.Begin(cmd, pass, viewProjection, lighting, lights);
        for (var v = 0; v < _vehicleCount; v++)
        {
            _shaftRenderer.Draw(cmd, pass, _shaftInstances.AsSpan(v * MaxShaftsPerVehicle, _shaftCounts[v]));
        }
    }

    /// <summary>Translucent frame, then the body and frame edges on top, then the exhaust smoke. Draw after all opaque geometry.</summary>
    public void DrawTranslucent(SDL_GPUCommandBuffer* cmd, SDL_GPURenderPass* pass, in Matrix4x4 viewProjection, in TerrainLighting lighting, in SceneLights lights)
    {
        _contents.Draw(cmd, pass, viewProjection, lighting, lights); // Seen through the walls around it.
        _shell.Draw(cmd, pass, viewProjection, lighting, lights);
        _lines.Draw(cmd, pass, viewProjection);
        _smokeRenderer.Draw(cmd, pass, viewProjection, lighting);
    }

    public void Dispose()
    {
        _solid.Dispose();
        _shell.Dispose();
        _contents.Dispose();
        _lines.Dispose();
        _wheelRenderer.Dispose();
        _shaftRenderer.Dispose();
        _smokeRenderer.Dispose();
    }

    /// <summary>What the kept wheels of a vehicle were built from.</summary>
    private enum WheelCache : byte
    {
        None,
        RestingFar,
        RestingNear,
    }

    /// <summary>Pose, colour and squash of every wheel. A resting vehicle's are kept until it moves or the camera comes near.</summary>
    private void BuildWheels(ReadOnlySpan<Vehicle> vehicles, PhysicsWorld world, Vector3 eye, float alpha, float dt)
    {
        _vehicleCount = Math.Min(vehicles.Length, _wheelCounts.Length);
        Span<float> measured = stackalloc float[TireShape.Length];
        for (var v = 0; v < _vehicleCount; v++)
        {
            var vehicle = vehicles[v];
            vehicle.InterpolateBody(alpha, out var center, out _);
            var near = Vector3.DistanceSquared(center, eye) < DetailedTireDistance * DetailedTireDistance;
            var state = !vehicle.AtRest ? WheelCache.None : near ? WheelCache.RestingNear : WheelCache.RestingFar;
            if (state != WheelCache.None && state == _wheelCache[v])
            {
                continue;
            }

            _wheelCache[v] = state;
            var d = vehicle.Definition;
            _wheelCounts[v] = d.WheelCount <= MaxWheelsPerVehicle && !vehicle.IsCycle && !vehicle.IsTracked ? d.WheelCount : 0; // A cycle's are in its mesh: spokes. So are those in belts.
            var poses = _wheels.AsSpan(0, _wheelCounts[v]);
            if (poses.IsEmpty)
            {
                continue;
            }

            vehicle.Interpolate(alpha, out var position, out var rotation, poses);
            var body = Matrix4x4.CreateFromQuaternion(rotation) * Matrix4x4.CreateTranslation(position);
            for (var i = 0; i < poses.Length; i++)
            {
                ref var wheel = ref _wheelInstances[(v * MaxWheelsPerVehicle) + i];
                ref readonly var pose = ref poses[i];
                ref readonly var layout = ref vehicle.Layout[i];
                var size = d.Axles[layout.Axle].Wheel;
                wheel.Knuckle = Matrix4x4.CreateRotationZ(pose.Camber) * Matrix4x4.CreateRotationY(-pose.Steer) * Matrix4x4.CreateTranslation(pose.Center) * body;
                wheel.Size = new Vector4(size.Radius, size.Width * 0.5f, size.RimFlangeRadius, size.Radius - layout.RimDeflection);
                wheel.Motion = new Vector4(pose.Spin, MathF.Min(d.Tire.TreadDepth, (size.Radius - size.RimFlangeRadius) / 6f), 0f, 0f);
                wheel.TireColor = new Vector4(WheelLoadColors.Evaluate(pose.Load, vehicle.NominalWheelLoad, pose.InContact), 1f);
                wheel.RimColor = new Vector4(RimColor, 1f);
                TireShape.Measure(vehicle, i, pose, position, rotation, near ? world : null, measured);
                if (vehicle.BogieTracks is { Laid: > 0f } tracks)
                {
                    var under = tracks.Definition.Thickness * tracks.Lifted(tracks.Interpolate(alpha));
                    foreach (ref var distance in measured)
                    {
                        distance -= under; // The tire stands on them.
                    }
                }

                Span<float> shown = wheel.Ground;
                if (state != WheelCache.None || shown[0] == 0f)
                {
                    measured.CopyTo(shown); // At rest, or first shown.
                }
                else
                {
                    TireShape.Ease(shown, measured, vehicle.ForwardSpeed, dt);
                }
            }
        }
    }

    private void AddVehicle(ref PropMeshBuilder solid, ref PropMeshBuilder shell, Vehicle vehicle, int index, float alpha, float dt)
    {
        var d = vehicle.Definition;
        if (d.WheelCount > MaxWheelsPerVehicle || solid.Count + SolidVerticesPerVehicle > _solid.Capacity || shell.Count + ShellVerticesPerVehicle > _shell.Capacity)
        {
            return;
        }

        var wheels = _wheels.AsSpan(0, d.WheelCount);
        vehicle.Interpolate(alpha, out var position, out var rotation, wheels);
        var world = Matrix4x4.CreateFromQuaternion(rotation) * Matrix4x4.CreateTranslation(position);
        if (vehicle.IsCycle)
        {
            AddCycle(ref solid, ref shell, vehicle, index, wheels, alpha, world);
            return;
        }

        var bodywork = world; // Other than the undercarriage's on a turntable.
        if (d.Turret is { CarriesBody: true })
        {
            vehicle.InterpolateBodywork(alpha, out position, out rotation);
            bodywork = Matrix4x4.CreateFromQuaternion(rotation) * Matrix4x4.CreateTranslation(position);
        }

        shell.Alpha = FrameAlpha;
        AddBody(ref solid, ref shell, d, !vehicle.BedTaken && vehicle.Tipper == null && !d.CargoHinged, bodywork);
        foreach (var box in d.Chassis.Undercarriage)
        {
            AddEdges(world, box, EdgeColor);
        }

        if (vehicle.Tipper is { } tipper)
        {
            AddTipper(ref solid, ref shell, d, tipper, alpha, bodywork);
        }

        if (vehicle.Turret is { } turret)
        {
            AddTurret(ref solid, turret, alpha, world);
            if (turret.Definition.Leveling is { } leveling)
            {
                vehicle.InterpolatePlate(alpha, out var plateAt, out var plateTurn);
                var plate = Matrix4x4.CreateFromQuaternion(plateTurn) * Matrix4x4.CreateTranslation(plateAt);
                CabMountMesh.AddPlate(ref solid, d, leveling, world, plate);
                CabMountMesh.AddRam(ref solid, leveling, 0, world, plate);
                CabMountMesh.AddRam(ref solid, leveling, 1, world, plate);
            }
        }

        if (vehicle.IsTracked)
        {
            AddTracks(ref solid, ref shell, vehicle, index, wheels, alpha, world);
        }
        else
        {
            AddFrame(ref shell, d, world);
        }

        var hinged = world;
        if (vehicle.Articulation is { } articulation)
        {
            var turned = vehicle.InterpolateHinge(alpha);
            hinged = turned * world;
            AddHingedFrame(ref solid, ref shell, d, articulation.Definition.Turn(articulation.Interpolate(alpha)) * world, hinged, world);
            Straighten(d, turned, articulation.InterpolateRoll(alpha), wheels); // From here on, each wheel is in the space of its own frame.
            if (d.CargoHinged)
            {
                AddBarEdges(ref solid, hinged, d.Cargo.Center, d.Cargo.HalfExtents, CargoLineColor, CargoEdgeColor);
            }
        }

        for (var a = 0; !vehicle.IsTracked && a < d.Axles.Length; a++)
        {
            ref readonly var on = ref d.IsHinged(a) ? ref hinged : ref world;
            AddAxle(ref solid, ref shell, d, a, wheels, vehicle.Layout, DrivetrainMesh.DifferentialColor(vehicle, a), on);
            if (d.BogiePartner(a) <= a)
            {
                continue;
            }

            if (d.Axles[a].Suspension.Kind != SuspensionKind.WheelBogie)
            {
                AddBogie(ref solid, ref shell, d, a, wheels, on);
            }
            else if (vehicle.BogieTracks is { } worn && worn.Grown(worn.Interpolate(alpha)) is > 0f and var grown && index < _vehicleCount)
            {
                BogieMesh.AddTracks(ref solid, d, a, wheels, grown, _wheelInstances.AsSpan(index * MaxWheelsPerVehicle, d.WheelCount), _physics, vehicle.Scope, on);
            }
        }

        var engineOn = d.EngineHinged ? hinged : d.Chassis.Undercarriage.Length > 0 ? world : bodywork;
        AddLamps(ref solid, vehicle, bodywork, d.IsHingedAt(d.Lights.Tail.Forward) ? hinged : d.Chassis.Undercarriage.Length > 0 ? world : bodywork);
        if (d.Lights.Beacon is { } beacon)
        {
            BeaconMesh.Add(ref solid, ref shell, beacon, bodywork);
        }

        foreach (var winch in d.Winches)
        {
            TowingMesh.AddWinch(ref solid, winch, d.IsHinged(winch.Side) ? hinged : world);
        }

        foreach (var point in d.TowPoints)
        {
            TowingMesh.AddTowPoint(ref solid, point, d.IsHinged(point.Side) ? hinged : world);
        }

        foreach (var hitch in d.Hitches)
        {
            TowingMesh.AddHitch(ref solid, d, hitch, vehicle.HitchHeight(hitch), world);
        }

        if (vehicle.Interior is { } interior)
        {
            InteriorMesh.Add(ref solid, ref shell, d, interior, alpha, world);
            AddOpenings(d, interior, alpha, world);
        }

        if (d.Trailer is { } trailer)
        {
            if (trailer.Coupling.HasDrawbar())
            {
                AddDrawbar(ref shell, d, vehicle.Coupler, world);
            }

            TrailerMesh.Add(ref solid, vehicle, trailer, world);
            if (trailer.Deck != null)
            {
                DeckMesh.Add(ref solid, vehicle, alpha, world);
                foreach (var floor in vehicle.Floors)
                {
                    if (floor.CarriesWheels) // The neck: the rest is the body's own outline.
                    {
                        AddEdges(world, floor.Center - floor.HalfExtents, floor.Center + floor.HalfExtents, EdgeColor);
                    }
                }
            }

            return;
        }

        AddFuelSystem(ref solid, ref shell, d, engineOn);
        if (index < _layouts.Length)
        {
            AddDrivetrain(ref solid, ref shell, vehicle, index, wheels, alpha, dt, engineOn, world, hinged);
        }

        var wheelAngle = index == _driven.Index ? _steering.WheelAngle : WheelAngle(vehicle, alpha);
        CockpitMesh.AddSeat(ref solid, d.Driver, bodywork);
        CockpitMesh.AddSteeringWheel(ref solid, d.Driver, wheelAngle, bodywork);
        if (index == _driven.Index)
        {
            SeatedMannequinMesh.Add(ref solid, DriverPose.Place(d.Driver, wheelAngle, _steering.Left, _steering.Right), bodywork, MannequinMesh.DefaultColor, fromInside: _driven.FromInside);
        }
    }

    /// <summary>The look of a vehicle's frame: see-through beams and their edges.</summary>
    private void AddBeams(ref PropMeshBuilder shell, scoped ReadOnlySpan<CycleMesh.Beam> beams, in Matrix4x4 world)
    {
        shell.Alpha = FrameAlpha;
        foreach (ref readonly var beam in beams)
        {
            var place = beam.Place * world;
            var half = beam.HalfExtents;
            shell.AddBox(place, half, FrameColor);
            AddEdges(place, -half, half, FrameEdgeColor);
        }
    }

    /// <summary>Hull, road wheels and what holds them, and the belts round them.</summary>
    private void AddTracks(ref PropMeshBuilder solid, ref PropMeshBuilder shell, Vehicle vehicle, int index, ReadOnlySpan<WheelPose> wheels, float alpha, in Matrix4x4 world)
    {
        var d = vehicle.Definition;
        Span<TrackChassis.Piece> chassis = stackalloc TrackChassis.Piece[TrackChassis.MostBoxes];
        foreach (ref readonly var piece in chassis[..TrackChassis.Build(d, chassis)])
        {
            var place = piece.Place * world;
            shell.AddBox(place, piece.HalfExtents, FrameColor);
            AddEdges(place, -piece.HalfExtents, piece.HalfExtents, FrameEdgeColor);
        }

        for (var i = 0; i < wheels.Length; i++)
        {
            var size = d.Axles[i / 2].Wheel;
            var color = WheelLoadColors.Evaluate(wheels[i].Load, vehicle.NominalWheelLoad, wheels[i].InContact);
            TrackMesh.AddWheel(ref solid, wheels[i].Center, size.Radius, size.Width * 0.5f, -wheels[i].Spin, TankSegments, color, world);
        }

        for (var a = 0; a < d.Axles.Length; a++)
        {
            TrackMesh.AddSuspension(ref solid, d, a, wheels, world);
        }

        TrackMesh.AddCrossBeams(ref solid, d, vehicle.InterpolateFrames(alpha), world);
        var links = _links[index] > 0 ? _links[index] : _links[index] = TrackPath.LinkCount(d);
        Span<TrackCircle> circles = stackalloc TrackCircle[TrackPath.MostCircles];
        Span<Vector2> contacts = stackalloc Vector2[TrackPath.MostContacts];
        for (var side = 0; side < 2; side++)
        {
            var count = TrackPath.Circles(d, side, wheels, vehicle.InterpolateFrames(alpha), circles);
            var met = circles[..count];
            var run = vehicle.InterpolateBelt(side, alpha);
            TrackMesh.AddEnds(ref solid, d, side, met, run, world);
            TrackMesh.AddTrackFrame(ref solid, d, side, met, world);
            var bent = TrackPath.AddContacts(d, circles, count, contacts[..vehicle.BeltContacts(side, alpha, contacts)]);
            TrackMesh.AddBelt(ref solid, d, side, circles[..bent], run, links, world);
        }
    }

    private void AddCycle(ref PropMeshBuilder solid, ref PropMeshBuilder shell, Vehicle vehicle, int index, ReadOnlySpan<WheelPose> wheels, float alpha, in Matrix4x4 riding)
    {
        var d = vehicle.Definition;
        var lower = TireSquash.Lowered(vehicle); // On soft tires.
        var world = riding * Matrix4x4.CreateTranslation(0f, -lower, 0f);
        var pose = new CyclePose(d, wheels[0], wheels[2], vehicle.InterpolateCranks(alpha), vehicle.Posture);
        var bike = pose.Bike * world;
        CycleMesh.Add(ref solid, vehicle, pose, wheels, bike);
        Span<CycleMesh.Beam> beams = stackalloc CycleMesh.Beam[CycleMesh.MostBeams];
        AddBeams(ref shell, beams[..CycleMesh.Frame(d, pose, beams)], bike);
        AddBeams(ref shell, beams[..CycleMesh.RigidFork(d, pose.FrontHub, beams)], pose.Steering * bike);
        if (d.Cycle!.Motor is { } motor)
        {
            AddMotor(ref solid, ref shell, vehicle, motor, index, bike);
        }

        var on = vehicle.HeadlightsOn;
        solid.Emissive = on;
        AddLamp(ref solid, d.Lights.Head, 1f, pose.Steering * bike, on ? HeadGlowColor : HeadLensColor);
        AddLamp(ref solid, d.Lights.Tail, 1f, bike, on ? TailGlowColor : TailLensColor);
        solid.Emissive = false;
        if (index == _driven.Index)
        {
            SeatedMannequinMesh.Add(ref solid, pose.Rider(), world, MannequinMesh.DefaultColor, fromInside: _driven.FromInside);
        }
    }

    /// <summary>What goes with the engine of a motorcycle, but the engine itself (<see cref="AddEngine"/>), and its bodywork, see-through.</summary>
    private void AddMotor(ref PropMeshBuilder solid, ref PropMeshBuilder shell, Vehicle vehicle, MotorcycleDefinition motor, int index, in Matrix4x4 world)
    {
        var d = vehicle.Definition;
        if (index < _layouts.Length)
        {
            DrivetrainMesh.AddFixed(ref solid, ref shell, LayoutOf(vehicle, index), d.Engine, world);
        }

        shell.Alpha = TankAlpha;
        foreach (var tank in d.Fuel.Tanks)
        {
            shell.AddBox(Matrix4x4.CreateTranslation(tank.Position) * world, tank.HalfExtents, BodyColor);
            AddEdges(world, tank.Position - tank.HalfExtents, tank.Position + tank.HalfExtents, EdgeColor);
        }

        shell.Alpha = FrameAlpha;
        foreach (var panel in motor.Panels)
        {
            shell.AddBox(Matrix4x4.CreateTranslation(panel.Position) * world, panel.HalfExtents, BodyColor);
            AddEdges(world, panel.Position - panel.HalfExtents, panel.Position + panel.HalfExtents, EdgeColor);
        }
    }

    /// <summary>Everything from the engine to the wheels but the engine itself, and the shafts' instances. A resting vehicle's are kept like the rest of it.</summary>
    /// <param name="wheels">Each in the space of its own frame.</param>
    /// <param name="bodywork">Of the engine.</param>
    /// <param name="hinged">Of the hinged frame; the same as <paramref name="world"/> without one.</param>
    private void AddDrivetrain(ref PropMeshBuilder solid, ref PropMeshBuilder shell, Vehicle vehicle, int index, ReadOnlySpan<WheelPose> wheels, float alpha, float dt, in Matrix4x4 bodywork, in Matrix4x4 world, in Matrix4x4 hinged)
    {
        var d = vehicle.Definition;
        var layout = LayoutOf(vehicle, index);
        var motion = _motions[index] ??= new DrivetrainMotion(layout, d.WheelCount); // Once per vehicle.
        motion.Update(vehicle, wheels, dt);
        DrivetrainMesh.AddFixed(ref solid, ref shell, layout, d.Engine, bodywork);
        DrivetrainMesh.AddFan(ref solid, layout.Fan, motion.FanAngle, bodywork);
        if (d.Powertrain.Hydrostatic is { } hydrostatic && layout.Tracks == null)
        {
            shell.Alpha = OilTankAlpha;
            TrackDrivetrainMesh.AddOilTank(ref shell, new PartBox(hydrostatic.OilTank.Position, hydrostatic.OilTank.HalfExtents), bodywork);
            shell.Alpha = FrameAlpha;
        }

        var bay = d.Engine.Bay;
        AddBarEdges(ref solid, bodywork, bay.Position, bay.HalfExtents - new Vector3(BayInset), BayLineColor, BayEdgeColor);

        layout.Place(wheels, _shafts);
        var count = 0;
        for (var i = 0; i < layout.ShaftCount; i++)
        {
            ref readonly var shaft = ref _shafts[i];
            if (shaft.Radius <= 0f)
            {
                continue;
            }

            var axle = layout.AxleOf(i);
            var driven = axle < 0 || layout.TurnsWith(i, vehicle.FourWheelDrive) >= 0;
            ref readonly var on = ref layout.IsHinged(i) ? ref hinged : ref world;
            if (shaft.PinionAtStart || shaft.PinionAtEnd)
            {
                var color = DrivetrainMesh.DifferentialColor(vehicle, axle);
                var source = shaft.PinionAtStart ? DrivetrainMesh.DifferentialColor(vehicle, layout.SourceOf(axle)) : color;
                DrivetrainMesh.AddPinions(ref solid, shaft, source, color, on);
            }

            ref var instance = ref _shaftInstances[(index * MaxShaftsPerVehicle) + count++];
            instance.World = DrivetrainMesh.ShaftToVehicle(shaft) * on;
            instance.Shape = new Vector4(
                shaft.Radius,
                Vector3.Distance(shaft.Start, shaft.End),
                motion.Angles[i],
                driven ? DrivetrainMotion.StripeVisibility(motion.Speed(vehicle, i)) : 1f);
            instance.BaseColor = driven ? DrivetrainMesh.DrivenShaft : DrivetrainMesh.IdleShaft;
            instance.StripeColor = driven ? DrivetrainMesh.DrivenStripe : DrivetrainMesh.IdleStripe;
        }

        if (vehicle.Articulation is { } articulation && layout.HingeShaft >= 0)
        {
            DrivetrainMesh.AddJoint(ref solid, _shafts[layout.HingeShaft], articulation.Definition.Yaw(articulation.Interpolate(alpha)), world);
        }

        if (layout.Tracks is { } drive)
        {
            count = AddTrackDrivetrain(ref solid, ref shell, vehicle, index, drive, bodywork, world);
        }

        _shaftCounts[index] = count;
    }

    /// <summary>From the gearbox or the pump to the sprockets. Returns how many shafts turn.</summary>
    private int AddTrackDrivetrain(ref PropMeshBuilder solid, ref PropMeshBuilder shell, Vehicle vehicle, int index, TrackDrivetrain drive, in Matrix4x4 bodywork, in Matrix4x4 world)
    {
        var d = vehicle.Definition;
        TrackDrivetrainMesh.AddSteeringUnit(ref solid, drive, world);
        TrackDrivetrainMesh.AddFinalDrives(ref solid, drive, world);
        TrackDrivetrainMesh.AddMotors(ref solid, drive, world);
        TrackDrivetrainMesh.AddHoses(ref solid, drive, bodywork, world);
        TrackDrivetrainMesh.AddTurntable(ref solid, d, world);
        shell.Alpha = OilTankAlpha;
        TrackDrivetrainMesh.AddOilTank(ref shell, drive, bodywork);
        shell.Alpha = FrameAlpha;
        if (drive.SteeringUnit == null)
        {
            return 0;
        }

        var radius = d.Tracks!.Driving.Radius;
        var (left, right) = (vehicle.InterpolateBelt(0, 1f) / radius, vehicle.InterpolateBelt(1, 1f) / radius);
        var (leftSpeed, rightSpeed) = (vehicle.BeltSpeed(0) / radius, vehicle.BeltSpeed(1) / radius);
        var final = d.Powertrain.FinalDrive;
        var at = index * MaxShaftsPerVehicle;
        Shaft(ref _shaftInstances[at], drive.MainShaft, (left + right) * 0.5f * final, (leftSpeed + rightSpeed) * 0.5f * final, world);
        Shaft(ref _shaftInstances[at + 1], drive.CrossShafts[0], left, leftSpeed, world);
        Shaft(ref _shaftInstances[at + 2], drive.CrossShafts[1], right, rightSpeed, world);
        return 3;

        static void Shaft(ref ShaftInstance instance, in ShaftPose shaft, float angle, float speed, in Matrix4x4 world)
        {
            instance.World = DrivetrainMesh.ShaftToVehicle(shaft) * world;
            instance.Shape = new Vector4(shaft.Radius, Vector3.Distance(shaft.Start, shaft.End), MathF.IEEERemainder(angle, MathF.Tau), DrivetrainMotion.StripeVisibility(speed));
            instance.BaseColor = DrivetrainMesh.DrivenShaft;
            instance.StripeColor = DrivetrainMesh.DrivenStripe;
        }
    }

    private DrivetrainLayout LayoutOf(Vehicle vehicle, int index) => _layouts[index] ??= new DrivetrainLayout(vehicle.Definition); // Once per vehicle.

    /// <summary>Rebuilt every frame, vehicles at rest too: its colour changes with its state.</summary>
    private void AddEngine(ref PropMeshBuilder contents, Vehicle vehicle, int index, float alpha)
    {
        if (index >= _layouts.Length || contents.Count + DrivetrainMesh.EngineVertexCount > _contents.Capacity)
        {
            return;
        }

        vehicle.InterpolateEngine(alpha, out var position, out var rotation);
        var world = Matrix4x4.CreateFromQuaternion(rotation) * Matrix4x4.CreateTranslation(position);
        DrivetrainMesh.AddEngine(ref contents, LayoutOf(vehicle, index), vehicle, world);
    }

    /// <summary>Tanks barely visible around their fuel, the opaque flap on the body, and a line from it to the nearest tank.</summary>
    private void AddFuelSystem(ref PropMeshBuilder solid, ref PropMeshBuilder shell, VehicleDefinition d, in Matrix4x4 world)
    {
        shell.Alpha = TankAlpha;
        foreach (var tank in d.Fuel.Tanks)
        {
            var half = tank.HalfExtents;
            if (tank.Shape == FuelTankShape.Cylinder)
            {
                shell.AddCylinder(LyingAlong(tank.Position) * world, half.X, half.Z, TankSegments, BodyColor, BodyColor, BodyColor);
            }
            else
            {
                shell.AddBox(Matrix4x4.CreateTranslation(tank.Position) * world, half, BodyColor);
            }
        }

        shell.Alpha = FrameAlpha;
        var flap = d.Fuel.Filler;
        solid.AddBox(Matrix4x4.CreateTranslation(flap.Position) * world, flap.HalfExtents(d.Chassis), FlapColor);
        _lines.AddLine(Vector3.Transform(flap.Position, world), Vector3.Transform(d.Fuel.NeckEnd, world), NeckColor);
    }

    /// <summary>Fuel in every tank, as full as the vehicle.</summary>
    private void AddFuel(ref PropMeshBuilder fuel, Vehicle vehicle, float alpha)
    {
        var d = vehicle.Definition.Fuel;
        if (vehicle.FuelEmpty || fuel.Count + (d.Tanks.Length * FuelMesh.CylinderVertexCount(TankSegments)) > _contents.Capacity)
        {
            return;
        }

        vehicle.InterpolateEngine(alpha, out var position, out var rotation); // The tanks are on its frame.
        var world = Matrix4x4.CreateFromQuaternion(rotation) * Matrix4x4.CreateTranslation(position);
        var share = vehicle.Fuel / d.ShapeVolume;
        foreach (var tank in d.Tanks)
        {
            var half = tank.HalfExtents;
            var height = tank.FuelHeight(share);
            if (tank.Shape == FuelTankShape.Cylinder)
            {
                FuelMesh.AddCylinder(ref fuel, LyingAlong(tank.Position) * world, half.X, half.Z, height, TankSegments);
            }
            else
            {
                FuelMesh.AddBox(ref fuel, Matrix4x4.CreateTranslation(tank.Position) * world, half, height);
            }
        }
    }

    /// <summary>Goods on the floor of the cargo box, as high as their volume.</summary>
    private void AddCargo(ref PropMeshBuilder contents, Vehicle vehicle, float alpha)
    {
        if (vehicle.Cargo.Contents.Units == 0 || vehicle.Cargo.Only != null || contents.Count + PropMeshBuilder.BoxVertexCount > _contents.Capacity)
        {
            return;
        }

        vehicle.InterpolateCargo(alpha, out var position, out var rotation);
        var world = Matrix4x4.CreateFromQuaternion(rotation) * Matrix4x4.CreateTranslation(position);
        if (vehicle.Tipper is { } tipper)
        {
            world = tipper.Definition.Tilt(tipper.Interpolate(alpha)) * world;
        }

        var (center, half) = vehicle.Definition.Cargo.Filled(vehicle.Cargo.VolumeShare);
        var before = contents.Alpha;
        contents.Alpha = CargoAlpha;
        contents.AddBox(Matrix4x4.CreateTranslation(center) * world, half * CargoGap, CargoColor);
        contents.Alpha = before;
    }

    /// <summary>Local X onto the vehicle's length, at <paramref name="center"/>.</summary>
    internal static Matrix4x4 LyingAlong(Vector3 center) => Matrix4x4.CreateRotationY(MathF.PI * 0.5f) * Matrix4x4.CreateTranslation(center);

    /// <summary>Lamp faces: head and tail lamps glow while the headlights are on.</summary>
    private static void AddLamps(ref PropMeshBuilder solid, Vehicle vehicle, in Matrix4x4 world, in Matrix4x4 rear)
    {
        var lights = vehicle.Definition.Lights;
        var on = vehicle.HeadlightsOn;
        solid.Emissive = on;
        for (var side = -1f; side <= 1f; side += 2f)
        {
            if (!vehicle.IsTrailer)
            {
                AddLamp(ref solid, lights.Head, side, world, on ? HeadGlowColor : HeadLensColor);
            }

            AddLamp(ref solid, lights.Tail, side, rear, on ? TailGlowColor : TailLensColor);
        }

        solid.Emissive = false;
    }

    internal static void AddLamp(ref PropMeshBuilder solid, LampDefinition lamp, float side, in Matrix4x4 world, Vector3 color) =>
        solid.AddBox(Matrix4x4.CreateTranslation(lamp.Position(side)) * world, new Vector3(lamp.Width * 0.5f, lamp.FaceHeight * 0.5f, lamp.Depth * 0.5f), color);

    /// <summary>One spot per headlamp, pitched down by <see cref="LightsDefinition.HeadPitch"/>.</summary>
    private static void AddHeadlights(ref SceneLights lights, LightsDefinition d, Vector3 position, Quaternion rotation)
    {
        var pitch = d.HeadPitch * (MathF.PI / 180f);
        var direction = Vector3.Transform(new Vector3(0f, -MathF.Sin(pitch), -MathF.Cos(pitch)), rotation);
        var inner = d.HeadInnerAngle * (MathF.PI / 180f);
        var outer = d.HeadOuterAngle * (MathF.PI / 180f);
        for (var side = d.Head.Offset > 0f ? -1f : 1f; side <= 1f; side += 2f) // One lamp in the middle, one spot.
        {
            var lamp = position + Vector3.Transform(d.Head.Position(side), rotation);
            lights.TryAddSpot(lamp, direction, d.HeadRange, inner, outer, HeadlightColor * d.HeadIntensity);
        }
    }

    /// <summary>
    /// Lower body over the whole length, sitting on the frame rails if any, the cab on top of it, the other boxes, then the cargo box in yellow. Edges
    /// only: no faces, so everything underneath stays visible.
    /// </summary>
    /// <param name="takesGoods">False for a bed that holds a trailer's gooseneck, or tips: no cargo box.</param>
    private void AddBody(ref PropMeshBuilder solid, ref PropMeshBuilder shell, VehicleDefinition d, bool takesGoods, in Matrix4x4 world)
    {
        var c = d.Chassis;
        var half = c.Width * 0.5f;
        if (d.IsOneVolume)
        {
            Span<(Vector3 A, Vector3 B)> outline = stackalloc (Vector3, Vector3)[VanOutline.MostSegments];
            foreach (var (a, b) in outline[..VanOutline.Build(d, outline)])
            {
                _lines.AddLine(Vector3.Transform(a, world), Vector3.Transform(b, world), EdgeColor);
            }
        }
        else
        {
            AddEdges(world, new Vector3(-half, d.BodyBottom, -c.LowerForward - (c.LowerLength * 0.5f)), new Vector3(half, c.BeltHeight, -c.LowerForward + (c.LowerLength * 0.5f)), EdgeColor);
        }

        if (d.Trailer == null && d.Category != VehicleCategory.Van)
        {
            var cabCenter = -c.BodyForward - c.CabForward;
            AddEdges(world, new Vector3(c.CabOffset - d.CabHalfWidth, c.BeltHeight, cabCenter - (c.CabLength * 0.5f)), new Vector3(c.CabOffset + d.CabHalfWidth, c.Height, cabCenter + (c.CabLength * 0.5f)), EdgeColor);
        }

        if (d.Trailer?.Body == TrailerBody.Curtain)
        {
            AddPosts(world, c.BodyForward, c.Length, c.Width, c.CollisionBottom, c.BeltHeight);
        }

        foreach (var box in c.Boxes)
        {
            if (d.Trailer?.Body == TrailerBody.Tank)
            {
                AddTank(ref shell, box, world);
                continue;
            }

            AddEdges(world, new Vector3(box.Offset - (box.Width * 0.5f), box.Bottom, -box.Forward - (box.Length * 0.5f)), new Vector3(box.Offset + (box.Width * 0.5f), box.Top, -box.Forward + (box.Length * 0.5f)), EdgeColor);
            if (box.Curtain)
            {
                AddPosts(world, box.Forward, box.Length, box.Width, box.Bottom, box.Top);
            }
        }

        if (d.LoadsGoods && takesGoods)
        {
            AddBarEdges(ref solid, world, d.Cargo.Center, d.Cargo.HalfExtents, CargoLineColor, CargoEdgeColor);
        }
    }

    /// <summary>The other frame of an articulated vehicle, its hinge and the rams that fold it.</summary>
    /// <param name="joint">The space of what steers with the hinged frame but does not roll.</param>
    /// <param name="hinged">That of the hinged frame.</param>
    private void AddHingedFrame(ref PropMeshBuilder solid, ref PropMeshBuilder shell, VehicleDefinition d, in Matrix4x4 joint, in Matrix4x4 hinged, in Matrix4x4 world)
    {
        var hinge = d.Articulation!;
        Span<PartBox> beams = stackalloc PartBox[ArticulationMesh.FrameBoxCount];
        ArticulationMesh.FrameBoxes(d, beams);
        foreach (ref readonly var beam in beams)
        {
            shell.AddBox(Matrix4x4.CreateTranslation(beam.Center) * hinged, beam.HalfExtents, FrameColor);
            AddEdges(hinged, beam.Min, beam.Max, FrameEdgeColor);
        }

        foreach (var box in hinge.Boxes)
        {
            AddEdges(hinged, box, EdgeColor);
        }

        ArticulationMesh.AddHinge(ref solid, hinge, world, joint, hinged);
        Matrix4x4.Invert(world, out var back);
        var turned = joint * back;
        foreach (var ram in hinge.Rams)
        {
            var pose = RamPose.Of(ram, turned, hinge.ShutLength(ram));
            ArticulationMesh.AddBarrel(ref solid, ram, pose, world);
            ArticulationMesh.AddRod(ref solid, ram, pose.Mouth, pose.Tip, world);
        }
    }

    /// <summary>The wheels of the hinged frame, from the space of the main one back to that of their own, where they stand straight.</summary>
    /// <param name="turned">Where the hinged frame is, in vehicle space.</param>
    private static void Straighten(VehicleDefinition d, in Matrix4x4 turned, float roll, Span<WheelPose> wheels)
    {
        Matrix4x4.Invert(turned, out var back);
        for (var i = 0; i < wheels.Length; i++)
        {
            if (d.IsHinged(i / 2))
            {
                wheels[i].Center = Vector3.Transform(wheels[i].Center, back);
                wheels[i].Steer = 0f;
                wheels[i].Camber -= roll;
            }
        }
    }

    private void AddEdges(in Matrix4x4 world, BodyBoxDefinition box, uint color) => AddEdges(
        world,
        new Vector3(box.Offset - (box.Width * 0.5f), box.Bottom, -box.Forward - (box.Length * 0.5f)),
        new Vector3(box.Offset + (box.Width * 0.5f), box.Top, -box.Forward + (box.Length * 0.5f)),
        color);

    /// <summary>A turret of its own boxes, where it points: a body on its undercarriage is drawn as the body.</summary>
    private void AddTurret(ref PropMeshBuilder solid, Turret turret, float alpha, in Matrix4x4 world)
    {
        var d = turret.Definition;
        if (d.CarriesBody)
        {
            return;
        }

        var turned = turret.Turn(turret.Interpolate(alpha)) * world;
        foreach (var box in d.Boxes)
        {
            Box(box, turned);
        }

        if (d.Barrel is { } barrel)
        {
            Box(barrel, turned);
        }

        TrackDrivetrainMesh.AddRing(ref solid, d, turned);

        void Box(BodyBoxDefinition box, in Matrix4x4 at)
        {
            var middle = -d.Forward - box.Forward;
            AddEdges(at, new Vector3(box.Offset - (box.Width * 0.5f), box.Bottom, middle - (box.Length * 0.5f)), new Vector3(box.Offset + (box.Width * 0.5f), box.Top, middle + (box.Length * 0.5f)), EdgeColor);
        }
    }

    /// <summary>Edges of the doors in the walls, where they are. Glass has none: its own shape shows.</summary>
    private void AddOpenings(VehicleDefinition d, VehicleInterior interior, float alpha, in Matrix4x4 world)
    {
        var room = d.Interior!;
        Span<(Vector3 A, Vector3 B)> edges = stackalloc (Vector3, Vector3)[4];
        for (var i = 0; i < room.Doors.Length; i++)
        {
            var door = room.Doors[i];
            for (var leaf = 0; door.IsExterior && leaf < door.LeafCount; leaf++)
            {
                VanOutline.Rectangle(DoorShape.Face(door, DoorShape.Leaf(d, door, leaf, interior.Open(i, leaf, alpha))), edges);
                foreach (var (a, b) in edges)
                {
                    _lines.AddLine(Vector3.Transform(a, world), Vector3.Transform(b, world), EdgeColor);
                }
            }
        }
    }

    /// <summary>Between the front and rear walls of a curtain-sided body: the posts that hold its roof.</summary>
    private void AddPosts(in Matrix4x4 world, float forward, float length, float width, float bottom, float top)
    {
        var bays = BodyBoxDefinition.CurtainBays(length);
        for (var post = 1; post < bays; post++)
        {
            var z = -forward + (length * ((post / (float)bays) - 0.5f));
            for (var side = -1f; side <= 1f; side += 2f)
            {
                var foot = new Vector3(side * width * 0.5f, bottom, z);
                _lines.AddLine(Vector3.Transform(foot, world), Vector3.Transform(foot with { Y = top }, world), EdgeColor);
            }
        }
    }

    /// <summary>The cylinder of radius 1 along X onto the oval tank filling <paramref name="box"/>.</summary>
    private static Matrix4x4 TankSpace(BodyBoxDefinition box) =>
        LyingAlong(Vector3.Zero) * Matrix4x4.CreateScale(box.Width * 0.5f, (box.Top - box.Bottom) * 0.5f, 1f) * Matrix4x4.CreateTranslation(0f, (box.Top + box.Bottom) * 0.5f, -box.Forward);

    /// <summary>What a tanker carries, up to the level of its volume.</summary>
    private void AddTankerFuel(ref PropMeshBuilder contents, Vehicle vehicle, float alpha)
    {
        if (vehicle.Cargo.Only == null || vehicle.Cargo.Contents.Units == 0 || contents.Count + FuelMesh.CylinderVertexCount(TankSegments) > _contents.Capacity)
        {
            return;
        }

        vehicle.InterpolateBodywork(alpha, out var position, out var rotation);
        var world = Matrix4x4.CreateFromQuaternion(rotation) * Matrix4x4.CreateTranslation(position);
        var tank = vehicle.Definition.Cargo;
        var half = tank.HalfExtents;
        var space = LyingAlong(Vector3.Zero) * Matrix4x4.CreateScale(half.X, half.Y, 1f) * Matrix4x4.CreateTranslation(tank.Center) * world;
        FuelMesh.AddCylinder(ref contents, space, 1f, half.Z, 2f * OvalTank.Level(vehicle.Cargo.VolumeShare), TankSegments);
    }

    /// <summary>An oval tank filling <paramref name="box"/>, see-through like the fuel station's, with its hoops and the seams along it in the colour of cargo.</summary>
    private void AddTank(ref PropMeshBuilder shell, BodyBoxDefinition box, in Matrix4x4 world)
    {
        const int Hoops = 5;
        const int Seams = 4; // One every so many segments.
        var half = new Vector2(box.Width, box.Top - box.Bottom) * 0.5f;
        var center = new Vector3(0f, (box.Top + box.Bottom) * 0.5f, -box.Forward);
        var before = shell.Alpha;
        shell.Alpha = FuelStationMesh.TankAlpha;
        shell.AddCylinder(TankSpace(box) * world, 1f, box.Length * 0.5f, TankSegments, FuelStationMesh.ShellColor, FuelStationMesh.ShellColor, FuelStationMesh.ShellColor);
        shell.Alpha = before;
        for (var s = 0; s < TankSegments; s++)
        {
            var (sin0, cos0) = MathF.SinCos(MathF.Tau * s / TankSegments);
            var (sin1, cos1) = MathF.SinCos(MathF.Tau * (s + 1) / TankSegments);
            var from = center + new Vector3(cos0 * half.X, sin0 * half.Y, -box.Length * 0.5f);
            var to = center + new Vector3(cos1 * half.X, sin1 * half.Y, -box.Length * 0.5f);
            for (var hoop = 0; hoop < Hoops; hoop++)
            {
                var along = new Vector3(0f, 0f, box.Length * hoop / (Hoops - 1));
                _lines.AddLine(Vector3.Transform(from + along, world), Vector3.Transform(to + along, world), CargoLineColor);
            }

            if (s % Seams == 0)
            {
                _lines.AddLine(Vector3.Transform(from, world), Vector3.Transform(from + new Vector3(0f, 0f, box.Length), world), CargoLineColor);
            }
        }
    }

    /// <summary>A bed where it stands, its goods' box with it, its tailgate, and the rams between it and the frame.</summary>
    private void AddTipper(ref PropMeshBuilder solid, ref PropMeshBuilder shell, VehicleDefinition d, Tipper tipper, float alpha, in Matrix4x4 world)
    {
        var on = tipper.Definition;
        var tilt = on.Tilt(tipper.Interpolate(alpha));
        var tilted = tilt * world;
        var bed = on.Bed;
        AddEdges(tilted, new Vector3(bed.Offset - (bed.Width * 0.5f), bed.Bottom, -bed.Forward - (bed.Length * 0.5f)), new Vector3(bed.Offset + (bed.Width * 0.5f), bed.Top, -bed.Forward + (bed.Length * 0.5f)), EdgeColor);
        for (var side = 0; on.Beams != null && side < 2; side++)
        {
            var (center, size) = on.Beam(side);
            shell.AddBox(Matrix4x4.CreateTranslation(center) * tilted, size, FrameColor);
            AddEdges(tilted, center - size, center + size, FrameEdgeColor);
        }

        AddBarEdges(ref solid, tilted, d.Cargo.Center, d.Cargo.HalfExtents, CargoLineColor, CargoEdgeColor);
        TipperMesh.AddAxis(ref solid, on, world);
        foreach (var ram in on.Rams)
        {
            var pose = RamPose.Of(ram, tilt);
            TipperMesh.AddBarrel(ref solid, ram, pose, world);
            TipperMesh.AddRod(ref solid, ram, pose.Mouth, pose.Tip, world, tilted);
        }

        if (tipper.Gate is not { } gate)
        {
            return;
        }

        TipperMesh.AddHinge(ref solid, on, tilted);
        var half = TipperMesh.GateHalfExtents(on);
        var place = Matrix4x4.CreateTranslation(on.Gate.Center) * on.Swing(gate.Interpolate(alpha)) * tilted;
        shell.AddBox(place, half, BodyColor);
        AddEdges(place, -half, half, EdgeColor);
    }

    /// <summary>Bars along the 12 edges of a box, unlit; and lines in them, which stay visible from afar.</summary>
    private void AddBarEdges(ref PropMeshBuilder solid, in Matrix4x4 world, Vector3 center, Vector3 half, uint lineColor, Vector3 color)
    {
        AddEdges(world, center - half, center + half, lineColor);
        var before = solid.Emissive;
        solid.Emissive = true;
        for (var i = 0; i < 4; i++)
        {
            var a = (i & 1) == 0 ? -1f : 1f;
            var b = (i & 2) == 0 ? -1f : 1f;
            Bar(ref solid, world, new Vector3(0f, a * half.Y, b * half.Z), new Vector3(half.X + BarHalf, BarHalf, BarHalf));
            Bar(ref solid, world, new Vector3(a * half.X, 0f, b * half.Z), new Vector3(BarHalf, half.Y - BarHalf, BarHalf));
            Bar(ref solid, world, new Vector3(a * half.X, b * half.Y, 0f), new Vector3(BarHalf, BarHalf, half.Z - BarHalf));
        }

        solid.Emissive = before;

        void Bar(ref PropMeshBuilder mesh, in Matrix4x4 at, Vector3 offset, Vector3 size) =>
            mesh.AddBox(Matrix4x4.CreateTranslation(center + offset) * at, size, color);
    }

    /// <summary>Ladder frame under the body: two rails, crossmembers at both ends and over each axle.</summary>
    private void AddFrame(ref PropMeshBuilder shell, VehicleDefinition d, in Matrix4x4 world)
    {
        Span<PartBox> boxes = stackalloc PartBox[MaxFrameBoxes];
        foreach (ref readonly var box in boxes[..FrameBoxes(d, boxes)])
        {
            shell.AddBox(Matrix4x4.CreateTranslation(box.Center) * world, box.HalfExtents, FrameColor);
            AddEdges(world, box.Min, box.Max, FrameEdgeColor);
        }
    }

    /// <summary>A trailer's drawbar: two beams of its frame, from the front of the rails or hangers under them to its coupler. They look like the rest of it.</summary>
    private void AddDrawbar(ref PropMeshBuilder shell, VehicleDefinition d, Vector3 coupler, in Matrix4x4 world)
    {
        for (var side = -1f; side <= 1f; side += 2f)
        {
            AddFrameBox(ref shell, Vehicle.DrawbarBeam(d, coupler, side), world);
            if (d.Trailer!.DrawbarRoot is { } root)
            {
                AddFrameBox(ref shell, Vehicle.DrawbarHanger(d, root, side), world);
            }
        }

        void AddFrameBox(ref PropMeshBuilder mesh, in ColliderBox box, in Matrix4x4 at)
        {
            var placed = Matrix4x4.CreateFromQuaternion(box.Rotation) * Matrix4x4.CreateTranslation(box.Center) * at;
            mesh.AddBox(placed, box.HalfExtents, FrameColor);
            AddEdges(placed, -box.HalfExtents, box.HalfExtents, FrameEdgeColor);
        }
    }

    /// <summary>Two rails, then the crossmembers at both ends and over each axle. Returns how many boxes were written, at most <see cref="MaxFrameBoxes"/>.</summary>
    internal static int FrameBoxes(VehicleDefinition d, Span<PartBox> boxes)
    {
        var c = d.Chassis;
        var top = d.RailsTop;
        var bottom = d.RailsBottom;
        var ends = d.RailEnds;
        var bare = c.BareFrame > 0f;
        var front = -ends.Front + (d.Trailer != null ? 0f : FrameInset);
        var rear = -ends.Rear - (bare ? 0f : FrameInset);
        var count = 0;
        boxes[count++] = Between(new Vector3(-RailOuter, bottom, front), new Vector3(-RailInner, top, rear));
        boxes[count++] = Between(new Vector3(RailInner, bottom, front), new Vector3(RailOuter, top, rear));
        boxes[count++] = Crossmember(front + (CrossmemberLength * 0.5f));
        boxes[count++] = bare
            ? Between(new Vector3(-RailOuter, top - ChassisDefinition.FrameEndHeight, rear - 0.02f), new Vector3(RailOuter, top, rear))
            : Crossmember(rear - (CrossmemberLength * 0.5f));
        for (var a = 0; a < d.Axles.Length; a++)
        {
            if (!d.IsHinged(a))
            {
                boxes[count++] = Crossmember(-d.Axles[a].Forward);
            }
        }

        if (bare)
        {
            // The bar that holds the tail lamps, out to the sides behind the wheels.
            var tail = d.Lights.Tail;
            var reach = tail.Offset + (tail.Width * 0.5f);
            boxes[count++] = Between(new Vector3(-reach, tail.Height - 0.05f, rear - 0.06f), new Vector3(reach, tail.Height + 0.05f, rear - 0.021f));
        }

        return count;

        PartBox Crossmember(float z) =>
            Between(new Vector3(-RailInner, bottom, z - (CrossmemberLength * 0.5f)), new Vector3(RailInner, top, z + (CrossmemberLength * 0.5f)));

        static PartBox Between(Vector3 min, Vector3 max) => new((min + max) * 0.5f, (max - min) * 0.5f);
    }

    /// <summary>The 12 edges of the box <paramref name="min"/>..<paramref name="max"/>, in vehicle space.</summary>
    private void AddEdges(in Matrix4x4 world, Vector3 min, Vector3 max, uint color)
    {
        const float Lift = 0.006f; // Off the faces it outlines, against z-fighting.
        min -= new Vector3(Lift);
        max += new Vector3(Lift);
        Span<Vector3> c = stackalloc Vector3[8];
        for (var i = 0; i < 8; i++)
        {
            c[i] = Vector3.Transform(new Vector3((i & 1) == 0 ? min.X : max.X, (i & 2) == 0 ? min.Y : max.Y, (i & 4) == 0 ? min.Z : max.Z), world);
        }

        for (var i = 0; i < 8; i++)
        {
            for (var bit = 1; bit < 8; bit <<= 1)
            {
                if ((i & bit) == 0)
                {
                    _lines.AddLine(c[i], c[i | bit], color);
                }
            }
        }
    }

    internal static void AddAxle(ref PropMeshBuilder solid, ref PropMeshBuilder shell, VehicleDefinition d, int axleIndex, scoped ReadOnlySpan<WheelPose> wheels, scoped ReadOnlySpan<WheelLayout> layout, Vector3 differentialColor, in Matrix4x4 world, SpringTraces? traces = null)
    {
        var axle = d.Axles[axleIndex];
        ref readonly var left = ref wheels[axleIndex * 2];
        ref readonly var right = ref wheels[(axleIndex * 2) + 1];

        if (axle.Suspension.Kind == SuspensionKind.WheelBogie)
        {
            if (d.BogiePartner(axleIndex) > axleIndex) // The second one goes with the first.
            {
                BogieMesh.Add(ref solid, d, axleIndex, wheels, world);
                solid.AddSphere(Vector3.Transform(BogieShape.Pivot(d, axleIndex), world), DrivetrainLayout.BogieDifferentialRadius, SphereRings, SphereSegments, differentialColor);
            }
        }
        else if (axle.Suspension.IsBeam)
        {
            AddSolidAxle(ref solid, ref shell, d, axleIndex, left, right, differentialColor, world, traces);
        }
        else if (axle.Suspension.Spring == SpringKind.RubberTorsion)
        {
            AddTorsionAxle(ref solid, d, axle, left, right, world);
        }
        else
        {
            AddIndependentCorner(ref solid, ref shell, d, axle, left, layout[axleIndex * 2].Side, world, traces);
            AddIndependentCorner(ref solid, ref shell, d, axle, right, layout[(axleIndex * 2) + 1].Side, world, traces);
            if (d.HasDifferential(axleIndex))
            {
                var center = new Vector3(0f, axle.Wheel.Radius + UnderbodyPart.FrameDifferentialLift, left.Center.Z);
                solid.AddSphere(Vector3.Transform(center, world), UnderbodyPart.FrameDifferentialRadius, SphereRings, SphereSegments, differentialColor);
            }
        }
    }

    /// <summary>Rubber torsion axle: a square tube fixed under the body, and at each end the arm its wheel trails on.</summary>
    private static void AddTorsionAxle(ref PropMeshBuilder solid, VehicleDefinition d, AxleDefinition axle, in WheelPose left, in WheelPose right, in Matrix4x4 world)
    {
        const float Half = UnderbodyPart.TorsionTube;
        var end = UnderbodyPart.TorsionTubeHalfLength(axle);
        var tube = new Vector3(0f, axle.Wheel.Radius + UnderbodyPart.TorsionLift, -axle.Forward - UnderbodyPart.TorsionArm);
        solid.AddBox(Matrix4x4.CreateTranslation(tube) * world, new Vector3(end - 0.03f, Half, Half), AxleColor);
        for (var side = -1f; side <= 1f; side += 2f)
        {
            var hub = (side < 0f ? left : right).Center;
            var pivot = tube with { X = side * end };
            var arm = hub with { X = pivot.X } - pivot;
            var turn = Matrix4x4.CreateRotationX(MathF.Atan2(-arm.Y, arm.Z));
            solid.AddBox(turn * Matrix4x4.CreateTranslation(pivot + (arm * 0.5f)) * world, new Vector3(0.02f, 0.03f, (arm.Length() * 0.5f) + 0.03f), LeafColor);
            solid.AddRod(Vector3.Transform(hub with { X = pivot.X }, world), Vector3.Transform(hub, world), 0.02f, TubeSides, AxleColor); // Stub axle.
            solid.AddRod(Vector3.Transform(pivot with { X = side * (end - 0.12f) }, world), Vector3.Transform(pivot with { X = side * (end - 0.03f) }, world), Half * 1.2f, TubeSides, RubberColor); // The cords, where the arm goes in.
            var hanger = new Vector3(side * (RailInner + RailOuter) * 0.5f, (tube.Y + Half + d.FrameBottom) * 0.5f, tube.Z);
            solid.AddBox(Matrix4x4.CreateTranslation(hanger) * world, new Vector3(0.02f, MathF.Max(d.FrameBottom - tube.Y - Half, 0.01f) * 0.5f, Half * 1.4f), MountColor);
        }
    }

    /// <summary>Double wishbone: two arms from the rail to the wheel, a vertical coil spring from the lower arm to a tower.</summary>
    private static void AddIndependentCorner(ref PropMeshBuilder solid, ref PropMeshBuilder shell, VehicleDefinition d, AxleDefinition axle, in WheelPose pose, float side, in Matrix4x4 world, SpringTraces? traces = null)
    {
        var z = pose.Center.Z;
        var ballX = side * ((axle.Track * 0.5f) - (axle.Wheel.Width * 0.5f) - UnderbodyPart.BallJointInset); // Ball joints, just inboard of the wheel.
        var pivot = axle.Suspension.ArmPivot;
        var pivotX = side * pivot;
        var scale = UnderbodyPart.Scale(axle.Wheel);
        var restY = axle.Wheel.Radius; // Wheel centre height at nominal ride.
        var lowerBall = new Vector3(ballX, pose.Center.Y + UnderbodyPart.WishboneHeight, z);
        var lowerPivot = new Vector3(pivotX, restY + UnderbodyPart.WishboneHeight, z);
        Arm(ref shell, lowerBall, lowerPivot with { Z = z - 0.18f }, lowerPivot with { Z = z + 0.18f }, scale, world);
        Arm(ref shell, new Vector3(ballX, pose.Center.Y + 0.2f, z), new Vector3(pivotX, restY + 0.2f, z - 0.14f), new Vector3(pivotX, restY + 0.2f, z + 0.14f), scale, world);

        // The spring passes between the upper arm's legs.
        var seat = Vector3.Lerp(lowerPivot, lowerBall, (SpringX - pivot) / MathF.Abs(ballX - pivotX));
        Coil(ref solid, seat, new Vector3(seat.X, d.SpringTop, z), 0.065f * scale, 7, world, traces);
    }

    private static void Arm(ref PropMeshBuilder shell, Vector3 ball, Vector3 pivotFront, Vector3 pivotRear, float scale, in Matrix4x4 world)
    {
        var b = Vector3.Transform(ball, world);
        shell.AddRod(b, Vector3.Transform(pivotFront, world), 0.018f * scale, TubeSides, FrameColor);
        shell.AddRod(b, Vector3.Transform(pivotRear, world), 0.018f * scale, TubeSides, FrameColor);
    }

    /// <summary>Beam between the wheel hubs, round differential at its middle if it can be driven, springs at the spring seats.</summary>
    private static void AddSolidAxle(ref PropMeshBuilder solid, ref PropMeshBuilder shell, VehicleDefinition d, int index, in WheelPose left, in WheelPose right, Vector3 differentialColor, in Matrix4x4 world, SpringTraces? traces = null)
    {
        var axle = d.Axles[index];
        var s = axle.Suspension;
        var mid = (left.Center + right.Center) * 0.5f;
        var tilt = MathF.Atan2(right.Center.Y - left.Center.Y, right.Center.X - left.Center.X);
        var beamLocal = Matrix4x4.CreateRotationZ(tilt) * Matrix4x4.CreateTranslation(mid);
        var beam = beamLocal * world;
        var halfLength = (axle.Track * 0.5f) - (axle.Wheel.Width * 0.5f);
        var scale = UnderbodyPart.Scale(axle.Wheel);
        solid.AddRod(Vector3.Transform(new Vector3(-halfLength, 0f, 0f), beam), Vector3.Transform(new Vector3(halfLength, 0f, 0f), beam), UnderbodyPart.AxleRadius * scale, 10, AxleColor);
        if (d.HasDifferential(index))
        {
            solid.AddSphere(Vector3.Transform(Vector3.Zero, beam), UnderbodyPart.DifferentialRadius * scale, SphereRings, SphereSegments, differentialColor);
        }

        if (s.Kind == SuspensionKind.Bogie)
        {
            return; // Its springs belong to the pair (AddBogie).
        }

        if (s.IsUnsprung)
        {
            AddMounts(ref solid, d, s, mid, scale, world);
            return;
        }

        var frameY = d.FrameBottom; // Underside of the rails: leaf hangers, radius arm pivots.
        var rearward = axle.Forward > 0f && d.Trailer == null ? 1f : -1f; // Towards the vehicle's middle, the origin; a trailer's axles all trail.
        for (var side = -1f; side <= 1f; side += 2f)
        {
            if (s.Spring == SpringKind.Leaf)
            {
                Leaf(ref solid, s, scale, Vector3.Transform(new Vector3(side * s.SpringTrack * 0.5f, 0f, 0f), beamLocal), frameY, d.Trailer != null ? frameY : d.RailsBottom, world);
                continue;
            }

            if (s.Spring == SpringKind.Air)
            {
                AirSpring(ref solid, Vector3.Transform(new Vector3(side * s.SpringTrack * 0.5f, 0f, 0f), beamLocal), frameY, rearward, world, traces);
                continue;
            }

            var seat = Vector3.Transform(new Vector3(side * s.SpringTrack * 0.5f, 0.05f, 0f), beamLocal);
            Coil(ref solid, seat, new Vector3(seat.X, d.SpringTop, seat.Z), 0.075f, 6, world, traces);

            // Radius arm towards the middle of the vehicle.
            var armEnd = new Vector3(seat.X, frameY - 0.06f, seat.Z + rearward);
            shell.AddRod(Vector3.Transform(seat, world), Vector3.Transform(armEnd, world), 0.025f, TubeSides, FrameColor);
        }
    }

    /// <summary>What holds a beam that rocks: a pin along the vehicle, in two brackets. One bolted to the frame shows nothing.</summary>
    private static void AddMounts(ref PropMeshBuilder solid, VehicleDefinition d, SuspensionDefinition s, Vector3 middle, float scale, in Matrix4x4 world)
    {
        const float Reach = 0.32f; // From the axle to each bracket.
        var top = d.FrameTop;
        if (s.Kind != SuspensionKind.OscillatingAxle)
        {
            return;
        }

        var along = new Vector3(0f, 0f, Reach * 1.15f);
        solid.AddRod(Vector3.Transform(middle - along, world), Vector3.Transform(middle + along, world), 0.045f * scale, TubeSides, SpringColor);
        for (var end = -1f; end <= 1f; end += 2f)
        {
            var half = new Vector3(0.14f, (top - middle.Y + 0.08f) * 0.5f, 0.03f);
            solid.AddBox(Matrix4x4.CreateTranslation(middle + new Vector3(0f, half.Y - 0.08f, end * Reach)) * world, half, MountColor);
        }
    }

    /// <summary>
    /// Walking beam of a tandem: on each side, a thick leaf pack turned upside down, clamped at its middle on
    /// a hub that turns on a cross tube hung from the frame, its ends resting on pads on the two axles. The
    /// pack rocks as one axle rises and the other drops, and flattens under load. Torque rods hold each axle:
    /// one per side below, two in a V above the differential. <paramref name="first"/>: the front axle of the pair.
    /// </summary>
    internal static void AddBogie(ref PropMeshBuilder solid, ref PropMeshBuilder shell, VehicleDefinition d, int first, ReadOnlySpan<WheelPose> wheels, in Matrix4x4 world)
    {
        const int Leaves = 8;
        const int Segments = 12;
        const float HalfThickness = 0.011f;
        const float HubRadius = 0.075f;
        const float TubeRadius = 0.045f;
        var second = first + 1;
        var s = d.Axles[first].Suspension;
        var radius = d.Axles[first].Wheel.Radius;
        var axleRadius = UnderbodyPart.AxleRadius * UnderbodyPart.Scale(d.Axles[first].Wheel);
        var pivotZ = -(d.Axles[first].Forward + d.Axles[second].Forward) * 0.5f;
        var packY = radius + UnderbodyPart.BogiePivotHeight; // Underside of the pack over the pivot: fixed to the frame.
        var hubY = packY - HubRadius;
        var halfSpan = (d.Axles[first].Forward - d.Axles[second].Forward) * 0.5f;
        var halfWidth = s.LeafWidth * 0.5f;
        var frameY = d.FrameBottom;
        var railX = (RailInner + RailOuter) * 0.5f;
        var rodY = hubY - 0.14f; // Lower torque rods, at the foot of the brackets.

        // Cross tube from hub to hub, and the brackets that hang it from the rails.
        var tubeX = (s.SpringTrack * 0.5f) + halfWidth + 0.03f;
        Rod(ref solid, new Vector3(-tubeX, hubY, pivotZ), new Vector3(tubeX, hubY, pivotZ), TubeRadius, 10, MountColor, world);
        for (var side = -1f; side <= 1f; side += 2f)
        {
            var bracket = new Vector3(side * railX, (frameY + rodY) * 0.5f, pivotZ);
            solid.AddBox(Matrix4x4.CreateTranslation(bracket) * world, new Vector3(0.03f, (frameY - rodY) * 0.5f, 0.06f), MountColor);
            Rod(ref solid, new Vector3(side * railX, frameY, pivotZ - 0.28f), new Vector3(side * railX, hubY, pivotZ), 0.022f, TubeSides, MountColor, world);
            Rod(ref solid, new Vector3(side * railX, frameY, pivotZ + 0.28f), new Vector3(side * railX, hubY, pivotZ), 0.022f, TubeSides, MountColor, world);

            // The pack, from pad to pad over the hub.
            var x = side * s.SpringTrack * 0.5f;
            var front = Seat(wheels, first, x);
            var rear = Seat(wheels, second, x);
            var padFront = front.Y + axleRadius + 0.03f;
            var padRear = rear.Y + axleRadius + 0.03f;
            var arch = packY - ((padFront + padRear) * 0.5f);
            for (var leaf = 0; leaf < Leaves; leaf++)
            {
                var reach = 1f - (leaf * 0.11f); // Longest at the bottom.
                var previous = Vector3.Zero;
                for (var i = 0; i <= Segments; i++)
                {
                    var t = ((i / (float)Segments * 2f) - 1f) * reach; // -1 on the front axle, 1 on the rear one.
                    var y = float.Lerp(padFront, padRear, (t + 1f) * 0.5f) + (arch * (1f - (t * t))) + (((leaf * 2f) + 1f) * HalfThickness);
                    var p = new Vector3(x, y, pivotZ + (t * (halfSpan + 0.06f))); // A little past the pads.
                    if (i > 0)
                    {
                        var segment = p - previous;
                        var box = Matrix4x4.CreateRotationX(MathF.Atan2(-segment.Y, segment.Z)) * Matrix4x4.CreateTranslation((p + previous) * 0.5f) * world;
                        solid.AddBox(box, new Vector3(halfWidth, HalfThickness * 0.92f, (segment.Length() * 0.5f) + 0.002f), LeafColor);
                    }

                    previous = p;
                }
            }

            // Hub, saddle and U-bolts: they rock with the pack.
            var rock = Matrix4x4.CreateRotationX(MathF.Atan2(padFront - padRear, 2f * halfSpan)) * Matrix4x4.CreateTranslation(x, hubY, pivotZ) * world;
            const float PackHeight = Leaves * 2f * HalfThickness;
            Rod(ref solid, new Vector3(-halfWidth - 0.02f, 0f, 0f), new Vector3(halfWidth + 0.02f, 0f, 0f), HubRadius, 14, AxleColor, rock);
            solid.AddBox(Matrix4x4.CreateTranslation(0f, HubRadius - 0.012f, 0f) * rock, new Vector3(halfWidth + 0.02f, 0.012f, 0.13f), MountColor);
            solid.AddBox(Matrix4x4.CreateTranslation(0f, HubRadius + PackHeight + 0.012f, 0f) * rock, new Vector3(halfWidth + 0.02f, 0.012f, 0.13f), MountColor);
            for (var bolt = 0; bolt < 4; bolt++)
            {
                var foot = new Vector3((bolt & 1) == 0 ? -halfWidth - 0.012f : halfWidth + 0.012f, HubRadius - 0.03f, (bolt & 2) == 0 ? -0.1f : 0.1f);
                Rod(ref solid, foot, foot with { Y = HubRadius + PackHeight + 0.045f }, 0.011f, TubeSides, MountColor, rock);
            }

            for (var end = 0; end < 2; end++)
            {
                var axle = end == 0 ? first : second;
                var seat = end == 0 ? front : rear;
                var inward = end == 0 ? 1f : -1f; // Towards the pivot, along Z.
                solid.AddBox(Matrix4x4.CreateTranslation(x, seat.Y + axleRadius + 0.01f, seat.Z) * world, new Vector3(halfWidth + 0.015f, 0.02f, 0.07f), MountColor);
                Rod(ref shell, new Vector3(side * railX, rodY, pivotZ - (inward * 0.06f)), Seat(wheels, axle, side * railX) - new Vector3(0f, axleRadius, 0f), 0.026f, TubeSides, FrameColor, world);

                var top = Seat(wheels, axle, 0f) + new Vector3(side * 0.05f, UnderbodyPart.DifferentialRadius * UnderbodyPart.Scale(d.Axles[axle].Wheel), 0f);
                Rod(ref shell, new Vector3(side * RailInner, (frameY + d.FrameTop) * 0.5f, pivotZ - (inward * 0.12f)), top, 0.026f, TubeSides, FrameColor, world);
            }
        }

        // Point of an axle's beam at x across the vehicle.
        static Vector3 Seat(ReadOnlySpan<WheelPose> wheels, int axle, float x)
        {
            var left = wheels[axle * 2].Center;
            var right = wheels[(axle * 2) + 1].Center;
            return Vector3.Lerp(left, right, (x - left.X) / (right.X - left.X));
        }

        static void Rod(ref PropMeshBuilder builder, Vector3 a, Vector3 b, float radius, int sides, Vector3 color, in Matrix4x4 world) =>
            builder.AddRod(Vector3.Transform(a, world), Vector3.Transform(b, world), radius, sides, color);
    }

    /// <summary>
    /// Semi-elliptic leaf spring under the axle (spring-under): the main leaf, with an eye at each
    /// end, arches up to the frame; three shorter leaves stack under it. U-bolts and a plate clamp
    /// the pack to the axle. The front eye pivots on a fixed hanger, the rear one on a swinging
    /// shackle, so the leaf can lengthen as it flattens. <paramref name="axle"/>: point on the axle's
    /// axis above the pack; <paramref name="frameY"/>: what its eyes hang under, at the ends of hangers from the rails, whose underside is at <paramref name="railY"/>. Length and width from
    /// <paramref name="s"/>.
    /// </summary>
    private static void Leaf(ref PropMeshBuilder solid, SuspensionDefinition s, float scale, Vector3 axle, float frameY, float railY, in Matrix4x4 world)
    {
        var halfLength = s.LeafLength * 0.5f;
        const float Thickness = 0.009f;
        var halfWidth = s.LeafWidth * 0.5f;
        var axleRadius = UnderbodyPart.AxleRadius * scale;
        var packTop = axle.Y - axleRadius - 0.012f; // Spring pad between axle and pack.
        var eyeY = frameY - 0.08f;
        for (var leaf = 0; leaf < 4; leaf++)
        {
            var half = halfLength * (1f - (leaf * 0.22f));
            var centerY = packTop - Thickness - (leaf * 2f * Thickness);
            var previous = Vector3.Zero;
            for (var i = 0; i <= LeafSegments; i++)
            {
                var along = ((i / (float)LeafSegments * 2f) - 1f) * half; // Front to rear.
                var curve = along / halfLength;
                var p = new Vector3(axle.X, centerY + ((eyeY - packTop + Thickness) * curve * curve), axle.Z + along); // Same arch, each leaf lower.
                if (i > 0)
                {
                    var segment = p - previous;
                    var pitch = MathF.Atan2(-segment.Y, segment.Z); // Rotates local +Z onto the segment.
                    var box = Matrix4x4.CreateRotationX(pitch) * Matrix4x4.CreateTranslation((p + previous) * 0.5f) * world;
                    solid.AddBox(box, new Vector3(halfWidth, Thickness, (segment.Length() * 0.5f) + 0.002f), LeafColor);
                }

                previous = p;
            }
        }

        // Eyes: front on a fixed hanger, rear on a shackle hanging from its own hanger.
        var frontEye = new Vector3(axle.X, eyeY, axle.Z - halfLength);
        var rearEye = new Vector3(axle.X, eyeY, axle.Z + halfLength);
        var shackleTop = new Vector3(axle.X, frameY - 0.02f, rearEye.Z + 0.04f);
        solid.AddRod(Vector3.Transform(frontEye with { X = axle.X - halfWidth - 0.01f }, world), Vector3.Transform(frontEye with { X = axle.X + halfWidth + 0.01f }, world), 0.018f, TubeSides, LeafColor);
        solid.AddRod(Vector3.Transform(rearEye with { X = axle.X - halfWidth - 0.01f }, world), Vector3.Transform(rearEye with { X = axle.X + halfWidth + 0.01f }, world), 0.018f, TubeSides, LeafColor);
        Bracket(ref solid, frontEye, railY, world);
        Bracket(ref solid, shackleTop, railY, world);
        solid.AddRod(Vector3.Transform(rearEye, world), Vector3.Transform(shackleTop, world), 0.014f, TubeSides, MountColor);

        // U-bolts over the axle, down through the plate under the pack.
        var plateY = packTop - (8f * Thickness) - 0.008f;
        for (var side = -1f; side <= 1f; side += 2f)
        {
            var z = axle.Z + (side * 0.055f);
            solid.AddRod(Vector3.Transform(new Vector3(axle.X, axle.Y + axleRadius + 0.01f, z), world), Vector3.Transform(new Vector3(axle.X, plateY - 0.02f, z), world), 0.008f, TubeSides, MountColor);
        }

        solid.AddBox(Matrix4x4.CreateTranslation(axle.X, plateY, axle.Z) * world, new Vector3(halfWidth + 0.012f, 0.008f, 0.075f), MountColor);
    }

    /// <summary>
    /// Air spring: an arm from a hanger on the frame, <paramref name="towardsPivot"/> along Z, passes under the axle and holds
    /// a rubber bag up against the rail. The bag is as tall as the axle leaves it. <paramref name="axle"/>: point on the axle's axis.
    /// </summary>
    private static void AirSpring(ref PropMeshBuilder solid, Vector3 axle, float frameY, float towardsPivot, in Matrix4x4 world, SpringTraces? traces)
    {
        const float ArmLength = 0.55f;
        var pivot = new Vector3(axle.X, MathF.Min(axle.Y, frameY - 0.1f), axle.Z + (towardsPivot * ArmLength));
        var under = axle - new Vector3(0f, UnderbodyPart.AirArmDrop, 0f);
        var foot = under + new Vector3(0f, 0.02f, -towardsPivot * UnderbodyPart.AirBagBehind);
        var seat = under + new Vector3(0f, 0.02f, 0f);
        solid.AddRod(Vector3.Transform(pivot, world), Vector3.Transform(seat, world), 0.03f, TubeSides, LeafColor);
        solid.AddRod(Vector3.Transform(seat, world), Vector3.Transform(foot, world), 0.03f, TubeSides, LeafColor);
        solid.AddRod(Vector3.Transform(axle, world), Vector3.Transform(under, world), 0.045f, TubeSides, MountColor);
        Bracket(ref solid, pivot, frameY, world);

        // Two folds, that flatten together.
        var top = foot with { Y = MathF.Max(frameY, foot.Y + 0.05f) };
        traces?.Add(Vector3.Transform(foot, world), Vector3.Transform(top, world), UnderbodyPart.AirBagRadius, 0);
        var waist = (foot + top) * 0.5f;
        var gap = new Vector3(0f, (top.Y - foot.Y) * 0.04f, 0f);
        solid.AddRod(Vector3.Transform(foot, world), Vector3.Transform(waist - gap, world), UnderbodyPart.AirBagRadius, BagSides, RubberColor);
        solid.AddRod(Vector3.Transform(waist - gap, world), Vector3.Transform(waist + gap, world), UnderbodyPart.AirBagRadius * 0.8f, BagSides, MountColor);
        solid.AddRod(Vector3.Transform(waist + gap, world), Vector3.Transform(top, world), UnderbodyPart.AirBagRadius, BagSides, RubberColor);
    }

    /// <summary>Hanger under the rail, from <paramref name="frameY"/> down to <paramref name="pivot"/>.</summary>
    private static void Bracket(ref PropMeshBuilder solid, Vector3 pivot, float frameY, in Matrix4x4 world)
    {
        var height = MathF.Max(frameY - pivot.Y, 0.02f);
        solid.AddBox(Matrix4x4.CreateTranslation(pivot.X, pivot.Y + (height * 0.5f), pivot.Z) * world, new Vector3(0.045f, height * 0.5f, 0.03f), MountColor);
    }

    /// <summary>Coil spring swept as a tube, from <paramref name="seat"/> up to a mount block at <paramref name="top"/> (vehicle space).</summary>
    internal static void Coil(ref PropMeshBuilder solid, Vector3 seat, Vector3 top, float radius, int turns, in Matrix4x4 world, SpringTraces? traces)
    {
        var a = Vector3.Transform(seat, world);
        var b = Vector3.Transform(top, world);
        var axis = b - a;
        var length = axis.Length();
        if (length < 1e-3f)
        {
            return;
        }

        traces?.Add(a, b, radius, turns);
        var dir = axis / length;
        var u = Vector3.Normalize(Vector3.Cross(dir, MathF.Abs(dir.Y) < 0.9f ? Vector3.UnitY : Vector3.UnitX));
        var v = Vector3.Cross(dir, u);
        var count = Math.Min(turns * CoilSegmentsPerTurn, MaxCoilPoints - 1);
        Span<Vector3> path = stackalloc Vector3[count + 1];
        for (var i = 0; i <= count; i++)
        {
            var t = i / (float)count;
            var (sin, cos) = MathF.SinCos(t * turns * MathF.Tau);
            path[i] = a + (axis * t) + (((u * cos) + (v * sin)) * radius);
        }

        solid.AddTube(path, radius * 0.16f, TubeSides, SpringColor);
        MountBlock(ref solid, top, world);
    }

    /// <summary>Small block where a spring or leaf meets the frame.</summary>
    private static void MountBlock(ref PropMeshBuilder solid, Vector3 center, in Matrix4x4 world) =>
        solid.AddBox(Matrix4x4.CreateTranslation(center) * world, new Vector3(0.07f, 0.03f, 0.07f), MountColor);
}

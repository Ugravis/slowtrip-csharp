using System.Numerics;
using JoltPhysicsSharp;
using Slowtrip.Sim.Terrain;

namespace Slowtrip.Physics;

/// <summary>A static mesh shape built off the world, ready for <see cref="PhysicsWorld.AddStaticMesh(StaticMesh, IGroundSurface?)"/>.</summary>
public sealed class StaticMesh
{
    internal StaticMesh(Shape shape) => Shape = shape;

    internal Shape Shape { get; }
}

/// <summary>Closest hit of a ray against static geometry, or a <see cref="Physics.Platform"/>: null for the static world.</summary>
public readonly record struct RayHit(float Fraction, Vector3 Point, Vector3 Normal, SurfaceKind Surface, Platform? Platform = null);

/// <summary>
/// Closest hit of a swept shape against static geometry. <see cref="Normal"/> points from the
/// geometry towards the shape; <see cref="Penetration"/> is how deep the shape already overlapped it
/// at the start of the sweep (<see cref="Fraction"/> 0), else 0. <see cref="FaceNormal"/> is that of the face touched, even by its edge.
/// <see cref="Platform"/>: what it belongs to, null for the static world.
/// </summary>
public readonly record struct ShapeHit(float Fraction, Vector3 Point, Vector3 Normal, Vector3 FaceNormal, float Penetration, SurfaceKind Surface, Platform? Platform = null);

/// <summary>What a swept wheel met: ground it can ride on, and a face too steep for that.</summary>
public readonly record struct WheelHits(ShapeHit? Support, ShapeHit? Wall);

/// <summary>A wheel-shaped cylinder (axis along X) to sweep with <see cref="PhysicsWorld.CastWheelStatic"/>.</summary>
public sealed class WheelShape
{
    internal WheelShape(float radius, float halfWidth)
    {
        Shape = new CylinderShape(halfWidth, radius);
        Radius = radius;
        HalfWidth = halfWidth;
    }

    internal CylinderShape Shape { get; }

    internal float Radius { get; }

    internal float HalfWidth { get; }
}

/// <summary>Box of a body's collision shape, in body space.</summary>
public readonly record struct ColliderBox(Vector3 Center, Vector3 HalfExtents)
{
    /// <summary>Along the body's axes unless set.</summary>
    public Quaternion Rotation { get; init; } = Quaternion.Identity;

    /// <summary>
    /// Wheels ride on it, as a <see cref="Platform"/> lying there too: the wheel boxes of other bodies pass through it, only their bodies meet it.
    /// So do the wheel boxes under a floor: squashed tires reach down to them.
    /// </summary>
    public bool CarriesWheels { get; init; }

    /// <summary>For people on foot: they walk up its top face and stand on it, however steep, as on stairs.</summary>
    public bool Stairs { get; init; }
}

/// <summary>Shape and mass of a dynamic body, in body space (origin at the body position).</summary>
/// <param name="Boxes">Collision shape: one box, or several joined into a compound.</param>
/// <param name="WheelBoxes">
/// Extra boxes that only meet other bodies of <see cref="PhysicsLayers.Moving"/>: the ground is felt by the
/// wheel casts, and loose props by the wheel proxy. May be empty.
/// </param>
public readonly record struct DynamicBodyDesc(
    ColliderBox[] Boxes,
    ColliderBox[] WheelBoxes,
    Vector3 CenterOfMass,
    float Mass,
    Vector3 InertiaBoxSize,
    float Friction, bool Thin = false);

/// <summary>
/// One Jolt physics scene: bodies, broad phase, job system. Owns every body it creates.
/// Stepping, queries and force application allocate nothing; body creation does.
/// </summary>
public sealed class PhysicsWorld : IDisposable
{
    private static readonly Lock InitLock = new();
    private static bool _foundationReady;

    private readonly PhysicsSystem _system;
    private readonly JobSystem _jobs;
    private readonly TempAllocator _temp;
    private readonly ObjectLayerPairFilterTable _pairFilter;
    private readonly BroadPhaseLayerInterfaceTable _broadPhaseLayers;
    private readonly ObjectVsBroadPhaseLayerFilterTable _objectVsBroadPhase;
    private readonly StaticLayerFilter _staticOnly = new();
    private readonly GroundLayerFilter _groundLayers = new();
    private readonly CarrierFilter _carriers;
    private readonly Dictionary<BodyID, Platform> _platforms = [];
    private readonly WheelBoxFilter _wheelBoxes = new();
    private readonly Dictionary<BodyID, StaticGround> _staticBodies = [];
    private readonly List<PhysicsBody> _dynamicBodies = [];
    private readonly List<PhysicsJoint> _joints = [];
    private readonly List<WheelShape> _wheelShapes = [];
    private readonly GroupFilterTable _hinged; // Bodies of one machine, a group each machine.
    private uint _hinges;

    /// <summary>Bodies of one machine, at most.</summary>
    public const uint MostJoined = 3;

    private readonly List<BoxProbe> _probes = [];
    private readonly ShapeCastSettings _overlapSettings = new() { BackFaceModeTriangles = BackFaceMode.CollideWithBackFaces, BackFaceModeConvex = BackFaceMode.CollideWithBackFaces }; // Whichever way it lies.
    private readonly ObstacleLayerFilter _obstacles = new();
    private readonly OtherBodies _others = new();
    private readonly ShapeCastSettings _castSettings = new() { ReturnDeepestPoint = true };

    public PhysicsWorld(int maxBodies = 8192)
    {
        EnsureFoundation();
        _carriers = new CarrierFilter(_platforms);
        _hinged = new GroupFilterTable(MostJoined);
        for (uint i = 0; i < MostJoined; i++)
        {
            for (var j = i + 1; j < MostJoined; j++)
            {
                _hinged.DisableCollision(new CollisionSubGroupID(i), new CollisionSubGroupID(j));
            }
        }

        _pairFilter = new ObjectLayerPairFilterTable(PhysicsLayers.ObjectLayerCount);
        _pairFilter.EnableCollision(PhysicsLayers.Static, PhysicsLayers.Moving);
        _pairFilter.EnableCollision(PhysicsLayers.Moving, PhysicsLayers.Moving);
        _pairFilter.EnableCollision(PhysicsLayers.Props, PhysicsLayers.Static);
        _pairFilter.EnableCollision(PhysicsLayers.Props, PhysicsLayers.Moving);
        _pairFilter.EnableCollision(PhysicsLayers.Props, PhysicsLayers.Props);
        _pairFilter.EnableCollision(PhysicsLayers.Props, PhysicsLayers.WheelProxies);

        _broadPhaseLayers = new BroadPhaseLayerInterfaceTable(PhysicsLayers.ObjectLayerCount, PhysicsLayers.BroadPhaseLayerCount);
        _broadPhaseLayers.MapObjectToBroadPhaseLayer(PhysicsLayers.Static, PhysicsLayers.StaticBroadPhase);
        _broadPhaseLayers.MapObjectToBroadPhaseLayer(PhysicsLayers.Moving, PhysicsLayers.MovingBroadPhase);
        _broadPhaseLayers.MapObjectToBroadPhaseLayer(PhysicsLayers.Props, PhysicsLayers.MovingBroadPhase);
        _broadPhaseLayers.MapObjectToBroadPhaseLayer(PhysicsLayers.WheelProxies, PhysicsLayers.MovingBroadPhase);
        _broadPhaseLayers.MapObjectToBroadPhaseLayer(PhysicsLayers.Platforms, PhysicsLayers.MovingBroadPhase);

        _objectVsBroadPhase = new ObjectVsBroadPhaseLayerFilterTable(
            _broadPhaseLayers, PhysicsLayers.BroadPhaseLayerCount, _pairFilter, PhysicsLayers.ObjectLayerCount);

        _system = new PhysicsSystem(new PhysicsSystemSettings
        {
            MaxBodies = maxBodies,
            MaxBodyPairs = maxBodies * 2,
            ObjectLayerPairFilter = _pairFilter,
            BroadPhaseLayerInterface = _broadPhaseLayers,
            ObjectVsBroadPhaseLayerFilter = _objectVsBroadPhase,
        });
        _system.SetSimShapeFilter(_wheelBoxes);
        _jobs = new JobSystemThreadPool();
        _temp = TempAllocator.CreateImpl(16 * 1024 * 1024);
    }

    public Vector3 Gravity => _system.Gravity;

    /// <summary>Bodies currently simulated (not asleep).</summary>
    public uint ActiveBodyCount => _system.GetNumActiveBodies(BodyType.Rigid);

    public int StaticBodyCount => _staticBodies.Count;

    /// <summary>Advances the scene by <paramref name="dt"/> seconds, one collision step.</summary>
    public void Step(float dt) => _system.Update(dt, 1, _temp, _jobs);

    /// <summary>
    /// Whether a movable body of at least <paramref name="minMass"/> kg touched <paramref name="body"/> during the last
    /// step. A lookup per movable body: ask only when the answer matters. Allocation-free.
    /// </summary>
    public bool TouchesMovable(PhysicsBody body, float minMass)
    {
        foreach (var other in _dynamicBodies)
        {
            if (other != body && other.Mass >= minMass && _system.WereBodiesInContact(body.Id, other.Id))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// Adds an immovable triangle mesh. Triangles are wound counter-clockwise seen from their front
    /// (normal = (b - a) x (c - a)); rays hit front faces only.
    /// </summary>
    public void AddStaticMesh(ReadOnlySpan<Vector3> vertices, ReadOnlySpan<int> indices, IGroundSurface? surface = null) =>
        AddStaticMesh(PrepareStaticMesh(vertices, indices), surface);

    /// <summary>
    /// Builds a mesh shape (the costly part: its bounding-volume tree) without touching the world.
    /// Thread-safe: prepare many meshes in parallel, then add them with <see cref="AddStaticMesh(StaticMesh, IGroundSurface?)"/>.
    /// </summary>
    public static StaticMesh PrepareStaticMesh(ReadOnlySpan<Vector3> vertices, ReadOnlySpan<int> indices)
    {
        var triangles = new IndexedTriangle[indices.Length / 3];
        for (var i = 0; i < triangles.Length; i++)
        {
            triangles[i] = new IndexedTriangle(indices[i * 3], indices[(i * 3) + 1], indices[(i * 3) + 2], 0u, 0u);
        }

        using var settings = new MeshShapeSettings(vertices.ToArray(), triangles);
        return new StaticMesh(settings.Create());
    }

    /// <summary>Adds a prepared mesh as a static body, made of <paramref name="surface"/> (hard ground by default). Not thread-safe.</summary>
    public void AddStaticMesh(StaticMesh mesh, IGroundSurface? surface = null)
    {
        using var creation = new BodyCreationSettings(mesh.Shape, Vector3.Zero, Quaternion.Identity, MotionType.Static, PhysicsLayers.Static);
        var body = _system.BodyInterface.CreateBody(creation);
        _system.BodyInterface.AddBody(body, Activation.DontActivate);
        _staticBodies.Add(body.ID, new StaticGround(body, mesh, surface ?? UniformSurface.Hard));
    }

    /// <summary>Removes every static body (e.g. before the terrain is rebuilt).</summary>
    public void ClearStatic()
    {
        var bodies = _system.BodyInterface;
        foreach (var id in _staticBodies.Keys)
        {
            bodies.RemoveAndDestroyBody(id);
        }

        _staticBodies.Clear();
    }

    /// <summary>Call once all static geometry is in: rebuilds the broad-phase tree for fast queries.</summary>
    public void OptimizeBroadPhase() => _system.OptimizeBroadPhase();

    public PhysicsBody CreateDynamicBody(in DynamicBodyDesc desc, Vector3 position, Quaternion rotation) =>
        CreateDynamicBody(desc, position, rotation, PhysicsLayers.Moving);

    /// <summary>
    /// Kinematic body that follows a vehicle's wheels (<see cref="PhysicsBody.MoveKinematic"/>) and
    /// pushes loose props only: wheels themselves are casts, which props would not feel.
    /// </summary>
    public PhysicsBody CreateWheelProxy(ColliderBox[] boxes, Vector3 position, Quaternion rotation)
    {
        var shapes = new BoxShape[boxes.Length];
        for (var i = 0; i < shapes.Length; i++)
        {
            shapes[i] = new BoxShape(boxes[i].HalfExtents, MathF.Min(0.02f, MathF.Min(boxes[i].HalfExtents.X, MathF.Min(boxes[i].HalfExtents.Y, boxes[i].HalfExtents.Z)) * 0.9f)); // A bicycle's wheel is thinner.
        }

        var shape = Compound(boxes, shapes);
        using var creation = new BodyCreationSettings(shape, position, rotation, MotionType.Kinematic, PhysicsLayers.WheelProxies);
        var body = _system.BodyInterface.CreateBody(creation);
        _system.BodyInterface.AddBody(body, Activation.DontActivate);
        var handle = new PhysicsBody(body, _system.BodyInterface, 0f, [.. shapes, shape], shape, Vector3.Zero, Vector3.Zero);
        _dynamicBodies.Add(handle);
        return handle;
    }

    internal PhysicsBody CreateDynamicBody(in DynamicBodyDesc desc, Vector3 position, Quaternion rotation, ObjectLayer layer)
    {
        if (desc.Boxes.Length == 0)
        {
            throw new ArgumentException("A dynamic body needs at least one collision box.", nameof(desc));
        }

        var boxes = BuildParts(desc.Boxes, desc.WheelBoxes, out var placed, out var center);
        var shape = new OffsetCenterOfMassShape(desc.CenterOfMass - center, placed);

        var mass = new MassProperties();
        mass.SetMassAndInertiaOfSolidBox(desc.InertiaBoxSize, 1f);
        mass.ScaleToMass(desc.Mass);

        using var creation = new BodyCreationSettings(shape, position, rotation, MotionType.Dynamic, layer)
        {
            OverrideMassProperties = OverrideMassProperties.MassAndInertiaProvided,
            MassPropertiesOverride = mass,
            Friction = desc.Friction,
            LinearDamping = 0f,
            AngularDamping = 0.05f,
            // Swept, a thin body takes its wheel boxes along, whatever they are meant to meet: a kerb would stop it dead.
            MotionQuality = desc.Thin ? MotionQuality.Discrete : MotionQuality.LinearCast,
        };
        var body = _system.BodyInterface.CreateBody(creation);
        _system.BodyInterface.AddBody(body, Activation.Activate);
        var handle = new PhysicsBody(body, _system.BodyInterface, desc.Mass, [.. boxes, placed, shape], placed, center, desc.CenterOfMass);
        _dynamicBodies.Add(handle);
        return handle;
    }

    /// <summary>
    /// Another collision shape for a dynamic body, which keeps its mass, pose and velocity: goods strapped on it, say. Allocates.
    /// </summary>
    public static void SetColliders(PhysicsBody body, ReadOnlySpan<ColliderBox> boxes, ReadOnlySpan<ColliderBox> wheelBoxes)
    {
        var parts = BuildParts(boxes, wheelBoxes, out var placed, out var center);
        body.SetShape(parts, placed, center);
    }

    /// <summary>One shape per box, and the whole. <paramref name="center"/>: its own centre of mass (volume-weighted box centres), body space.</summary>
    private static BoxShape[] BuildParts(ReadOnlySpan<ColliderBox> own, ReadOnlySpan<ColliderBox> wheels, out Shape placed, out Vector3 center)
    {
        ColliderBox[] layout = [.. own, .. wheels];
        var boxes = new BoxShape[layout.Length];
        var weighted = Vector3.Zero;
        var volume = 0f;
        for (var i = 0; i < boxes.Length; i++)
        {
            var b = layout[i];
            var tag = (i >= own.Length ? WheelBoxFilter.Tag : 0UL) | (b.CarriesWheels ? WheelBoxFilter.CarrierTag : 0UL);
            boxes[i] = new BoxShape(b.HalfExtents, MathF.Min(0.05f, MathF.Min(b.HalfExtents.X, MathF.Min(b.HalfExtents.Y, b.HalfExtents.Z)) * 0.9f)) { UserData = tag };
            var v = b.HalfExtents.X * b.HalfExtents.Y * b.HalfExtents.Z;
            weighted += b.Center * v;
            volume += v;
        }

        placed = boxes.Length == 1
            ? new RotatedTranslatedShape(layout[0].Center, layout[0].Rotation, boxes[0])
            : Compound(layout, boxes);
        center = weighted / volume;
        return boxes;
    }

    /// <summary>
    /// Ground that <paramref name="carrier"/> takes along (see <see cref="Platform"/>), made of boxes in its own space. Off until
    /// <see cref="Platform.SetEnabled"/>. Goes with the world.
    /// </summary>
    public Platform CreatePlatform(ReadOnlySpan<ColliderBox> boxes, PhysicsBody carrier)
    {
        var parts = BuildParts(boxes, [], out var shape, out _);
        using var creation = new BodyCreationSettings(shape, Vector3.Zero, Quaternion.Identity, MotionType.Kinematic, PhysicsLayers.Platforms);
        var body = _system.BodyInterface.CreateBody(creation);
        var platform = new Platform(body, _system.BodyInterface, [.. parts, shape], carrier);
        _platforms.Add(body.ID, platform);
        return platform;
    }

    private static StaticCompoundShape Compound(ColliderBox[] layout, BoxShape[] boxes)
    {
        using var compound = new StaticCompoundShapeSettings();
        for (var i = 0; i < boxes.Length; i++)
        {
            compound.AddShape(layout[i].Center, layout[i].Rotation, boxes[i]);
        }

        return new StaticCompoundShape(compound);
    }

    /// <summary>
    /// Joins two dynamic bodies at a point (see <see cref="JointDesc"/>): each then feels the other's weight and pull there.
    /// They still collide. Bring the points together first. Allocates.
    /// </summary>
    public PhysicsJoint CreateJoint(PhysicsBody a, PhysicsBody b, in JointDesc desc)
    {
        var settings = new SixDOFConstraintSettings
        {
            Space = ConstraintSpace.LocalToBodyCOM,
            Position1 = desc.PointA - a.LocalCenterOfMass,
            Position2 = desc.PointB - b.LocalCenterOfMass,
            AxisX1 = Vector3.UnitY, // The twist axis: the one free to turn the most.
            AxisX2 = Vector3.UnitY,
            AxisY1 = -Vector3.UnitZ,
            AxisY2 = -Vector3.UnitZ,
            SwingType = SwingType.Pyramid, // Pitch and roll apart.
        };
        settings.MakeFixedAxis(SixDOFConstraintAxis.TranslationX);
        settings.MakeFixedAxis(SixDOFConstraintAxis.TranslationY);
        settings.MakeFixedAxis(SixDOFConstraintAxis.TranslationZ);
        settings.SetLimitedAxis(SixDOFConstraintAxis.RotationX, -desc.MaxYaw, desc.MaxYaw);
        settings.SetLimitedAxis(SixDOFConstraintAxis.RotationY, -desc.MaxRoll, desc.MaxRoll);
        settings.SetLimitedAxis(SixDOFConstraintAxis.RotationZ, -desc.MaxPitch, desc.MaxPitch);
        return Add(new PhysicsJoint((SixDOFConstraint)settings.CreateConstraint(a.Handle, b.Handle), a, b));
    }

    /// <summary>
    /// Joins two dynamic bodies with a massless rigid rod, free to turn at both ends: it keeps <paramref name="length"/> metres between
    /// a point of each, in body space. They still collide. Allocates.
    /// </summary>
    public PhysicsJoint CreateRod(PhysicsBody a, PhysicsBody b, Vector3 pointA, Vector3 pointB, float length)
    {
        var settings = new DistanceConstraintSettings
        {
            Space = ConstraintSpace.LocalToBodyCOM,
            Point1 = pointA - a.LocalCenterOfMass,
            Point2 = pointB - b.LocalCenterOfMass,
            MinDistance = length,
            MaxDistance = length,
        };
        return Add(new PhysicsJoint((DistanceConstraint)settings.CreateConstraint(a.Handle, b.Handle), a, b, pointA, pointB));
    }

    /// <summary>
    /// Makes one machine of some dynamic bodies, <see cref="MostJoined"/> at most: they no longer collide with each other.
    /// </summary>
    public void JoinAsOne(params ReadOnlySpan<PhysicsBody> bodies)
    {
        ArgumentOutOfRangeException.ThrowIfGreaterThan(bodies.Length, (int)MostJoined);
        var group = new CollisionGroupID(++_hinges);
        for (var i = 0; i < bodies.Length; i++)
        {
            bodies[i].Handle.CollisionGroup = new CollisionGroup(_hinged, group, new CollisionSubGroupID((uint)i));
        }
    }

    /// <summary>
    /// Joins two dynamic bodies by a hinge at a point given in the space of each, with a motor (<see cref="PhysicsJoint.DriveHinge"/>). They still
    /// collide, unless <see cref="JoinAsOne"/>. Allocates.
    /// </summary>
    /// <param name="axis">What it turns about, in the space of both: up, or along the vehicle (+Z).</param>
    /// <param name="most">Furthest it turns either way, rad.</param>
    /// <param name="torque">Most the motor gives, N·m.</param>
    /// <param name="friction">What it resists turning with while the motor is off (<see cref="PhysicsJoint.FreeHinge"/>), N·m.</param>
    public PhysicsJoint CreateHinge(PhysicsBody a, PhysicsBody b, Vector3 pointA, Vector3 pointB, Vector3 axis, float most, float torque, float friction = 0f)
    {
        var motor = new MotorSettings();
        motor.SetTorqueLimit(torque);
        var settings = new HingeConstraintSettings
        {
            Space = ConstraintSpace.LocalToBodyCOM,
            Point1 = pointA - a.LocalCenterOfMass,
            Point2 = pointB - b.LocalCenterOfMass,
            HingeAxis1 = axis,
            HingeAxis2 = axis,
            NormalAxis1 = Vector3.UnitX,
            NormalAxis2 = Vector3.UnitX,
            LimitsMin = -most,
            LimitsMax = most,
            MaxFrictionTorque = friction,
            MotorSettings = motor,
        };
        var hinge = (HingeConstraint)settings.CreateConstraint(a.Handle, b.Handle);
        hinge.MotorState = MotorState.Velocity;
        return Add(new PhysicsJoint(hinge, a, b));
    }

    private PhysicsJoint Add(PhysicsJoint joint)
    {
        _system.AddConstraint(joint.Constraint);
        _joints.Add(joint);
        joint.A.Joints.Add(joint);
        joint.B.Joints.Add(joint);
        return joint;
    }

    /// <summary>Lets both bodies go, and wakes them.</summary>
    public void DestroyJoint(PhysicsJoint joint)
    {
        _system.RemoveConstraint(joint.Constraint);
        joint.Constraint.Dispose();
        joint.A.Joints.Remove(joint);
        joint.B.Joints.Remove(joint);
        _joints.Remove(joint);
        joint.A.Wake();
        joint.B.Wake();
    }

    /// <summary>Its joints go first.</summary>
    public void DestroyBody(PhysicsBody body)
    {
        while (body.Joints.Count > 0)
        {
            DestroyJoint(body.Joints[^1]);
        }

        Destroy(body);
        _dynamicBodies.Remove(body);
    }

    private void Destroy(PhysicsBody body)
    {
        if (body.InWorld)
        {
            _system.BodyInterface.RemoveAndDestroyBody(body.Id);
        }
        else
        {
            _system.BodyInterface.DestroyBody(body.Id);
        }

        body.ReleaseShapes();
    }

    /// <summary>
    /// Closest hit of a ray against static geometry only. <paramref name="direction"/> carries
    /// the ray length. Allocation-free.
    /// </summary>
    public bool CastRayStatic(Vector3 origin, Vector3 direction, out RayHit hit) => CastRay(default, origin, direction, out hit);

    /// <summary>The same against the static world, and the platforms <paramref name="scope"/> lets through.</summary>
    public bool CastRay(in GroundScope scope, Vector3 origin, Vector3 direction, out RayHit hit)
    {
        var ray = new Ray(origin, direction);
        if (!_system.NarrowPhaseQueryNoLock.CastRay(ray, out var result, null!, Layers(scope), Carriers(scope))
            || !TryGetGround(result.BodyID, out var ground))
        {
            hit = default;
            return false;
        }

        var point = origin + (direction * result.Fraction);
        ground.Body.GetWorldSpaceSurfaceNormal(new SubShapeID(result.subShapeID2), point, out var normal);
        hit = new RayHit(result.Fraction, point, normal, ground.Surface.At(point, normal), ground.Platform);
        return true;
    }

    /// <summary>
    /// How far a ray goes before static geometry, as a fraction of <paramref name="direction"/>; 1 when
    /// it meets nothing. Cheaper than <see cref="CastRayStatic"/>: no normal, no surface. Allocation-free.
    /// </summary>
    public float CastDistanceStatic(Vector3 origin, Vector3 direction) => CastDistance(default, origin, direction);

    /// <summary>The same against the static world, and the platforms <paramref name="scope"/> lets through.</summary>
    public float CastDistance(in GroundScope scope, Vector3 origin, Vector3 direction) =>
        _system.NarrowPhaseQueryNoLock.CastRay(new Ray(origin, direction), out var result, null!, Layers(scope), Carriers(scope)) ? result.Fraction : 1f;

    private ObjectLayerFilter Layers(in GroundScope scope) => scope.Platforms ? _groundLayers : _staticOnly;

    /// <summary>One filter for every cast: queries run one at a time. None without platforms: the binding takes a null, though its signature does not say so.</summary>
    private CarrierFilter Carriers(in GroundScope scope)
    {
        if (!scope.Platforms)
        {
            return null!;
        }

        _carriers.Scope = scope;
        return _carriers;
    }

    private bool TryGetGround(BodyID id, out Ground ground)
    {
        if (_staticBodies.TryGetValue(id, out var fixedGround))
        {
            ground = new Ground(fixedGround.Body, fixedGround.Surface, null);
            return true;
        }

        if (_platforms.TryGetValue(id, out var platform))
        {
            ground = new Ground(platform.Handle, UniformSurface.Hard, platform);
            return true;
        }

        ground = default;
        return false;
    }

    private readonly record struct Ground(Body Body, IGroundSurface Surface, Platform? Platform);

    /// <summary>A cylinder of a wheel's size, owned by the world.</summary>
    public WheelShape CreateWheelShape(float radius, float halfWidth)
    {
        var shape = new WheelShape(radius, halfWidth);
        _wheelShapes.Add(shape);
        return shape;
    }

    /// <summary>A box to look for obstacles with (<see cref="Overlaps"/>), owned by the world.</summary>
    public BoxProbe CreateBoxProbe(Vector3 halfExtents)
    {
        var probe = new BoxProbe(halfExtents);
        _probes.Add(probe);
        return probe;
    }

    /// <summary>
    /// Whether a box placed there meets the static world or a vehicle, but for <paramref name="except"/> and
    /// <paramref name="exceptToo"/>. Loose props do not count. Allocation-free.
    /// </summary>
    public unsafe bool Overlaps(BoxProbe probe, Vector3 position, Quaternion rotation, PhysicsBody except, PhysicsBody? exceptToo = null)
    {
        var transform = Matrix4x4.CreateFromQuaternion(rotation);
        transform.Translation = position;
        var offset = Vector3.Zero;
        var direction = new Vector3(0f, 1e-3f, 0f); // As good as still.
        var met = false;
        (_others.Except, _others.ExceptToo) = (except.Id, exceptToo?.Id ?? except.Id);
        _system.NarrowPhaseQueryNoLock.CastShape(probe.Shape, in transform, in direction, _overlapSettings, in offset, &OnOverlap, (IntPtr)(&met), null!, _obstacles, _others, null!);
        return met;
    }

    [System.Runtime.InteropServices.UnmanagedCallersOnly]
    private static unsafe float OnOverlap(IntPtr context, ShapeCastResult* result)
    {
        *(bool*)context = true;
        return 0f;
    }

    /// <summary>
    /// Sweeps <paramref name="wheel"/> along <paramref name="direction"/> (which carries the sweep
    /// length) against static geometry only. <paramref name="rotation"/> orients the wheel (its axle
    /// along the rotated X axis), <paramref name="origin"/> is its centre at the start. Closest hit of
    /// each sort: support, whose normal is at least <paramref name="minSupport"/> against the sweep
    /// (cosine), and wall, within as much of square to it. Among faces overlapped at the start, the
    /// deepest. Allocation-free.
    /// </summary>
    public void CastWheelStatic(WheelShape wheel, Vector3 origin, Quaternion rotation, Vector3 direction, float minSupport, out WheelHits hits) =>
        CastWheel(default, wheel, origin, rotation, direction, -Vector3.Normalize(direction), minSupport, float.MaxValue, out hits);

    /// <summary>
    /// The same in any <paramref name="direction"/>, support and wall being told apart by <paramref name="up"/>.
    /// Among walls overlapped at the start, the one met most squarely: not the flank of a narrow obstacle.
    /// Faces overlapped by <paramref name="maxPenetration"/> or more are ignored. Triangles are seen from
    /// their front only: sweep towards the faces that matter.
    /// </summary>
    /// <param name="scope">The platforms it meets too.</param>
    public unsafe void CastWheel(in GroundScope scope, WheelShape wheel, Vector3 origin, Quaternion rotation, Vector3 direction, Vector3 up, float minSupport, float maxPenetration, out WheelHits hits)
    {
        // Jolt cylinders stand along Y: a quarter turn about Z lays the axis along X.
        var transform = Matrix4x4.CreateFromQuaternion(rotation * WheelAxis);
        transform.Translation = origin;
        var offset = Vector3.Zero;
        var search = new WheelSearch
        {
            Up = up,
            MinSupport = minSupport,
            Origin = origin,
            Axle = Vector3.Transform(Vector3.UnitX, rotation),
            Direction = direction,
            Radius = wheel.Radius,
            HalfWidth = wheel.HalfWidth,
            MaxPenetration = maxPenetration,
            SquarestWall = maxPenetration < float.MaxValue,
            Support = new Candidate { Fraction = float.MaxValue },
            Wall = new Candidate { Fraction = float.MaxValue },
        };
        _system.NarrowPhaseQueryNoLock.CastShape(wheel.Shape, in transform, in direction, _castSettings, in offset, &OnWheelHit, (IntPtr)(&search), null!, Layers(scope), Carriers(scope), null!);
        hits = new WheelHits(Resolve(search.Support), Resolve(search.Wall));
    }

    private ShapeHit? Resolve(in Candidate c)
    {
        if (c.Fraction > 1f || !TryGetGround(c.Body, out var ground))
        {
            return null;
        }

        ground.Body.GetWorldSpaceSurfaceNormal(c.Face, c.Point, out var face);
        return new ShapeHit(c.Fraction, c.Point, c.Normal, face, c.Penetration, ground.Surface.At(c.Point, c.Normal), ground.Platform);
    }

    private const float SweepSlack = 0.01f; // m. How far off the ground a sweep may stop.
    private static readonly Quaternion WheelAxis = Quaternion.CreateFromAxisAngle(Vector3.UnitZ, MathF.PI * 0.5f);

    [System.Runtime.InteropServices.UnmanagedCallersOnly]
    private static unsafe float OnWheelHit(IntPtr context, ShapeCastResult* result)
    {
        var search = (WheelSearch*)context;
        var normal = result->PenetrationAxis.LengthSquared() > 1e-12f ? -Vector3.Normalize(result->PenetrationAxis) : search->Up;
        var fraction = result->Fraction;
        var penetration = fraction == 0f ? result->PenetrationDepth : 0f;
        var up = Vector3.Dot(normal, search->Up);
        if (up > -search->MinSupport && penetration < search->MaxPenetration) // Else a ceiling: neither.
        {
            // The contact lies on the wheel's surface where the sweep stopped, or as deep as it says. Once
            // in a few thousand sweeps Jolt stops far too early, on the right face: then place it exactly.
            var along = Vector3.Dot(normal, search->Axle);
            var reach = (search->Radius * MathF.Sqrt(MathF.Max(1f - (along * along), 0f))) + (search->HalfWidth * MathF.Abs(along));
            var center = search->Origin + (search->Direction * fraction);
            var gap = Vector3.Dot(center - result->ContactPointOn2, normal) + penetration - reach;
            if (gap > SweepSlack)
            {
                fraction = up >= search->MinSupport ? fraction + ((gap - penetration) / (search->Direction.Length() * up)) : float.MaxValue;
                penetration = 0f;
            }

            var best = up >= search->MinSupport ? &search->Support : &search->Wall;
            var depth = up >= search->MinSupport || !search->SquarestWall ? penetration : -Vector3.Dot(search->Direction, normal);
            if (fraction < best->Fraction || (fraction == best->Fraction && depth > best->Depth))
            {
                *best = new Candidate
                {
                    Fraction = fraction,
                    Penetration = penetration,
                    Depth = depth,
                    Point = result->ContactPointOn2,
                    Normal = normal,
                    Body = result->BodyID2,
                    Face = result->SubShapeID2,
                };
            }
        }

        // Early-out: nothing past the closest support. Faces overlapped at the start all come through.
        return MathF.Min(search->Support.Fraction, 1f);
    }

    /// <param name="Mesh">Held for the shape filter, like <see cref="PhysicsBody"/>'s shapes.</param>
    private readonly record struct StaticGround(Body Body, StaticMesh Mesh, IGroundSurface Surface);

    private struct Candidate
    {
        public float Fraction;
        public float Penetration;
        public float Depth; // Ranks faces overlapped at the start.
        public Vector3 Point;
        public Vector3 Normal;
        public BodyID Body;
        public SubShapeID Face;
    }

    private struct WheelSearch
    {
        public Vector3 Up;
        public float MinSupport;
        public Vector3 Origin;
        public Vector3 Direction;
        public Vector3 Axle;
        public float Radius;
        public float HalfWidth;
        public float MaxPenetration;
        public bool SquarestWall;
        public Candidate Support;
        public Candidate Wall;
    }

    public void Dispose()
    {
        foreach (var wheel in _wheelShapes)
        {
            wheel.Shape.Dispose();
        }

        _wheelShapes.Clear();
        foreach (var probe in _probes)
        {
            probe.Shape.Dispose();
        }

        _probes.Clear();
        while (_joints.Count > 0)
        {
            DestroyJoint(_joints[^1]);
        }

        foreach (var body in _dynamicBodies)
        {
            Destroy(body);
        }

        _dynamicBodies.Clear();
        foreach (var platform in _platforms.Values)
        {
            platform.SetEnabled(false);
            _system.BodyInterface.DestroyBody(platform.Handle.ID);
            platform.ReleaseShapes();
        }

        _platforms.Clear();
        ClearStatic();
        _system.Dispose();
        _jobs.Dispose();
        _temp.Dispose();
        _objectVsBroadPhase.Dispose();
        _broadPhaseLayers.Dispose();
        _pairFilter.Dispose();
        _staticOnly.Dispose();
        _groundLayers.Dispose();
        _obstacles.Dispose();
        _others.Dispose();
        _carriers.Dispose();
        _wheelBoxes.Dispose();
        _hinged.Dispose();
    }

    private static void EnsureFoundation()
    {
        lock (InitLock)
        {
            if (_foundationReady)
            {
                return;
            }

            if (!Foundation.Init(doublePrecision: false))
            {
                throw new InvalidOperationException("Jolt Foundation.Init failed.");
            }

            _foundationReady = true;
        }
    }

    /// <summary>Lets queries see the static layer only.</summary>
    private sealed class StaticLayerFilter : ObjectLayerFilter
    {
        protected override bool ShouldCollide(ObjectLayer layer) => layer == PhysicsLayers.Static;
    }

    /// <summary>The static layer and the platforms.</summary>
    private sealed class GroundLayerFilter : ObjectLayerFilter
    {
        protected override bool ShouldCollide(ObjectLayer layer) => layer == PhysicsLayers.Static || layer == PhysicsLayers.Platforms;
    }

    /// <summary>The static layer and the vehicles.</summary>
    private sealed class ObstacleLayerFilter : ObjectLayerFilter
    {
        protected override bool ShouldCollide(ObjectLayer layer) => layer == PhysicsLayers.Static || layer == PhysicsLayers.Moving;
    }

    private sealed class OtherBodies : BodyFilter
    {
        public BodyID Except { get; set; }

        public BodyID ExceptToo { get; set; }

        protected override bool ShouldCollide(BodyID bodyID) => bodyID != Except && bodyID != ExceptToo;

        protected override bool ShouldCollideLocked(Body body) => true;
    }

    /// <summary>Leaves out the platforms of the bodies a <see cref="GroundScope"/> excepts.</summary>
    private sealed class CarrierFilter(Dictionary<BodyID, Platform> platforms) : BodyFilter
    {
        public GroundScope Scope { get; set; }

        protected override bool ShouldCollide(BodyID bodyID) =>
            !platforms.TryGetValue(bodyID, out var platform) || (platform.Carrier != Scope.Except && platform.Carrier != Scope.ExceptToo);

        protected override bool ShouldCollideLocked(Body body) => true;
    }

    /// <summary>Keeps the wheel boxes of a body to vehicle against vehicle. Called by the physics threads, for each pair of shapes.</summary>
    private sealed class WheelBoxFilter : SimShapeFilter
    {
        /// <summary>Bit in the user data of a wheel box.</summary>
        public const ulong Tag = 1;

        /// <summary>Bit of a box wheels ride on (<see cref="ColliderBox.CarriesWheels"/>).</summary>
        public const ulong CarrierTag = 2;

        protected override bool ShouldCollide(Body body1, Shape shape1, in SubShapeID subShape1, Body body2, Shape shape2, in SubShapeID subShape2) =>
            !Rides(shape1, shape2) && !Rides(shape2, shape1) && Meet(body1, shape1, body2, shape2);

        /// <summary>A wheel box, against one that wheels ride on or over.</summary>
        private static bool Rides(Shape wheel, Shape carrier) => (wheel.UserData & Tag) != 0 && (carrier.UserData & CarrierTag) != 0;

        private static bool Meet(Body body1, Shape shape1, Body body2, Shape shape2) =>
            (body1.ObjectLayer == PhysicsLayers.Moving && body2.ObjectLayer == PhysicsLayers.Moving)
            || ((shape1.UserData | shape2.UserData) & Tag) == 0;
    }
}

using System.Numerics;
using JoltPhysicsSharp;

namespace Slowtrip.Physics;

/// <summary>A static mesh shape built off the world, ready for <see cref="PhysicsWorld.AddStaticMesh(StaticMesh)"/>.</summary>
public sealed class StaticMesh
{
    internal StaticMesh(Shape shape) => Shape = shape;

    internal Shape Shape { get; }
}

/// <summary>Closest hit of a ray against static geometry.</summary>
public readonly record struct RayHit(float Fraction, Vector3 Point, Vector3 Normal);

/// <summary>Shape and mass of a dynamic body, in body space (origin at the body position).</summary>
public readonly record struct DynamicBodyDesc(
    Vector3 BoxCenter,
    Vector3 BoxHalfExtents,
    Vector3 CenterOfMass,
    float Mass,
    Vector3 InertiaBoxSize,
    float Friction);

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
    private readonly Dictionary<BodyID, Body> _staticBodies = [];
    private readonly List<PhysicsBody> _dynamicBodies = [];

    public PhysicsWorld(int maxBodies = 8192)
    {
        EnsureFoundation();

        _pairFilter = new ObjectLayerPairFilterTable(PhysicsLayers.ObjectLayerCount);
        _pairFilter.EnableCollision(PhysicsLayers.Static, PhysicsLayers.Moving);
        _pairFilter.EnableCollision(PhysicsLayers.Moving, PhysicsLayers.Moving);

        _broadPhaseLayers = new BroadPhaseLayerInterfaceTable(PhysicsLayers.ObjectLayerCount, PhysicsLayers.BroadPhaseLayerCount);
        _broadPhaseLayers.MapObjectToBroadPhaseLayer(PhysicsLayers.Static, PhysicsLayers.StaticBroadPhase);
        _broadPhaseLayers.MapObjectToBroadPhaseLayer(PhysicsLayers.Moving, PhysicsLayers.MovingBroadPhase);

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
    /// Adds an immovable triangle mesh. Triangles are wound counter-clockwise seen from their front
    /// (normal = (b - a) x (c - a)); rays hit front faces only.
    /// </summary>
    public void AddStaticMesh(ReadOnlySpan<Vector3> vertices, ReadOnlySpan<int> indices) =>
        AddStaticMesh(PrepareStaticMesh(vertices, indices));

    /// <summary>
    /// Builds a mesh shape (the costly part: its bounding-volume tree) without touching the world.
    /// Thread-safe: prepare many meshes in parallel, then add them with <see cref="AddStaticMesh(StaticMesh)"/>.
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

    /// <summary>Adds a prepared mesh as a static body. Not thread-safe.</summary>
    public void AddStaticMesh(StaticMesh mesh)
    {
        using var creation = new BodyCreationSettings(mesh.Shape, Vector3.Zero, Quaternion.Identity, MotionType.Static, PhysicsLayers.Static);
        var body = _system.BodyInterface.CreateBody(creation);
        _system.BodyInterface.AddBody(body, Activation.DontActivate);
        _staticBodies.Add(body.ID, body);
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

    public PhysicsBody CreateDynamicBody(in DynamicBodyDesc desc, Vector3 position, Quaternion rotation)
    {
        var halfExtents = desc.BoxHalfExtents;
        using var box = new BoxShapeSettings(halfExtents, 0.05f);
        using var placed = new RotatedTranslatedShapeSettings(desc.BoxCenter, Quaternion.Identity, box);
        using var shape = new OffsetCenterOfMassShapeSettings(desc.CenterOfMass - desc.BoxCenter, placed);

        var mass = new MassProperties();
        mass.SetMassAndInertiaOfSolidBox(desc.InertiaBoxSize, 1f);
        mass.ScaleToMass(desc.Mass);

        using var creation = new BodyCreationSettings(shape, position, rotation, MotionType.Dynamic, PhysicsLayers.Moving)
        {
            OverrideMassProperties = OverrideMassProperties.MassAndInertiaProvided,
            MassPropertiesOverride = mass,
            Friction = desc.Friction,
            LinearDamping = 0f,
            AngularDamping = 0.05f,
            MotionQuality = MotionQuality.LinearCast,
        };
        var body = _system.BodyInterface.CreateBody(creation);
        _system.BodyInterface.AddBody(body, Activation.Activate);
        var handle = new PhysicsBody(body, _system.BodyInterface, desc.Mass);
        _dynamicBodies.Add(handle);
        return handle;
    }

    public void DestroyBody(PhysicsBody body)
    {
        _system.BodyInterface.RemoveAndDestroyBody(body.Id);
        _dynamicBodies.Remove(body);
    }

    /// <summary>
    /// Closest hit of a ray against static geometry only. <paramref name="direction"/> carries
    /// the ray length. Allocation-free.
    /// </summary>
    public bool CastRayStatic(Vector3 origin, Vector3 direction, out RayHit hit)
    {
        var ray = new Ray(origin, direction);
        if (!_system.NarrowPhaseQueryNoLock.CastRay(ray, out var result, null!, _staticOnly, null!)
            || !_staticBodies.TryGetValue(result.BodyID, out var body))
        {
            hit = default;
            return false;
        }

        var point = origin + (direction * result.Fraction);
        body.GetWorldSpaceSurfaceNormal(new SubShapeID(result.subShapeID2), point, out var normal);
        hit = new RayHit(result.Fraction, point, normal);
        return true;
    }

    public void Dispose()
    {
        foreach (var body in _dynamicBodies)
        {
            _system.BodyInterface.RemoveAndDestroyBody(body.Id);
        }

        _dynamicBodies.Clear();
        ClearStatic();
        _system.Dispose();
        _jobs.Dispose();
        _temp.Dispose();
        _objectVsBroadPhase.Dispose();
        _broadPhaseLayers.Dispose();
        _pairFilter.Dispose();
        _staticOnly.Dispose();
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
}

using System.Numerics;
using SDL;
using Slowtrip.Physics;
using Slowtrip.Render.Lighting;
using Slowtrip.Render.Props;
using Slowtrip.Render.Terrain;
using Slowtrip.Vehicles.Display;
using Slowtrip.Vehicles;
using Slowtrip.Vehicles.Simulation;
using Slowtrip.Vehicles.Towing;
using Slowtrip.Vehicles.Winching;

namespace Slowtrip.Render.Vehicles;

/// <summary>
/// Hooked winch cables and tow bars, rebuilt every frame between the last two steps. A ring ties those on a vehicle's tow point to it,
/// or each to a strap around a fixed anchor. Nothing is built or drawn while there is none. Fixed capacity, no allocation
/// after construction.
/// </summary>
public sealed unsafe class CableRenderer : IDisposable
{
    private const int Points = CableShape.MaxPoints;
    private const int Sides = 5;
    private const float ReferencePull = 25_000f; // N. Stronger winches carry a thicker cable...
    private const float PullThickening = 0.2f; // ...by the pull ratio to this power: 1.6 times for ten times the pull.
    private const float Radius = 0.013f;
    private const int RingPoints = 11;
    private const int RingSides = 5;
    private const float RingRadius = 0.045f; // On a tow point.
    private const float StrapRingRadius = 0.06f;
    private const float RingThickness = 0.011f;
    private const float StrapReach = 0.2f; // m from the prop to its ring.
    private const float StrapTurn = RingThickness + 0.004f; // m from the middle of the ring's bar to the strap around it.

    private static readonly Vector3 CableColor = new(0.20f, 0.21f, 0.23f);
    private static readonly Vector3 RingColor = new(0.62f, 0.63f, 0.65f);
    private static readonly Vector3 StrapColor = new(0.95f, 0.42f, 0.06f);
    private static readonly int VerticesPerCable = PropMeshBuilder.TubeVertexCount(Points, Sides)
        + PropMeshBuilder.TubeVertexCount(RingPoints, RingSides) + (StrapShape.MaxPoints * 6);

    private readonly PropRenderer _cables;
    private readonly WinchTarget[] _strapped; // Per winch: the anchor its strap was fitted to.
    private readonly StrapShape[] _straps;

    /// <param name="maxWinches">Fitted on the vehicles drawn; cables of those past it are not drawn.</param>
    public CableRenderer(GpuContext gpu, int maxWinches = 16)
    {
        _cables = new PropRenderer(gpu, (maxWinches * VerticesPerCable) + (VehicleFleet.MaxTowBars * TowBarMesh.VertexCount));
        _strapped = new WinchTarget[maxWinches];
        _straps = [.. Enumerable.Range(0, maxWinches).Select(_ => new StrapShape())];
    }

    /// <param name="alpha">Between the last two simulation steps.</param>
    public void Build(ReadOnlySpan<Vehicle> vehicles, ReadOnlySpan<TowBar> bars, PhysicsWorld world, float alpha)
    {
        var cables = _cables.BeginMesh();
        Span<Vector3> points = stackalloc Vector3[Points];
        var slot = -1;
        foreach (var vehicle in vehicles)
        {
            foreach (var winch in vehicle.Winches)
            {
                slot++;
                if (!winch.Attached || slot >= _strapped.Length)
                {
                    continue;
                }

                var from = vehicle.InterpolatePoint(winch.Definition.Position, winch.Definition.Side, alpha);
                var to = winch.Target.Position(alpha);
                if (Vector3.DistanceSquared(from, to) < 0.01f)
                {
                    continue;
                }

                var radius = Radius * MathF.Pow(winch.Definition.Pull / ReferencePull, PullThickening);
                var last = LastBend(winch, alpha);
                var end = winch.Target.Vehicle != null ? AddLink(ref cables, vehicles, winch, to, last, alpha) : AddStrap(ref cables, slot, winch.Target, last, world);
                var count = CableShape.Sample(winch.Path, from, end, winch.SlackAt(alpha), radius, world, points);
                if (count > 1) // Else reeled in up to its ring.
                {
                    cables.AddTube(points[..count], radius, Sides, CableColor);
                }
            }
        }

        foreach (var bar in bars)
        {
            TowBarMesh.Add(ref cables, bar, alpha);
        }

        if (cables.Count > 0 || _cables.Count > 0)
        {
            _cables.EndMesh(cables);
        }
    }

    public void Upload(SDL_GPUCopyPass* copyPass) => _cables.Upload(copyPass);

    public void Draw(SDL_GPUCommandBuffer* cmd, SDL_GPURenderPass* pass, in Matrix4x4 viewProjection, in TerrainLighting lighting, in SceneLights lights) =>
        _cables.Draw(cmd, pass, viewProjection, lighting, lights);

    public void Dispose() => _cables.Dispose();

    /// <summary>
    /// Ring through the tow point's own, across it, drawn once for all the cables hooked there: it lies between them.
    /// Returns where this cable ends, on its side of the ring.
    /// </summary>
    private static Vector3 AddLink(ref PropMeshBuilder solid, ReadOnlySpan<Vehicle> vehicles, Winch winch, Vector3 hook, Vector3 towards, float alpha)
    {
        var sum = Vector3.Zero;
        Winch? first = null;
        foreach (var vehicle in vehicles)
        {
            foreach (var other in vehicle.Winches)
            {
                if (other.Attached && other.Target == winch.Target)
                {
                    first ??= other;
                    sum += Towards(hook, LastBend(other, alpha));
                }
            }
        }

        var direction = sum.LengthSquared() > 1e-2f ? Vector3.Normalize(sum) : Vector3.UnitX;
        var across = Vector3.Cross(direction, Vector3.UnitY);
        across = across.LengthSquared() > 1e-4f ? Vector3.Normalize(across) : Vector3.UnitX;
        var center = hook + (direction * RingRadius * 1.6f);
        if (first == winch)
        {
            AddRing(ref solid, center, direction, across, RingRadius);
        }

        var pull = Towards(center, towards);
        var side = (direction * Vector3.Dot(pull, direction)) + (across * Vector3.Dot(pull, across));
        return center + ((side.LengthSquared() > 1e-4f ? Vector3.Normalize(side) : direction) * RingRadius);
    }

    /// <summary>Where the cable comes from, seen from its target: its last bend, or the winch.</summary>
    private static Vector3 LastBend(Winch winch, float alpha) =>
        winch.Path.BendCount > 0 ? winch.Path.Point(winch.Path.BendCount) : winch.Vehicle.InterpolatePoint(winch.Definition.Position, winch.Definition.Side, alpha);

    /// <summary>Strap around the prop, looped through an upright ring on the cable's side. Returns where the cable ends.</summary>
    private Vector3 AddStrap(ref PropMeshBuilder solid, int slot, in WinchTarget target, Vector3 towards, PhysicsWorld world)
    {
        var strap = _straps[slot];
        if (_strapped[slot] != target)
        {
            _strapped[slot] = target;
            strap.Fit(world, target.Position(), target.Radius);
        }

        var direction = Towards(strap.Center, towards);
        var level = new Vector3(direction.X, 0f, direction.Z);
        var share = MathF.Max(level.Length(), 0.5f); // Pulled from above, the ring stays beside the prop.
        level = level.LengthSquared() > 1e-4f ? Vector3.Normalize(level) : Vector3.UnitX;
        var center = strap.Center + (level * (strap.RadiusTowards(level) + StrapReach)) + new Vector3(0f, direction.Y / share * (strap.RadiusTowards(level) + StrapReach), 0f);
        var pull = Towards(center, towards);
        var up = Vector3.Cross(Vector3.Cross(level, Vector3.UnitY), pull);
        up = up.LengthSquared() > 1e-4f ? Vector3.Normalize(up) : Vector3.UnitY;
        AddRing(ref solid, center, pull, up, StrapRingRadius);

        Span<Vector3> points = stackalloc Vector3[StrapShape.MaxPoints];
        var count = strap.Build(center - (pull * StrapRingRadius), pull, up, StrapTurn, points);
        for (var i = 0; i + 3 < count; i += 2)
        {
            // Both sides show: around the ring, and where the strap stands off the prop.
            var (a, b, c, d) = (points[i], points[i + 2], points[i + 3], points[i + 1]);
            var normal = Vector3.Cross(b - a, d - a);
            var middle = (a + c) * 0.5f;
            solid.AddQuad(a, b, c, d, middle - normal, StrapColor);
            solid.AddQuad(a, b, c, d, middle + normal, StrapColor);
        }

        return center + (pull * StrapRingRadius);
    }

    private static void AddRing(ref PropMeshBuilder solid, Vector3 center, Vector3 u, Vector3 v, float radius)
    {
        Span<Vector3> ring = stackalloc Vector3[RingPoints];
        for (var i = 0; i < RingPoints; i++)
        {
            var (sin, cos) = MathF.SinCos(MathF.Tau * i / (RingPoints - 1));
            ring[i] = center + (((u * cos) + (v * sin)) * radius);
        }

        solid.AddTube(ring, RingThickness, RingSides, RingColor);
    }

    private static Vector3 Towards(Vector3 from, Vector3 to)
    {
        var span = to - from;
        var length = span.Length();
        return length > 1e-3f ? span / length : Vector3.UnitX;
    }
}

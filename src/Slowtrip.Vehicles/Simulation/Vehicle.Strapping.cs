using System.Numerics;
using Slowtrip.Physics;
using Slowtrip.Vehicles.Definitions;
using Slowtrip.Vehicles.Display;

namespace Slowtrip.Vehicles.Simulation;

/// <summary>A strap, in the space of the trailer that carries the load.</summary>
public readonly record struct Strap(Vector3 Load, Vector3 Floor)
{
    /// <summary>Its way over the load to where the one across from it starts, both ends included; null when each holds on its own.</summary>
    public Vector3[]? Over { get; init; }

    /// <summary>The two-wheeler it holds, which sinks on its tires; null for any other load.</summary>
    public Vehicle? Cycle { get; init; }
}

/// <summary>
/// Vehicles strapped on a trailer's floor. A strapped one is out of the physics: it goes where its carrier goes, and its weight
/// and its boxes are part of the carrier's body. It costs nothing but its pose. Strapping and unstrapping allocate.
/// </summary>
public sealed partial class Vehicle
{
    private const float StrapSpread = 0.7f; // m a strap goes lengthwise, away from the load's middle.
    private const float StrapEdge = 0.1f; // m from the floor's side.

    private readonly List<Vehicle> _loads = [];
    private readonly List<Strap> _straps = [];
    private bool _loadsChanged;
    private Vector3 _strappedPosition; // On its carrier.
    private Quaternion _strappedRotation = Quaternion.Identity;

    /// <summary>The trailer it is strapped to, null when it is free.</summary>
    public Vehicle? StrappedTo { get; private set; }

    /// <summary>What is strapped on its floor.</summary>
    public IReadOnlyList<Vehicle> Loads => _loads;

    /// <summary>Those that hold its <see cref="Loads"/>, to draw.</summary>
    public IReadOnlyList<Strap> Straps => _straps;

    /// <summary>Weight of its <see cref="Loads"/>, kg.</summary>
    public float LoadsMass
    {
        get
        {
            var mass = 0f;
            for (var i = 0; i < _loads.Count; i++)
            {
                mass += _loads[i].Mass;
            }

            return mass;
        }
    }

    /// <summary>Height of its highest point above the ground, loads included, m.</summary>
    public float LoadedHeight
    {
        get
        {
            var top = Definition.Chassis.OverallHeight;
            for (var i = 0; i < _loads.Count; i++)
            {
                top = MathF.Max(top, _loads[i]._strappedPosition.Y + _loads[i].LoadedHeight);
            }

            return top;
        }
    }

    /// <summary>What moves it: itself, or the trailer it is strapped to, or the one that one is strapped to...</summary>
    internal Vehicle Bearer
    {
        get
        {
            var bearer = this;
            while (bearer.StrappedTo is { } carrier)
            {
                bearer = carrier;
            }

            return bearer;
        }
    }

    /// <summary>Straps a vehicle where it stands. A pair joined by a hitch goes together: one call each, then <see cref="FinishLoads"/>.</summary>
    internal void StrapOn(Vehicle load)
    {
        load.Freeze();
        if (load.IsCycle)
        {
            load.HoldUpright(this);
        }

        load.Settle();
        if (load._joint is { } joint)
        {
            joint.Enabled = false;
        }

        (load._strappedPosition, load._strappedRotation) = load.PoseOn(Body);
        load.StrappedTo = this;
        load.LeaveWorld();
        load._wheelProxyMoving = false;
        _loads.Add(load);
        SetRide(0f, 0f); // It is part of the mass now; what else is loose is felt again at once.
    }

    /// <summary>Straps hold a two-wheeler straight up on the floor, off its stand, wheels where they were and in line; also one that lay there.</summary>
    private void HoldUpright(Vehicle carrier)
    {
        var lying = _fallen;
        var (at, turned) = PoseOn(carrier.Body);
        var ahead = Vector3.Transform(-Vector3.UnitZ, turned);
        turned = Quaternion.CreateFromAxisAngle(Vector3.UnitY, MathF.Atan2(-ahead.X, -ahead.Z));
        if (lying)
        {
            at.Y = carrier.FloorTop(at.Z);
        }

        var rotation = Quaternion.Normalize(carrier.Body.Rotation * turned);
        var position = carrier.Body.Position + Vector3.Transform(at, carrier.Body.Rotation);
        if (lying)
        {
            Teleport(position, rotation); // Whole again.
        }
        else
        {
            Body.Reset(position, rotation);
        }

        (_position, _rotation) = (position, rotation);
        _steer = _steering = 0f;
        for (var i = 0; i < _wheels.Length; i++)
        {
            ref var w = ref _wheels[i];
            w.Steer = 0f;
            w.InContact = true;
            w.OnEdge = false;
            w.ContactNormal = Vector3.Transform(Vector3.UnitY, carrier.Body.Rotation);
            w.ContactPoint = position + Vector3.Transform(new Vector3(0f, 0f, -_axles[_layout[i].Axle].Forward), rotation);
        }
    }

    /// <summary>Lets a load go where it is, as fast as its carrier moves. Same calls as <see cref="StrapOn"/>.</summary>
    internal void UnstrapFrom(Vehicle load)
    {
        _loads.Remove(load);
        SetRide(_rideWeight + (load.Mass * Gravity), _rideMoment + (load.Mass * Gravity * -LoadCenter(load).Z)); // Until its wheels are felt.
        load.StrappedTo = null;
        load.ReturnToWorld(Body);
        load._wheelProxyMoving = true;
        load._restSnapshots = 0;
        if (load._joint is { Enabled: false } joint && (load.Trailer ?? load.TowedBy)!.StrappedTo == null)
        {
            joint.Enabled = true;
            joint.Reset();
        }
    }

    /// <summary>After some loads came or went: the body takes their weight, balance and boxes.</summary>
    internal void FinishLoads()
    {
        var boxes = new List<ColliderBox>(_colliders);
        AddLoadBoxes(boxes, Vector3.Zero, Quaternion.Identity);
        PhysicsWorld.SetColliders(Body, boxes.ToArray(), _wheelColliders);
        TieStraps();
        _loadsChanged = true;
        WeighCargo();
        for (var i = 0; i < _loads.Count; i++)
        {
            _loads[i].FollowCarrier();
        }

        Body.Wake();
    }

    /// <summary>Standing still for good: nothing of it moves until it is let go.</summary>
    private void Settle()
    {
        Throttle = Brake = 0f;
        ForwardSpeed = 0f;
        for (var i = 0; i < _wheels.Length; i++)
        {
            _wheels[i].AngularVelocity = 0f;
            _wheels[i].HubRate = 0f;
            _wheels[i].PreviousCompression = _wheels[i].Compression;
            _wheels[i].PreviousSpringCompression = _wheels[i].SpringCompression;
        }

        Articulation?.Settle();
        Snapshot();
        _pose.CopyTo(_previousPose, 0);
        _previousSteeringPose = _steeringPose;
    }

    /// <summary>Goes where its carrier went, with its own loads.</summary>
    private void FollowCarrier()
    {
        var carrier = StrappedTo!;
        var rotation = Quaternion.Normalize(carrier.Body.Rotation * _strappedRotation);
        var position = carrier.Body.Position + Vector3.Transform(_strappedPosition, carrier.Body.Rotation);
        var turn = Quaternion.Normalize(rotation * Quaternion.Conjugate(_rotation));
        for (var i = 0; i < _wheels.Length; i++)
        {
            ref var w = ref _wheels[i]; // Tires stay drawn squashed on the floor.
            w.ContactPoint = position + Vector3.Transform(w.ContactPoint - _position, turn);
            w.ContactNormal = Vector3.Transform(w.ContactNormal, turn);
        }

        _previousPosition = _position;
        _previousRotation = _rotation;
        _position = position;
        _rotation = rotation;
        Body.Carry(position, rotation);
        PlaceHinged(position, rotation);
        PlacePlatforms();
        for (var i = 0; i < _loads.Count; i++)
        {
            _loads[i].FollowCarrier();
        }
    }

    /// <summary>Boxes of its loads, and of theirs, in the space of the carrier they all end up on.</summary>
    private void AddLoadBoxes(List<ColliderBox> boxes, Vector3 position, Quaternion rotation)
    {
        foreach (var load in _loads)
        {
            var at = position + Vector3.Transform(load._strappedPosition, rotation);
            var facing = Quaternion.Normalize(rotation * load._strappedRotation);
            foreach (var box in load._colliders)
            {
                boxes.Add(new ColliderBox(at + Vector3.Transform(box.Center, facing), box.HalfExtents) { Rotation = Quaternion.Normalize(facing * box.Rotation) });
            }

            load.AddLoadBoxes(boxes, at, facing);
        }
    }

    /// <summary>Weight of the loads times where it is, and their inertia about <paramref name="center"/>, in vehicle space.</summary>
    private Matrix4x4 LoadsInertia(Vector3 center)
    {
        var inertia = default(Matrix4x4);
        foreach (var load in _loads)
        {
            // Its box, turned with it: as large as it reaches along each of the carrier's axes.
            var size = load._emptyInertiaBox;
            var x = Vector3.Abs(Vector3.Transform(new Vector3(size.X, 0f, 0f), load._strappedRotation));
            var y = Vector3.Abs(Vector3.Transform(new Vector3(0f, size.Y, 0f), load._strappedRotation));
            var z = Vector3.Abs(Vector3.Transform(new Vector3(0f, 0f, size.Z), load._strappedRotation));
            inertia += PhysicsBody.BoxInertia(x + y + z, load.Mass, LoadCenter(load) - center);
        }

        return inertia;
    }

    private static Vector3 LoadCenter(Vehicle load) => load._strappedPosition + Vector3.Transform(load.CenterOfMass, load._strappedRotation);

    /// <summary>Four per load: from its front and rear ends, down to both sides of the floor. Those of a load on tracks go over its belts, those of one on wheel bogies over each of these.</summary>
    private void TieStraps()
    {
        _straps.Clear();
        var c = Definition.Chassis;
        var side = (c.Width * 0.5f) - StrapEdge;
        var rear = -c.BodyForward + (c.Length * 0.5f) - StrapEdge;
        foreach (var load in _loads)
        {
            if (load.IsCycle)
            {
                TieCycle(load, side, rear);
                continue;
            }

            var d = load.Definition;
            if (d.Tracks is { } tracks)
            {
                TieTracks(load, tracks, side, rear);
                continue;
            }

            if (d.Axles[0].Suspension.Kind == SuspensionKind.WheelBogie)
            {
                TieBogies(load, side, rear);
                continue;
            }

            if (d.Articulation != null)
            {
                TieFrames(load, side, rear);
                continue;
            }

            var front = -d.Chassis.BodyForward - (d.Chassis.Length * 0.5f);
            for (var end = -1f; end <= 1f; end += 2f)
            {
                // At the height of its bumpers, or of its frame.
                var height = float.Lerp(d.BodyBottom, d.Chassis.BeltHeight, 0.35f);
                var z = end < 0f ? front : front + d.Chassis.Length;
                for (var across = -1f; across <= 1f; across += 2f)
                {
                    var hook = load._strappedPosition + Vector3.Transform(new Vector3(across * d.Chassis.Width * 0.3f, height, z), load._strappedRotation);
                    var away = Vector3.Transform(new Vector3(across, 0f, end * StrapSpread), load._strappedRotation);
                    var floor = new Vector3(MathF.CopySign(side, away.X), 0f, Math.Clamp(hook.Z + away.Z, -c.BodyForward - (c.Length * 0.5f) + StrapEdge, rear));
                    floor.Y = FloorTop(floor.Z);
                    _straps.Add(new Strap(hook, floor));
                }
            }
        }
    }

    /// <summary>One over each belt, front to rear: the two front halves first.</summary>
    /// <inheritdoc cref="TieCycle"/>
    private void TieTracks(Vehicle load, TracksDefinition t, float side, float rear)
    {
        Span<Vector2> bends = stackalloc Vector2[TrackPath.MostStrapPoints];
        var first = _straps.Count;
        for (var across = -0.5f; across <= 0.5f; across++)
        {
            var middle = new Vector3(across * load.Definition.Axles[0].Track, 0f, 0f);
            var front = Foot(load, middle + new Vector3(0f, 0f, -t.Front.Forward - t.Front.Radius - StrapSpread), side, rear);
            var back = Foot(load, middle + new Vector3(0f, 0f, -t.Rear.Forward + t.Rear.Radius + StrapSpread), side, rear);
            var count = TrackPath.StrapOver(t, Along(load, front, middle, -Vector3.UnitZ), Along(load, back, middle, -Vector3.UnitZ), bends);
            var over = Over(load, middle, -Vector3.UnitZ, bends[..count]);
            _straps.Insert(first + (across < 0f ? 0 : 1), new Strap(over[0], front) { Over = over });
            _straps.Add(new Strap(over[^1], back));
        }
    }

    /// <summary>One over the two wheels of each side of each bogie, where they stand, folded or not, with their tracks if it wears any.</summary>
    /// <inheritdoc cref="TieCycle"/>
    private void TieBogies(Vehicle load, float side, float rear)
    {
        const float Reach = 0.4f; // m from a tire to a ratchet: there is another bogie past it.
        var d = load.Definition;
        Span<Vector2> bends = stackalloc Vector2[TrackPath.MostStrapPoints];
        for (var wheel = 0; wheel < load._pose.Length; wheel++)
        {
            if (d.BogiePartner(wheel / 2) <= wheel / 2)
            {
                continue;
            }

            var (ahead, behind) = (load._pose[wheel].Center, load._pose[wheel + 2].Center);
            var middle = ((ahead + behind) * 0.5f) with { Y = 0f };
            var way = Vector3.Normalize((ahead - behind) with { Y = 0f });
            var radius = d.Axles[wheel / 2].Wheel.Radius + (load.BogieTracks is { On: true } tracks ? tracks.Definition.Thickness : 0f);
            ReadOnlySpan<TrackCircle> wheels = [new(new Vector2(Vector3.Dot(ahead - middle, way), ahead.Y), radius), new(new Vector2(Vector3.Dot(behind - middle, way), behind.Y), radius)];
            var front = Foot(load, middle + (way * (wheels[0].Center.X + radius + Reach)), side, rear);
            var back = Foot(load, middle + (way * (wheels[1].Center.X - radius - Reach)), side, rear);
            var count = TrackPath.StrapOver(wheels, Along(load, front, middle, way), Along(load, back, middle, way), bends);
            var over = Over(load, middle, way, bends[..count]);
            _straps.Add(new Strap(over[0], front) { Over = over });
            _straps.Add(new Strap(over[^1], back));
        }
    }

    /// <summary>From the tow points at the front of one frame and the rear of the other, folded or not, out past its wheels: neither frame is left loose.</summary>
    /// <inheritdoc cref="TieCycle"/>
    private void TieFrames(Vehicle load, float side, float rear)
    {
        const float Apart = 0.25f; // m from the centreline to a hook.
        const float Past = 0.5f; // m from the wheels, or the end of the frame, to a ratchet.
        var d = load.Definition;
        var hinge = load.InterpolateHinge(1f);
        for (var end = 1f; end >= -1f; end -= 2f)
        {
            var axle = d.Axles[end > 0f ? 0 : ^1];
            var held = Array.Find(d.TowPoints, p => p.Side == (end > 0f ? VehicleSide.Front : VehicleSide.Rear));
            var (height, forward) = held != null ? (held.Height, held.Forward) : (axle.Wheel.Radius, axle.Forward);
            var past = end * (MathF.Max(end * forward, (end * axle.Forward) + axle.Wheel.Radius) + Past);
            var on = d.IsHingedAt(forward) ? hinge : Matrix4x4.Identity;
            for (var across = -1f; across <= 1f; across += 2f)
            {
                var hook = Vector3.Transform(new Vector3(across * Apart, height, -forward), on);
                var foot = Foot(load, Vector3.Transform(new Vector3(across * axle.Track * 0.5f, 0f, -past), on), side, rear);
                _straps.Add(new Strap(load._strappedPosition + Vector3.Transform(hook, load._strappedRotation), foot));
            }
        }
    }

    /// <summary>On the floor, as close as there is some to a point in the space of the load.</summary>
    /// <inheritdoc cref="TieCycle"/>
    private Vector3 Foot(Vehicle load, Vector3 at, float side, float rear)
    {
        var c = Definition.Chassis;
        var foot = load._strappedPosition + Vector3.Transform(at, load._strappedRotation);
        foot = new Vector3(Math.Clamp(foot.X, -side, side), 0f, Math.Clamp(foot.Z, -c.BodyForward - (c.Length * 0.5f) + StrapEdge, rear));
        return foot with { Y = FloorTop(foot.Z) };
    }

    /// <summary>How far a point of the floor is from <paramref name="middle"/> along <paramref name="way"/>, both in the space of the load.</summary>
    private static float Along(Vehicle load, Vector3 foot, Vector3 middle, Vector3 way) =>
        Vector3.Dot(Vector3.Transform(foot - load._strappedPosition, Quaternion.Conjugate(load._strappedRotation)) - middle, way);

    /// <summary>The bends of a strap, along <paramref name="way"/> and up from <paramref name="middle"/>, in the space of this trailer.</summary>
    private static Vector3[] Over(Vehicle load, Vector3 middle, Vector3 way, ReadOnlySpan<Vector2> bends)
    {
        var over = new Vector3[bends.Length];
        for (var i = 0; i < over.Length; i++)
        {
            over[i] = load._strappedPosition + Vector3.Transform(middle + (way * bends[i].X) + (Vector3.UnitY * bends[i].Y), load._strappedRotation);
        }

        return over;
    }

    /// <summary>
    /// A two-wheeler: round the crown of its fork and its saddle or what holds it, down to both sides close to it, wherever it stands across the floor. The
    /// ratchets stay on what there is of floor: not over the side, nor in the gap between two runways.
    /// </summary>
    /// <param name="side">Furthest a strap is fixed from the middle of the floor, m; <paramref name="rear"/> the furthest back.</param>
    /// <param name="rear"><inheritdoc cref="TieCycle" path="/param[@name='side']"/></param>
    private void TieCycle(Vehicle load, float side, float rear)
    {
        const float Beside = 0.42f; // m from the bike to a ratchet...
        const float Along = 0.3f; // ...and lengthwise, away from its middle.
        var c = Definition.Chassis;
        var gap = Definition.Trailer!.Deck!.OpenHalfWidth;
        var inner = gap > 0f ? MathF.Min(gap + StrapEdge, side) : 0f;
        var d = load.Definition;
        var standing = load._strappedPosition.X; // Its runway.
        for (var end = -1f; end <= 1f; end += 2f)
        {
            for (var across = -1f; across <= 1f; across += 2f)
            {
                var at = d.Cycle!.StrapHook(d.Axles[0], atRear: end > 0f, across);
                var hook = load._strappedPosition + Vector3.Transform(at, load._strappedRotation);
                var foot = load._strappedPosition + Vector3.Transform(new Vector3(across * Beside, 0f, at.Z + (end * Along)), load._strappedRotation);
                foot.X = Math.Clamp(foot.X, -side, side);
                if (MathF.Abs(foot.X) < inner)
                {
                    foot.X = MathF.CopySign(inner, standing);
                }

                foot.Z = Math.Clamp(foot.Z, -c.BodyForward - (c.Length * 0.5f) + StrapEdge, rear);
                foot.Y = FloorTop(foot.Z);
                _straps.Add(new Strap(hook, foot) { Cycle = load });
            }
        }
    }

    /// <summary>Height of the floor there, on the neck or not.</summary>
    private float FloorTop(float z)
    {
        var c = Definition.Chassis;
        return c.Neck is { } neck && -z > neck.RearForward(c) ? neck.Top : c.BeltHeight;
    }
}

using System.Numerics;
using Slowtrip.Physics;
using Slowtrip.Vehicles.Definitions;

namespace Slowtrip.Vehicles.Simulation;

/// <summary>Tires against the ground: what they meet, how much they give, how obstacles stop them.</summary>
public sealed partial class Vehicle
{
    private const float MinContactUp = 0.26f; // Steepest tire contact the suspension takes (~75° from up).
    private const float EdgeOffPlane = 0.01f; // m. A swept contact closer to the plane under the hub is that ground...
    private const float EdgeFade = 0.03f; // ...and over this much more, it becomes an edge.
    private const float SweepError = 0.005f; // m. How far the sweep may disagree with the plane under the hub.
    private const float MaxSweepOverlap = 0.5f; // Of the radius: a sweep starting deeper is not trusted.
    private const float WallAboveSupport = 0.03f; // m. A steep face met lower than this above what carries the tire is that step's own riser.
    private const float RidgeFrom = 0.99f; // Cosine (~8°) between the swept contact and the ground under the hub: a ridge starts...
    private const float RidgeTo = 0.9f; // ...and is one entirely (~26°).
    private const float PatchTime = 0.06f; // s for firmness and contact normal to follow the ground, standing...
    private const float UnsprungPatchTime = 1f; // The same standing on an axle without springs: no damper takes what a contact that hesitates between an edge and the ground beside it gives.
    private const float PatchLength = 0.12f; // ...or the distance rolled, m: about a contact patch.
    private const float LipFrom = 0.05f; // Upward part of the line from a lip to the hub: lower, the lip only blocks the wheel...
    private const float LipTo = 0.5f; // ...and from here on it carries it like any edge.
    private const float SettleSpeed = 0.003f; // m/s. Hubs moving faster: no sleep yet.
    private const float ReboundTime = 0.05f; // s for a tire nothing presses to get round again.
    private const float SquashRecoverySpeed = 1f; // m/s at which a tire found too deep squashes, on top of its closing speed.
    private const float RimRecoverySpeed = 0.3f; // m/s at which a rim found too deep climbs back out, on top of its closing speed.
    private const float WallRecovery = 0.2f; // Share of a tire's overlap with a wall taken back per step...
    private const float WallRecoverySpeed = 0.05f; // ...at most this fast, m/s: no rebound.

    /// <summary>
    /// What wheel <paramref name="i"/>'s tire meets. The tire, unsquashed, swept down the suspension axis
    /// finds where it first touches; a ray down the same axis finds the ground under the hub, which tells
    /// even ground (the swept point lies on the ray's plane) from an edge.
    /// </summary>
    /// <returns>Whether firmness or normal still ease towards the ground: the vehicle has not settled.</returns>
    private bool ProbeTire(PhysicsWorld world, int i, Vector3 position, Quaternion rotation, Vector3 up, float dt)
    {
        ref readonly var l = ref _layout[i];
        ref var w = ref _wheels[i];
        var body = BodyOf(l.Axle);
        var tire = Definition.Tire;
        var travel = _axles[l.Axle].Suspension.Travel;
        var radius = _axles[l.Axle].Wheel.Radius;
        var lift = TrackLift(l.Axle); // The ground is as much higher under tracks.
        var mount = position + Vector3.Transform(l.Mount + new Vector3(0f, SwingOf(i), 0f), rotation);
        var rate = Simulation.TirePressure.Stiffness(tire, l.TireRate, TirePressure);
        var contact = new TireContact
        {
            Height = float.NegativeInfinity,
            Normal = up,
            Rate = rate,
            EdgeRate = rate * tire.EdgeStiffness,
            Damping = l.TireRate * tire.DampingTime,
            RimDeflection = l.RimDeflection,
            EdgeRimDeflection = l.RimDeflection,
            Climb = w.Climb,
            PreviousDeflection = w.TireDeflection,
        };

        if (world.CastRay(Scope, mount, -up * l.Reach, out var ray))
        {
            contact.Height = travel + radius + lift - (ray.Fraction * l.Reach);
            contact.Point = ray.Point;
            contact.Normal = ray.Normal;
            contact.Surface = ray.Surface;
            contact.Platform = ray.Platform;
        }

        _met[i] = contact.Point;
        var sweep = l.Reach - radius;
        var heading = rotation * Quaternion.CreateFromAxisAngle(Vector3.UnitY, -w.Steer);
        var uneven = 0f;
        var lip = new Lip { Carries = 1f };
        var patch = float.NegativeInfinity; // Height of the ground under the hub.
        world.CastWheel(Scope, _wheelShapes[l.Axle], mount, heading, -up * sweep, up, MinContactUp, float.MaxValue, out var hits);
        if (hits.Support is { } edge && edge.Penetration < MaxSweepOverlap * radius)
        {
            var under = contact.Height;
            var axle = Vector3.Transform(Vector3.UnitX, heading);
            var edgeUp = Vector3.Dot(edge.Normal, up);
            var middle = edge.Point - (axle * Vector3.Dot(edge.Point - mount, axle)); // In the wheel's plane: a flat tread touches along a line across its width.
            var lone = 1f;
            _met[i] = middle;
            contact.Height = travel + lift - (edge.Fraction * sweep) + (edge.Penetration / edgeUp);
            uneven = 1f;
            var rim = l.RimDeflection / edgeUp; // Down to there the edge alone carries: its rim stop comes first.
            contact.Gap = rim;
            patch = under;
            if (under > float.NegativeInfinity)
            {
                // Where the tire meets the ray's plane, exactly: the sweep is only good to a few millimetres,
                // which would shake the load on even ground.
                var lean = Vector3.Dot(ray.Normal, axle);
                var toPlane = (radius * MathF.Sqrt(MathF.Max(1f - (lean * lean), 0f))) + (TreadHalfWidth(_axles[l.Axle].Wheel) * MathF.Abs(lean));
                var plane = under - radius + (toPlane / MathF.Max(Vector3.Dot(ray.Normal, up), MinContactUp));
                contact.Height = Math.Clamp(plane, contact.Height - SweepError, contact.Height + SweepError);

                var apart = Math.Clamp((MathF.Abs(Vector3.Dot(edge.Point - ray.Point, ray.Normal)) - EdgeOffPlane) / EdgeFade, 0f, 1f);

                // On that plane but not square to it: a ridge right under the hub, no patch to rest on.
                var ridge = Math.Clamp((RidgeFrom - Vector3.Dot(edge.Normal, ray.Normal)) / (RidgeFrom - RidgeTo), 0f, 1f);
                uneven = MathF.Max(apart, ridge);
                lone = apart;
                contact.Gap = MathF.Max(apart * MathF.Min(contact.Height - under, rim), ridge * (1f - apart) * rim);
            }

            if (lone > 0f)
            {
                lip = FindLip(mount - (up * (travel - w.HubCompression)), middle, up, radius);
                edgeUp = float.Lerp(lip.Up, edgeUp, lip.Carries);
                if (lip.Carries == 0f)
                {
                    uneven = 0f; // As high as the hub: a wall. What carries is the ground.
                    contact.Height = under;
                    contact.Gap = 0f;
                }
            }

            if (uneven > 0f)
            {
                // Each pushes as it is squashed: ground that carries most keeps its own direction.
                var hub = w.HubCompression;
                var onEdge = contact.EdgeRate * edgeUp * MathF.Max(float.Lerp(lip.Squash, (contact.Height - hub) * edgeUp, lip.Carries), 0f);
                var onGround = (rate - contact.EdgeRate) * MathF.Max(contact.Height - contact.Gap - hub, 0f);
                uneven *= onEdge + onGround > 0f ? onEdge / (onEdge + onGround) : 1f;

                contact.Point = under > float.NegativeInfinity ? Vector3.Lerp(contact.Point, middle, uneven) : middle;
                contact.Normal = Vector3.Normalize(Vector3.Lerp(contact.Normal, Vector3.Lerp(lip.Normal, edge.Normal, lip.Carries), uneven));
                contact.Surface = uneven > 0.5f ? edge.Surface : contact.Surface;
                contact.Platform = uneven > 0.5f ? edge.Platform : contact.Platform;
            }
        }

        var met = contact.Normal;
        var easing = false;
        if (w.InContact && contact.Touches)
        {
            var settle = _suspensions[l.Axle].IsUnsprung && !IsTracked ? UnsprungPatchTime : PatchTime;
            var ease = 1f - MathF.Exp(-((dt / settle) + (MathF.Abs(ForwardSpeed) * dt / PatchLength)));
            var gap = contact.Gap - w.TireGap;
            var turn = contact.Normal - w.ContactNormal;
            easing = MathF.Abs(gap) > 1e-3f || turn.LengthSquared() > 1e-4f;
            if (easing)
            {
                contact.Gap = lip.Carries < 1f ? contact.Gap : w.TireGap + (gap * ease); // Beside a lip, its top is no ground yet.
                contact.Normal = Vector3.Normalize(w.ContactNormal + (turn * ease));
            }
        }

        contact.Up = MathF.Max(Vector3.Dot(contact.Normal, up), MinContactUp);
        w.TireGap = contact.Gap;
        if (lip.Carries is > 0f and < 1f)
        {
            // The sweep, coming from above, has the wheel already on top of the lip. It is beside it: only
            // what the lip squashes, from where the hub is, pushes, and little of that upwards.
            var hub = w.HubCompression;
            var firm = patch; // Never the top of the lip: the wheel is not on it.
            var approach = MathF.Max(-Vector3.Dot(VelocityOver(body, contact.Platform, contact.Point), met), 0f) + SquashRecoverySpeed;
            var onTop = MathF.Min((contact.Height - hub) * contact.Up, w.TireDeflection + (approach * dt)); // As below: no faster than it closes.
            var squash = float.Lerp(lip.Squash, MathF.Max(onTop, lip.Squash), lip.Carries);
            contact.Up = float.Lerp(lip.Up, contact.Up, lip.Carries);
            contact.Height = MathF.Max(hub + (squash / contact.Up), firm);
            contact.Gap = contact.Height - firm;
            contact.EdgeRimDeflection /= lip.Carries;
            contact.PreviousDeflection = contact.Squash(hub); // Squashed sideways so far: no blow from below.
        }

        // Signed: a body moving away takes the rim off the ground. On the bump stop nothing climbs back
        // out: it would wind the stop up like a spring, and be shot out by it.
        var velocity = VelocityOver(body, contact.Platform, contact.Point);
        var closing = -Vector3.Dot(velocity, contact.Normal) / contact.Up;
        if (uneven > 0f)
        {
            closing = MathF.Max(closing, -Vector3.Dot(velocity, met) / MathF.Max(Vector3.Dot(met, up), MinContactUp)); // The edge itself: the eased normal lags behind.
        }

        var recovery = w.HubCompression < Suspension.BumpStopStart * travel ? RimRecoverySpeed : 0f;
        contact.RimReach = w.HubCompression + ((closing + recovery) * dt);

        // Nor does the tire squash faster than the wheel closes on the ground, however high the sweep finds it.
        // Beside a lip, done above.
        if (contact.Touches && (lip.Carries is 0f or 1f))
        {
            var firm = contact.Height - contact.Gap;
            contact.Height = MathF.Min(contact.Height, w.HubCompression + (w.TireDeflection / contact.Up) + ((MathF.Max(closing, 0f) + SquashRecoverySpeed) * dt));
            contact.Gap = MathF.Max(contact.Height - firm, 0f);
        }

        w.ContactPoint = contact.Point;
        w.ContactNormal = contact.Normal;
        w.Surface = contact.Surface;
        w.Platform = contact.Platform;
        w.WallPlatform = null;
        w.OnEdge = contact.Touches && uneven > 0.5f;
        _tires[i] = contact;
        w.WallNormal = Vector3.Zero;
        w.Climb = 0f;
        w.WallRise = 0f;
        if (l.Axle >= Definition.Axles.Length)
        {
            return easing; // The ends of a belt look ahead for what stops them: see StopNoses.
        }

        if (lip.Carries < 1f && lip.Squash > 0f)
        {
            w.WallNormal = lip.Normal;
            w.WallPoint = lip.Point;
            w.WallPlatform = hits.Support?.Platform;
            w.WallRise = MathF.Max(lip.Rise, 0f);
        }
        else if (hits.Wall is { } wall && wall.Penetration < MaxSweepOverlap * radius && w.HubCompression <= travel - (wall.Fraction * sweep)
            && Vector3.Dot(wall.Point - (hits.Support?.Point ?? ray.Point), up) > WallAboveSupport)
        {
            // Too steep to ride on: the tire only stops against it (see ApplyWallStop). Not the riser of a
            // step that already carries the tire: that one is being climbed.
            w.WallNormal = wall.Normal;
            w.WallPoint = wall.Point;
            w.WallPlatform = wall.Platform;
        }

        return easing;
    }

    /// <summary>An edge beside the wheel, seen from where its hub is.</summary>
    private struct Lip
    {
        public Vector3 Point;
        public Vector3 Normal; // Towards the hub.
        public float Up; // Its upward part.
        public float Rise; // Hub above the edge, m.
        public float Squash; // Of the tread, towards the hub, m.
        public float Carries; // 0: blocks the wheel, 1: carries it.
    }

    private static Lip FindLip(Vector3 hub, Vector3 point, Vector3 up, float radius)
    {
        var arm = hub - point;
        var distance = MathF.Max(arm.Length(), 1e-3f);
        var rise = Vector3.Dot(arm, up);
        return new Lip
        {
            Point = point,
            Normal = arm / distance,
            Up = rise / distance,
            Rise = rise,
            Squash = radius - distance,
            Carries = Math.Clamp(((rise / distance) - LipFrom) / (LipTo - LipFrom), 0f, 1f),
        };
    }

    /// <summary>
    /// Puts the hub of wheel <paramref name="i"/> where its suspension and its tire push equally
    /// (<see cref="TireContact.Balance"/>). What the last step's load holds beyond the wheel's own
    /// spring comes from the rest of the axle: taken as it was.
    /// </summary>
    /// <returns>Whether the tire is still squashing: the vehicle has not settled.</returns>
    private bool BalanceTire(int i, float dt)
    {
        ref readonly var contact = ref _tires[i];
        ref var w = ref _wheels[i];
        var s = _suspensions[_layout[i].Axle];
        var touched = w.InContact;
        w.PreviousCompression = w.Compression;
        w.InContact = contact.Touches;
        if (!w.InContact)
        {
            w.Compression = float.NegativeInfinity;
            w.TireDeflection *= 1f - MathF.Min(dt / ReboundTime, 1f);
            return w.TireDeflection > 1e-4f;
        }

        var offset = touched ? w.Load + w.Relief - Suspension.SpringForce(s, w.HubCompression, w.HubRate) : 0f;
        var hub = contact.Balance(s, w.HubCompression, offset, dt);
        var deflection = MathF.Min(contact.Squash(hub), _layout[i].RimDeflection);
        var moving = MathF.Abs(deflection - w.TireDeflection) > SettleSpeed * dt;
        w.HubRate = (MathF.Min(hub, s.Travel) - MathF.Min(w.HubCompression, s.Travel)) / dt;
        w.HubCompression = w.Compression = hub;
        w.TireDeflection = deflection;
        return moving && w.Relief == 0f; // Held up under the axle, the tire pushes the hub down again every step.
    }

    /// <summary>A beam nothing holds but its load.</summary>
    private static readonly SuspensionDefinition FreeBeam = new() { Kind = SuspensionKind.OscillatingAxle, Spring = SpringKind.Coil, Stiffness = 1e-3f, Damping = 0f, Travel = 10f };

    /// <summary>
    /// The same as <see cref="BalanceTire"/> for both wheels of a beam that rocks: those of an oscillating axle, or one behind the other on a bogie. It rocks freely, so each hub goes where
    /// its tire carries its share of the load, and only their middle is held by the frame. On a stop, it is one piece with the frame: both hubs go
    /// together to where the two tires push as the pin does. One solution leads to the other: at the stop they are the same.
    /// </summary>
    /// <param name="swing">Compression of one less that of the other when the beam is on a stop, m.</param>
    private bool BalanceSwing(int left, int right, float swing, float dt)
    {
        const int Rounds = 5;
        const float Close = 20f; // N
        ref readonly var a = ref _tires[left];
        ref readonly var b = ref _tires[right];
        ref var l = ref _wheels[left];
        ref var r = ref _wheels[right];
        var s = _suspensions[_layout[left].Axle];
        var (hubLeft, hubRight) = (a.Height, b.Height); // Nothing on them.
        _swingHold[left] = 0f;
        if (a.Touches && b.Touches)
        {
            var (loadLeft, loadRight) = (l.Load + l.Relief, r.Load + r.Relief);
            var load = (loadLeft + loadRight) * 0.5f; // On each side of the pin.
            var shift = l.InContact && r.InContact && !_swingStopped[left] ? (loadLeft - loadRight) * 0.5f : 0f; // What side forces move from one to the other.
            var slope = 1f + ((s.Stiffness + (s.Damping / dt)) * 0.5f * ((1f / a.Rate) + (1f / b.Rate)));
            for (var i = 0; i < Rounds; i++)
            {
                hubLeft = a.Balance(FreeBeam, l.HubCompression, load + shift, dt);
                hubRight = b.Balance(FreeBeam, r.HubCompression, load - shift, dt);
                var off = PinPush(s, (hubLeft + hubRight) * 0.5f, l.SpringCompression, dt) - load;
                if (MathF.Abs(off) < Close)
                {
                    break;
                }

                load = MathF.Max(load + (off / slope), 0f);
            }
        }

        var leftHigh = hubLeft >= hubRight;
        ref readonly var high = ref (leftHigh ? ref a : ref b);
        ref readonly var low = ref (leftHigh ? ref b : ref a);
        _swingStopped[left] = a.Touches && b.Touches ? MathF.Abs(hubLeft - hubRight) > swing : high.Height > swing * 0.5f; // On one wheel, the beam rocks until it stops.
        if (_swingStopped[left])
        {
            var middle = StoppedMiddle(s, high, low, swing * 0.5f, l.SpringCompression, dt);
            var (up, down) = (middle + (swing * 0.5f), middle - (swing * 0.5f));
            (hubLeft, hubRight) = leftHigh ? (up, down) : (down, up);
            _swingHold[left] = (high.Force(up, dt) - low.Force(down, dt)) * (leftHigh ? 1f : -1f);
        }

        return SettleOnTire(left, hubLeft, dt) | SettleOnTire(right, hubRight, dt);
    }

    /// <summary>What the frame pushes down with on each side of the pin of an oscillating axle.</summary>
    private static float PinPush(SuspensionDefinition s, float middle, float previous, float dt) =>
        Suspension.SpringForce(s, middle, (Math.Clamp(middle, -s.Travel, s.Travel) - previous) / dt);

    /// <summary>Where the middle of a beam on its stop is in balance, one hub <paramref name="half"/> above it and the other as much below. The more it goes up, the more the pin pushes and the less the tires do.</summary>
    private static float StoppedMiddle(SuspensionDefinition s, in TireContact high, in TireContact low, float half, float previous, float dt)
    {
        const int Halvings = 22; // From 0.5 m to less than a micron.
        var top = MathF.Max(high.Height - half, low.Height + half);
        var bottom = MathF.Max(high.Touches ? high.Lowest - half : float.NegativeInfinity, low.Touches ? low.Lowest + half : float.NegativeInfinity); // On a rim: rigid.
        bottom = MathF.Min(bottom, top);
        for (var i = 0; i < Halvings; i++)
        {
            var middle = (top + bottom) * 0.5f;
            if (2f * PinPush(s, middle, previous, dt) > high.Force(middle + half, dt) + low.Force(middle - half, dt))
            {
                top = middle;
            }
            else
            {
                bottom = middle;
            }
        }

        return (top + bottom) * 0.5f;
    }

    private bool SettleOnTire(int i, float hub, float dt)
    {
        ref readonly var contact = ref _tires[i];
        ref var w = ref _wheels[i];
        w.PreviousCompression = w.Compression;
        w.InContact = contact.Touches;
        if (!w.InContact)
        {
            w.Compression = float.NegativeInfinity;
            w.TireDeflection *= 1f - MathF.Min(dt / ReboundTime, 1f);
            return w.TireDeflection > 1e-4f;
        }

        var deflection = MathF.Min(contact.Squash(hub), _layout[i].RimDeflection);
        var moving = MathF.Abs(deflection - w.TireDeflection) > SettleSpeed * dt;
        w.HubRate = (hub - w.HubCompression) / dt;
        w.HubCompression = w.Compression = hub;
        w.TireDeflection = deflection;
        return moving && w.Relief == 0f;
    }

    /// <summary>
    /// A tire against an edge: the ground pushes along the contact normal, whose upward part is the
    /// suspension's load. Its horizontal part only stops the wheel closing on the edge, never pushes it
    /// away: the rubber soaks up the energy, a tire squashed on a step it cannot climb does not throw the
    /// vehicle back. Against a face too steep to ride on, the same stop, as hard as it takes: the tire
    /// squashes against it as much as it is pushed, never more.
    /// </summary>
    private void ApplyEdgeStop(int i, Vector3 position, Quaternion rotation, Vector3 up, int contacts, int walls, float dt)
    {
        ref readonly var w = ref _wheels[i];
        var body = BodyOf(_layout[i].Axle);
        if (w.WallNormal != Vector3.Zero)
        {
            ApplyWallStop(i, position, rotation, up, walls, dt);
            if (w.WallRise > 0f)
            {
                return; // The same edge.
            }
        }
        else
        {
            _wheels[i].WallSquash *= 1f - MathF.Min(dt / ReboundTime, 1f);
        }

        if (!w.InContact || w.Load <= 0f)
        {
            return;
        }

        var n = w.ContactNormal;
        var normalUp = Vector3.Dot(n, up);
        var side = n - (up * normalUp);
        if (IsCycle)
        {
            if (RollsOnGround(w))
            {
                return; // See SteadyLean.
            }

            var across = Vector3.Normalize(Vector3.Cross(Vector3.Transform(-Vector3.UnitZ, rotation), up));
            side -= across * Vector3.Dot(side, across); // Leaning is no slope to be stopped by.
        }

        var sideLength = side.Length();
        if (sideLength < 0.05f)
        {
            return; // Near-flat ground: the tire's own forces cover it.
        }

        side /= sideLength;
        var closing = -Vector3.Dot(VelocityOver(body, w.Platform, w.ContactPoint), side);
        if (closing <= 0f)
        {
            return;
        }

        var push = w.Load * sideLength / MathF.Max(normalUp, MinContactUp);
        var stop = closing * MassAgainst(body, w.Platform, w.ContactPoint, side) / (Math.Max(contacts, 1) * dt);
        var force = side * MathF.Min(push, stop);
        body.AddForce(force, PushedAt(w.ContactPoint, rotation));
        PushPlatform(w.Platform, -force, w.ContactPoint);
    }

    /// <summary>
    /// A tire against a face too steep to ride on: a spring as stiff as under load, that only ever
    /// takes the closing speed and the tire's own push, then the rim, rigid. It never throws the vehicle
    /// back: what is squashed beyond the push comes back slowly. The face is taken as vertical-ish: the
    /// squash is measured across it, from the hub, a radius against the tread, half a width against the sidewall.
    /// </summary>
    private void ApplyWallStop(int i, Vector3 position, Quaternion rotation, Vector3 up, int walls, float dt)
    {
        ref var w = ref _wheels[i];
        ref readonly var l = ref _layout[i];
        var body = BodyOf(l.Axle);
        var wall = w.WallNormal - (up * Vector3.Dot(w.WallNormal, up));
        if (wall.LengthSquared() < 1e-4f)
        {
            w.WallSquash = 0f;
            return;
        }

        wall = Vector3.Normalize(wall);
        var hub = position + Vector3.Transform(WheelCenter(i, w.Compression), rotation);
        var wheel = _axles[l.Axle].Wheel;
        var (sin, cos) = MathF.SinCos(w.Steer);
        var along = MathF.Abs(Vector3.Dot(Vector3.Transform(new Vector3(cos, 0f, sin), rotation), wall)); // 1: against the sidewall.
        var tread = MathF.Sqrt(MathF.Max((wheel.Radius * wheel.Radius) - (w.WallRise * w.WallRise), 0f)); // Past a lip lower than the hub, the tread is narrower.
        var reach = (tread * MathF.Sqrt(MathF.Max(1f - (along * along), 0f))) + (0.5f * wheel.Width * along);
        var squash = reach - Vector3.Dot(hub - w.WallPoint, wall);
        w.WallSquash = Math.Clamp(squash, 0f, l.RimDeflection);
        if (squash <= 0f)
        {
            return;
        }

        var rate = _tires[i].Rate;
        var push = IsTracked ? BeltPush(wall) / Math.Max(walls, 1) : MathF.Max(-Vector3.Dot(_tireForce[i], wall), 0f);
        var target = Math.Clamp((squash - (push / rate)) * WallRecovery / dt, 0f, WallRecoverySpeed); // Speed away from the face.
        var closing = MathF.Max(target - Vector3.Dot(VelocityOver(body, w.WallPlatform, w.WallPoint), wall), 0f);
        var stop = (closing * MassAgainst(body, w.WallPlatform, w.WallPoint, wall) / (Math.Max(walls, 1) * dt)) + push;
        if (squash < l.RimDeflection)
        {
            stop = MathF.Min(stop, (rate * squash) + (_tires[i].Damping * closing));
        }
        else
        {
            _rigidStop += MathF.Max(stop - push - (rate * squash), 0f) * dt / Mass; // What the rubber does not take.
        }

        body.AddForce(wall * stop, PushedAt(w.WallPoint, rotation));
        PushPlatform(w.WallPlatform, wall * -stop, w.WallPoint);

        // The tread, turning, rubs its way up what stops it: at most its friction, at most what brings
        // both to the same speed. Felt by the hub at the next step.
        var rolling = MathF.Sqrt(MathF.Max(1f - (along * along), 0f)); // None through the sidewall.
        var spun = IsTracked ? _belts[i & 1] : w.AngularVelocity * wheel.Radius; // What the tread runs at...
        var compliance = IsTracked ? 1f / Definition.Tracks!.BeltMass : wheel.Radius * wheel.Radius / wheel.Inertia; // ...and how light it is.
        var slip = spun - Vector3.Dot(VelocityOver(body, w.WallPlatform, w.WallPoint), up);
        var match = MathF.Abs(slip) / (dt * (compliance + (1f / body.EffectiveMass(w.WallPoint, up))));
        w.Climb = MathF.Sign(slip) * MathF.Min(Definition.Tire.Friction * stop * rolling, match);
        if (IsTracked)
        {
            _belts[i & 1] -= w.Climb * dt * compliance;
            return;
        }

        w.AngularVelocity -= w.Climb * wheel.Radius * dt / wheel.Inertia;
    }
}

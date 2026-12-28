using System.Numerics;
using Slowtrip.Physics;

namespace Slowtrip.Vehicles.Simulation;

/// <summary>
/// Axles, differentials, springs and arms against the ground. They hang under the springs, so what
/// they rest on lifts them, not the body: the springs then push the body up, as over a wheel. What
/// stands in their way stops the vehicle through their links, rigid.
/// </summary>
public sealed partial class Vehicle
{
    private const float UnderbodyMargin = 0.03f; // m above a part from where it is swept down.
    private const float UnderbodyRecovery = 0.3f; // m/s at which a part found too deep climbs out, on top of its closing speed.
    private const float MaxStepUp = 0.5f; // Of a part's radius: ground higher than that above what it can have climbed is beside it.
    private const float ObstacleMargin = 0.005f; // m looked ahead of a part, beyond what it covers in a step.
    private const float ObstacleClearance = 0.01f; // m a part is raised to look ahead: clear of what it rests on.
    private const float UnderbodyFriction = 0.4f; // Steel on rock or earth.

    /// <summary>What one underbody part meets, this step.</summary>
    private struct UnderbodyContact
    {
        public Vector3 Point;
        public Vector3 Normal;
        public float Load; // Along the suspension, N. 0: it rests on nothing.
        public Vector3 WallPoint;
        public Vector3 WallNormal; // Horizontal; zero when nothing stands in the way.
        public Platform? Platform; // What each is part of; null for the static world.
        public Platform? WallPlatform;
        public Vector3 Push; // What it last gave its platform.
        public float WallGap; // m left before it; negative: how deep the part already is in it.
    }

    /// <summary>
    /// Sweeps the parts of an axle down to where its wheels put them, <paramref name="left"/> and
    /// <paramref name="right"/> of compression, and raises these to what holds the axle higher.
    /// </summary>
    /// <returns>Whether something does.</returns>
    private bool LiftAxle(PhysicsWorld world, int axle, Vector3 position, Quaternion rotation, Vector3 up, ref float left, ref float right, float dt)
    {
        var lifted = false;
        var previousLeft = _wheels[axle * 2].PreviousCompression;
        var previousRight = _wheels[(axle * 2) + 1].PreviousCompression;
        for (var i = 0; i < _underbody.Length; i++)
        {
            ref readonly var part = ref _underbody[i];
            if (part.Axle != axle)
            {
                continue;
            }

            ref var contact = ref _underbodyContacts[i];
            contact = default;
            var rise = part.Rise(left, right);
            var previous = part.Rise(previousLeft, previousRight);
            var sweep = MathF.Max(previous - rise, 0f) + UnderbodyMargin;
            var origin = position + Vector3.Transform(part.Center + new Vector3(0f, rise + sweep, 0f), rotation);
            world.CastWheel(Scope, _underbodyShapes[i], origin, rotation, -up * sweep, up, MinContactUp, part.Radius, out var hits);
            if (hits.Support is not { } support)
            {
                continue;
            }

            // No faster than it closes on the ground: a part that ran into the side of a rock is not put on top of it.
            var normalUp = Vector3.Dot(support.Normal, up);
            var closing = MathF.Max(-Vector3.Dot(VelocityOver(BodyOf(axle), support.Platform, support.Point), support.Normal), 0f) / normalUp;
            var height = rise + (sweep * (1f - support.Fraction)) + (support.Penetration / normalUp);
            var reachable = MathF.Max(previous, rise) + ((closing + UnderbodyRecovery) * dt);
            if (height <= rise || height > reachable + (MaxStepUp * part.Radius))
            {
                continue; // Clear of it, or beside it: FindObstacle stops the part.
            }

            height = MathF.Min(height, reachable);

            // The least the two wheels can move for the part to get there.
            var share = (height - rise) / ((part.Left * part.Left) + (part.Right * part.Right));
            left += part.Left * share;
            right += part.Right * share;
            contact.Point = support.Point;
            contact.Normal = support.Normal;
            contact.Platform = support.Platform;
            contact.Load = height - rise; // Shared out by ShareUnderbodyLoad.
            lifted = true;
        }

        for (var i = 0; i < _underbody.Length; i++)
        {
            if (_underbody[i].Axle == axle)
            {
                FindObstacle(world, i, position, rotation, up, left, right, dt);
            }
        }

        return lifted;
    }

    /// <summary>What part <paramref name="i"/> runs into during this step: swept the way it moves, so no speed takes it through.</summary>
    private void FindObstacle(PhysicsWorld world, int i, Vector3 position, Quaternion rotation, Vector3 up, float left, float right, float dt)
    {
        ref readonly var part = ref _underbody[i];
        var center = position + Vector3.Transform(part.Center + new Vector3(0f, part.Rise(left, right) + ObstacleClearance, 0f), rotation);
        var velocity = BodyOf(part.Axle).PointVelocity(center);
        velocity -= up * Vector3.Dot(velocity, up);
        var speed = velocity.Length();
        if (speed < 1e-3f)
        {
            return;
        }

        var sweep = velocity * (dt + (ObstacleMargin / speed));
        world.CastWheel(Scope, _underbodyShapes[i], center, rotation, sweep, up, MinContactUp, part.Radius, out var hits);
        if (hits.Wall is { } wall && Vector3.Dot(wall.FaceNormal, up) < MinContactUp) // Not the slope the part slides up.
        {
            ref var contact = ref _underbodyContacts[i];
            contact.WallNormal = Vector3.Normalize(wall.Normal - (up * Vector3.Dot(wall.Normal, up)));
            contact.WallPoint = wall.Point;
            contact.WallPlatform = wall.Platform;
            contact.WallGap = (MathF.Max(-Vector3.Dot(sweep, contact.WallNormal), 0f) * wall.Fraction) - wall.Penetration;
        }
    }

    /// <summary>
    /// The springs of a lifted axle push on what lifts it: its tires only keep what they are still
    /// squashed by. The parts take the rest, <see cref="WheelState.Relief"/>, as much as each had to be raised.
    /// </summary>
    private void ShareUnderbodyLoad(int axle, float left, float right, float total, float dt)
    {
        var relief = KeepTireLoad(axle * 2, left, dt) + KeepTireLoad((axle * 2) + 1, right, dt);
        var carried = MathF.Max(relief, total - _wheels[axle * 2].Load - _wheels[(axle * 2) + 1].Load);
        var raised = 0f;
        for (var i = 0; i < _underbody.Length; i++)
        {
            raised += _underbody[i].Axle == axle ? _underbodyContacts[i].Load : 0f;
        }

        for (var i = 0; i < _underbody.Length; i++)
        {
            if (_underbody[i].Axle == axle)
            {
                _underbodyContacts[i].Load *= carried / raised;
            }
        }
    }

    private float KeepTireLoad(int i, float compression, float dt)
    {
        ref var w = ref _wheels[i];
        var kept = w.InContact ? MathF.Min(w.Load, _tires[i].Force(compression, dt)) : 0f;
        w.Relief = w.Load - kept;
        w.Load = kept;
        w.InContact &= kept > 0f;
        w.HubCompression = compression;
        if (w.InContact)
        {
            w.TireDeflection = MathF.Min(_tires[i].Squash(compression), _layout[i].RimDeflection);
        }

        return w.Relief;
    }

    /// <summary>
    /// Sideways forces of the ground on the parts: friction under their load, and a stop against what
    /// stands in their way. Both only take speed away, so nothing is thrown back.
    /// </summary>
    private void ApplyUnderbody(float dt)
    {
        var touching = 0;
        foreach (ref readonly var c in _underbodyContacts.AsSpan())
        {
            touching += (c.Load > 0f ? 1 : 0) + (c.WallNormal != Vector3.Zero ? 1 : 0);
        }

        if (touching == 0)
        {
            return;
        }

        for (var i = 0; i < _underbodyContacts.Length; i++)
        {
            ref var c = ref _underbodyContacts[i];
            var body = BodyOf(_underbody[i].Axle);
            if (c.WallNormal != Vector3.Zero)
            {
                var target = c.WallGap > 0f ? -c.WallGap / dt : MathF.Min(-c.WallGap * WallRecovery / dt, WallRecoverySpeed);
                var closing = target - Vector3.Dot(VelocityOver(body, c.WallPlatform, c.WallPoint), c.WallNormal);
                if (closing > 0f)
                {
                    var impulse = closing * MassAgainst(body, c.WallPlatform, c.WallPoint, c.WallNormal) / touching;
                    body.AddForce(c.WallNormal * (impulse / dt), c.WallPoint);
                    PushPlatform(c.WallPlatform, c.WallNormal * (-impulse / dt), c.WallPoint);
                    _rigidStop += impulse / Mass;
                }
            }

            if (c.Load <= 0f)
            {
                continue;
            }

            var up = Vector3.Transform(Vector3.UnitY, body.Rotation);
            var normalUp = MathF.Max(Vector3.Dot(c.Normal, up), MinContactUp);
            var side = c.Normal - (up * normalUp);
            var lean = side.Length();
            var velocity = VelocityOver(body, c.Platform, c.Point);
            c.Push = up * -c.Load;
            if (lean > 0.05f)
            {
                side /= lean;
                Stop(side, -Vector3.Dot(velocity, side), c.Load * lean / normalUp, body, ref c);
            }

            var slide = velocity - (c.Normal * Vector3.Dot(velocity, c.Normal));
            var speed = slide.Length();
            if (speed > 1e-4f)
            {
                Stop(slide / -speed, speed, UnderbodyFriction * c.Load / normalUp, body, ref c);
            }

            PushPlatform(c.Platform, c.Push, c.Point);
        }

        void Stop(Vector3 direction, float speed, float limit, PhysicsBody body, ref UnderbodyContact on)
        {
            if (speed > 0f)
            {
                var share = on.Platform != null ? 0.5f : 1f; // The floor pushes back: see PrepareTire.
                var force = direction * MathF.Min(limit, share * speed * MassAgainst(body, on.Platform, on.Point, direction) / (touching * dt));
                body.AddForce(force, on.Point);
                on.Push -= force;
            }
        }
    }

    /// <summary>One box per underbody part at ride height, in vehicle space.</summary>
    private ColliderBox[] UnderbodyBoxes()
    {
        var boxes = new ColliderBox[_underbody.Length];
        for (var i = 0; i < boxes.Length; i++)
        {
            ref readonly var p = ref _underbody[i];
            var ride = _layout[p.Axle * 2].StaticCompression;
            boxes[i] = new ColliderBox(p.Center + new Vector3(0f, p.Rise(ride, ride), 0f), new Vector3(p.HalfWidth, p.Radius, p.Radius));
        }

        return boxes;
    }
}

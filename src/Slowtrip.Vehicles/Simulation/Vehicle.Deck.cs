using System.Numerics;
using Slowtrip.Physics;
using Slowtrip.Vehicles.Definitions;

namespace Slowtrip.Vehicles.Simulation;

/// <summary>A trailer that carries vehicles: its floor, on which wheels ride, its ramps, and the stands that hold its tail while they are down.</summary>
public sealed partial class Vehicle
{
    private const float RampSlideStart = 0.8f; // s to slide out of its slot, whatever its length...
    private const float RampSlideTime = 0.55f; // ...and s more for each metre.
    private const float RampHookTime = 0.6f; // s to hook its near end on the floor.
    private const float RampSlotPlay = 0.06f; // m between it and the lip of its slot: how far it may tip while it slides.
    private const float RampTurn = 0.7f; // rad/s, lifted or let down...
    private const float RampPush = 0.7f; // ...rad/s² at both ends.
    private const float NeckRampTurn = 1.1f; // The same for the short ones up to the neck.
    private const float RampSink = 0.02f; // m between the floor's underside and a ramp under it.
    private const float RampTireGap = 0.03f; // m left to a tire that does.
    private const float RampClearance = 0.12f; // m left to a load that sticks out over the rear: its hooks and lamps.
    private const float RampLean = 0.01f; // rad of a new limit that is worth moving for.
    private const float RampProbeAbove = 0.5f; // m over the floor from which the ground is looked for.
    private const float RampLowest = -40f * (MathF.PI / 180f); // It hangs there over a drop.
    private const float RampHighest = 25f * (MathF.PI / 180f); // On ground that rises behind.
    private const float RampTouch = 0.02f; // rad off the ground at which it still leans on it.
    private const int RampProbes = 5; // Along each.
    private const float StandInset = 0.2f; // m from the corners of the floor.
    private const float StandSag = 0.015f; // m under half of the heaviest load.
    private const float StandDamping = 0.6f; // Of critical.
    private const float StandMoveSpeed = 0.5f; // m/s along its way from which the trailer drives off with its ramps down...
    private const float StandMoveTime = 0.3f; // ...for that long, s: a jolt is not enough. They go up.
    private const float StandJackSpeed = 0.12f; // m/s they raise a sunken tail at, up to its ride height.

    private readonly DeckDefinition? _deck;
    private readonly Platform[] _platforms = []; // The floor, the left and right ramps, then those to the neck if any. Empty without a deck.
    private readonly ColliderBox[] _fixedFloors = [];
    private readonly RampMotion[] _ramps = new RampMotion[2]; // Left, right.
    private readonly RampMotion[] _previousRamps = new RampMotion[2];
    private bool _loadChanged;
    private bool _rampsLean; // Folded ramps follow a new limit: not the time to sleep.
    private readonly float[] _rampLimits = [RampMotion.Upright, RampMotion.Upright]; // Left, right: how far up a load lets them fold.
    private readonly float[] _stands = new float[2]; // Left, right: height of their feet in vehicle space.
    private bool _platformsPlaced;
    private float _driving; // s it has been driving off with its stands down.
    private float _neckAngle; // Of the ramps to the neck, about its rear edge, radians above level to the rear.
    private float _previousNeckAngle;
    private float _neckRate;
    private float _hingeSpeed; // Of the rear end of the floor, along its normal, at the last step.
    private float _pitchRate;
    private Vector3 _lastVelocity; // At the last step.
    private Vector3 _lastSpin;
    internal float QuietFor { get; set; } // s: see VehicleFleet.RestTogether.

    private bool _turnedBack; // It went the other way then.

    /// <summary>It carries vehicles on its floor.</summary>
    public bool HasDeck => _deck != null;

    public RampState Ramps { get; private set; }

    /// <summary>What wheels ride on, but for the ramps, in vehicle space.</summary>
    public ReadOnlySpan<ColliderBox> Floors => _fixedFloors;

    /// <summary>It has ramps between its floor and its neck, which fold.</summary>
    public bool HasNeckRamps => _platforms.Length > 3;

    /// <summary>They are folded on the neck, or on their way: the whole floor is free.</summary>
    public bool NeckRampsFolded { get; private set; }

    /// <summary>Boards people walk on that are not among its <see cref="Colliders"/>: see <see cref="Walkway"/>.</summary>
    public int WalkwayCount => _deck == null ? 0 : HasNeckRamps ? 4 : 2;

    /// <summary>One of them, in vehicle space: the ramps where they are, then those to the neck. <paramref name="alpha"/>: between the last two steps.</summary>
    public ColliderBox Walkway(int index, float alpha = 1f) => index < 2 ? RampBox(index, alpha) : NeckRampBox(index - 2, alpha);

    /// <summary>Height of the foot of a rear stand in vehicle space, m. <paramref name="side"/>: 0 left, 1 right.</summary>
    public float StandFoot(int side) => _stands[side];

    /// <summary>Where a rear stand hangs from, in vehicle space.</summary>
    public Vector3 StandTop(int side)
    {
        var c = Definition.Chassis;
        return new Vector3((side == 0 ? -1f : 1f) * ((c.Width * 0.5f) - StandInset), c.CollisionBottom, -c.BodyForward + (c.Length * 0.5f) - StandInset);
    }

    private float StandRaised => Definition.Chassis.CollisionBottom - 0.15f;

    /// <summary>A ramp in vehicle space, between the last two steps. <paramref name="side"/>: 0 left, 1 right.</summary>
    public ColliderBox RampBox(int side, float alpha = 1f)
    {
        ref readonly var a = ref _previousRamps[side];
        ref readonly var b = ref _ramps[side];
        return RampAt(side, float.Lerp(a.Slid, b.Slid, alpha), float.Lerp(a.Hooked, b.Hooked, alpha), float.Lerp(a.Angle, b.Angle, alpha));
    }

    /// <summary>One of the ramps, down, comes within <paramref name="range"/> metres of <paramref name="point"/>.</summary>
    public bool IsRampWithin(float range, Vector3 point)
    {
        if (_deck == null || Ramps == RampState.Stowed)
        {
            return false;
        }

        var local = Vector3.Transform(point - Body.Position, Quaternion.Conjugate(Body.Rotation));
        for (var side = 0; side < 2; side++)
        {
            var box = RampBox(side);
            var inBox = Vector3.Transform(local - box.Center, Quaternion.Conjugate(box.Rotation));
            if (Vector3.DistanceSquared(inBox, Vector3.Clamp(inBox, -box.HalfExtents, box.HalfExtents)) <= range * range)
            {
                return true;
            }
        }

        return false;
    }

    private ColliderBox RampAt(int side, float slid, float hooked, float angle)
    {
        var ramps = _deck!.Ramps;
        return DeckDefinition.Board(RampEnd(side, slid, hooked), angle, ramps.Length, ramps.Width, ramps.Thickness);
    }

    /// <summary>Where the near end of a ramp is: on its hinge, or on its way there from its slot under the floor.</summary>
    private Vector3 RampEnd(int side, float slid, float hooked)
    {
        var end = Hinge(side);
        if (_deck!.Ramps.Stow == RampStow.Under)
        {
            var c = Definition.Chassis;
            var sunk = c.BeltHeight - c.CollisionBottom - _deck.Ramps.Thickness - RampSink;
            end += new Vector3(0f, -sunk * (1f - hooked), -_deck.Ramps.Length * (1f - slid));
        }

        return end;
    }

    /// <summary>Their far end lies on the floor, all its thickness over it.</summary>
    private float NeckRampDown => -MathF.Asin((Definition.Chassis.Neck!.Top - Definition.Chassis.BeltHeight - _deck!.Ramps.Thickness) / NeckRampReach);

    private float NeckRampReach => MathF.Sqrt((_deck!.NeckRampLength * _deck.NeckRampLength) + MathF.Pow(Definition.Chassis.Neck!.Top - Definition.Chassis.BeltHeight, 2f));

    private Vector3 NeckHinge => new(0f, Definition.Chassis.Neck!.Top, -Definition.Chassis.Neck.RearForward(Definition.Chassis));

    /// <summary>One of the ramps to the neck, from their hinge, level to the rear.</summary>
    private ColliderBox NeckBoard(float side) =>
        DeckDefinition.Board(new Vector3(side * _deck!.Ramps.Offset, 0f, 0f), 0f, NeckRampReach, _deck.Ramps.Width, _deck.Ramps.Thickness);

    private ColliderBox NeckRampBox(int side, float alpha) =>
        DeckDefinition.Board(NeckHinge with { X = (side == 0 ? -1f : 1f) * _deck!.Ramps.Offset }, float.Lerp(_previousNeckAngle, _neckAngle, alpha), NeckRampReach, _deck.Ramps.Width, _deck.Ramps.Thickness);

    /// <summary>A vehicle stands where the ramps to the neck lie, where they fold, or in the arc between.</summary>
    internal bool IsOverNeckRamps(Vehicle vehicle)
    {
        const float Margin = 0.05f;
        var hinge = NeckHinge;
        var reach = NeckRampReach + Margin;
        var (position, rotation) = vehicle.PoseOn(Body);
        foreach (var boxes in (ReadOnlySpan<ColliderBox[]>)[vehicle._colliders, vehicle._wheelColliders])
        {
            foreach (var box in boxes)
            {
                // The point of the box nearest to the hinge, wherever along it.
                var turned = rotation * box.Rotation;
                var center = position + Vector3.Transform(box.Center, rotation);
                var local = Vector3.Transform((hinge with { X = center.X }) - center, Quaternion.Conjugate(turned));
                var nearest = Vector3.Clamp(local, -box.HalfExtents, box.HalfExtents) - local;
                if (nearest.LengthSquared() < reach * reach)
                {
                    return true;
                }
            }
        }

        return false;
    }

    /// <summary>
    /// Ramps folded up at the rear stop against a load that sticks out past the floor: looks how far each may turn. Asks for it as long as
    /// they fold, and while they lean, for a load that has gone.
    /// </summary>
    internal bool SeeksRampLimits => _deck is { Ramps.Stow: RampStow.Upright }
        && (Ramps == RampState.Stowing || (Ramps == RampState.Stowed && (_loadChanged || MathF.Min(MathF.Min(_ramps[0].Angle, _ramps[1].Angle), MathF.Min(_rampLimits[0], _rampLimits[1])) < RampMotion.Upright)));

    /// <summary>Something was strapped or let go: ramps that stand upright look at it once.</summary>
    internal void NoteLoadChange() => _loadChanged = _deck is { Ramps.Stow: RampStow.Upright } && Ramps == RampState.Stowed;

    internal void ClearRampLimits()
    {
        _rampLimits[0] = _rampLimits[1] = RampMotion.Upright;
        _loadChanged = false;
    }

    /// <summary>Takes one vehicle on board into account.</summary>
    internal void LimitRamps(Vehicle vehicle)
    {
        const int Samples = 6; // Along each edge of its boxes.
        var (position, rotation) = vehicle.PoseOn(Body);
        Span<Vector3> corners = stackalloc Vector3[8];
        LimitRampsByWheels(vehicle, position, rotation);
        foreach (var box in vehicle._colliders)
        {
            var (least, most) = (float.MaxValue, float.MinValue);
            for (var i = 0; i < 8; i++)
            {
                var corner = box.HalfExtents * new Vector3((i & 1) == 0 ? -1f : 1f, (i & 2) == 0 ? -1f : 1f, (i & 4) == 0 ? -1f : 1f);
                corners[i] = position + Vector3.Transform(box.Center + Vector3.Transform(corner, box.Rotation), rotation);
                (least, most) = (MathF.Min(least, corners[i].X), MathF.Max(most, corners[i].X));
            }

            for (var side = 0; side < 2; side++)
            {
                var hinge = Hinge(side);
                if (least > hinge.X + (_deck!.Ramps.Width * 0.5f) || most < hinge.X - (_deck.Ramps.Width * 0.5f))
                {
                    continue;
                }

                for (var i = 0; i < 8; i++)
                {
                    for (var bit = 1; bit < 8; bit <<= 1)
                    {
                        for (var k = 0; (i & bit) == 0 && k <= Samples; k++)
                        {
                            var point = Vector3.Lerp(corners[i], corners[i | bit], k / (float)Samples) - hinge;
                            point.Z += RampClearance;
                            if (point.Z > 0f && (point.Y * point.Y) + (point.Z * point.Z) < _deck.Ramps.Length * _deck.Ramps.Length)
                            {
                                _rampLimits[side] = MathF.Min(_rampLimits[side], MathF.Atan2(point.Y, point.Z));
                            }
                        }
                    }
                }
            }
        }
    }

    /// <summary>Tires are round: a ramp comes up until it touches one, well above the floor for a wheel that stands just before its end.</summary>
    private void LimitRampsByWheels(Vehicle vehicle, Vector3 position, Quaternion rotation)
    {
        var length = _deck!.Ramps.Length;
        for (var i = 0; i < vehicle._wheels.Length; i++)
        {
            var wheel = vehicle.Definition.Axles[i / 2].Wheel;
            var hub = position + Vector3.Transform(vehicle.WheelCenter(i, vehicle._wheels[i].Compression), rotation);
            for (var side = 0; side < 2; side++)
            {
                var at = hub - Hinge(side);
                at.Z += RampTireGap;
                var distance = MathF.Sqrt((at.Y * at.Y) + (at.Z * at.Z));
                if (MathF.Abs(at.X) > (_deck.Ramps.Width + wheel.Width) * 0.5f || distance > length + wheel.Radius)
                {
                    continue;
                }

                // The angle under which the hub is seen from the hinge, less half of what the tire covers: up to where the ramp is tangent to it, or its tip meets it.
                var tangent = MathF.Sqrt(MathF.Max((distance * distance) - (wheel.Radius * wheel.Radius), 0f));
                var covers = tangent <= length
                    ? MathF.Asin(MathF.Min(wheel.Radius / distance, 1f))
                    : MathF.Acos(((distance * distance) + (length * length) - (wheel.Radius * wheel.Radius)) / (2f * distance * length));
                _rampLimits[side] = MathF.Min(_rampLimits[side], MathF.Atan2(at.Y, at.Z) - covers);
            }
        }
    }

    /// <summary>Starts to fold the ramps to the neck on it, or to put them back.</summary>
    internal void MoveNeckRamps()
    {
        NeckRampsFolded = !NeckRampsFolded;
        _platforms[3].SetEnabled(false); // Until they are there.
        Body.Wake();
    }

    private bool StepNeckRamps(float dt)
    {
        _previousNeckAngle = _neckAngle;
        if (!HasNeckRamps || _platforms[3].Enabled)
        {
            return false;
        }

        var turning = new RampMotion { Angle = _neckAngle, Rate = _neckRate };
        var there = turning.TurnTo(NeckRampsFolded ? MathF.PI : NeckRampDown, NeckRampTurn, NeckRampTurn, dt);
        (_neckAngle, _neckRate) = (turning.Angle, turning.Rate);
        if (there)
        {
            _platforms[3].SetEnabled(true);
            _platformsPlaced = false;
        }

        return true;
    }

    /// <summary>Middle of the hinge of a ramp, in vehicle space.</summary>
    private Vector3 Hinge(int side)
    {
        var c = Definition.Chassis;
        return new Vector3((side == 0 ? -1f : 1f) * _deck!.Ramps.Offset, c.BeltHeight, -c.BodyForward + (c.Length * 0.5f));
    }

    private bool IsRamp(Platform? platform) => _deck != null && platform != null && (platform == _platforms[1] || platform == _platforms[2]);

    /// <summary>Starts to put the ramps down, or away. Whether they may move is up to the caller (<see cref="Towing.DeckLoader"/>).</summary>
    internal void MoveRamps(bool down)
    {
        Ramps = down ? RampState.Deploying : RampState.Stowing;
        EnableRamps();
        Body.Wake();
    }

    private void StowRamps()
    {
        if (_deck == null)
        {
            return;
        }

        Ramps = RampState.Stowed;
        var stowed = _deck.Ramps.Stow == RampStow.Upright ? new RampMotion { Angle = RampMotion.Upright, Out = 1f, Hook = 1f } : default;
        if (HasNeckRamps)
        {
            NeckRampsFolded = false;
            _neckAngle = _previousNeckAngle = NeckRampDown;
            _neckRate = 0f;
            _platforms[3].SetEnabled(true);
        }

        Array.Fill(_ramps, stowed);
        Array.Fill(_previousRamps, stowed);
        ClearRampLimits();
        Array.Fill(_stands, StandRaised);
        EnableRamps();
    }

    /// <summary>Wheels meet them once down. Folded up at the rear, they close the floor.</summary>
    private void EnableRamps()
    {
        var on = Ramps == RampState.Deployed || (Ramps == RampState.Stowed && _deck!.Ramps.Stow == RampStow.Upright);
        _platforms[1].SetEnabled(on);
        _platforms[2].SetEnabled(on);
        _platformsPlaced = false;
    }

    /// <summary>Brings the floor and the ramps where the trailer is. Before any vehicle of the step looks for its ground.</summary>
    internal void PlacePlatforms()
    {
        if (_deck == null || (!Body.IsActive && StrappedTo == null && _platformsPlaced))
        {
            return;
        }

        _platformsPlaced = !Body.IsActive;
        var position = Body.Position;
        var rotation = Body.Rotation;
        _platforms[0].Place(position, rotation);
        if (HasNeckRamps && _platforms[3].Enabled)
        {
            _platforms[3].Place(position + Vector3.Transform(NeckHinge, rotation), Quaternion.Normalize(rotation * Quaternion.CreateFromAxisAngle(Vector3.UnitX, -_neckAngle)));
        }

        for (var side = 0; side < 2; side++)
        {
            var platform = _platforms[1 + side];
            if (!platform.Enabled)
            {
                continue;
            }

            var box = RampBox(side);
            platform.Place(position + Vector3.Transform(box.Center, rotation), Quaternion.Normalize(rotation * box.Rotation));
            platform.Pivot = position + Vector3.Transform(Hinge(side), rotation);
            platform.Span = Ramps == RampState.Deployed && _ramps[side].Angle <= _ramps[side].Ground + RampTouch && _ramps[side].Ground > RampLowest
                ? Vector3.Transform(Vector3.UnitZ * _deck.Ramps.Length, rotation * box.Rotation)
                : Vector3.Zero;
        }
    }

    /// <summary>The ramps and the stands. Returns whether something still moves.</summary>
    private bool StepDeck(PhysicsWorld world, Vector3 position, Quaternion rotation, Vector3 up, float dt)
    {
        CalmShudder();
        var moving = StepRamps(world, position, rotation, up, dt);
        moving |= StepNeckRamps(dt);
        return StepStands(world, position, rotation, up, dt) || moving;
    }

    /// <summary>
    /// A floor and what stands on it answer each other a step late: with a stiff contact between them (an axle on its edge), the trailer may go
    /// back and forth at every step. No real motion turns back that fast: then, and only then, it keeps the mean of the last two.
    /// </summary>
    private void CalmShudder()
    {
        var velocity = Body.LinearVelocity;
        var spin = Body.AngularVelocity;
        var turned = Vector3.Dot(velocity, _lastVelocity) + Vector3.Dot(spin, _lastSpin) < 0f;
        if (turned && _turnedBack)
        {
            velocity = (velocity + _lastVelocity) * 0.5f;
            spin = (spin + _lastSpin) * 0.5f;
            Body.SetVelocity(velocity, spin);
            turned = false;
        }

        (_lastVelocity, _lastSpin, _turnedBack) = (velocity, spin, turned);
    }

    private bool StepRamps(PhysicsWorld world, Vector3 position, Quaternion rotation, Vector3 up, float dt)
    {
        _ramps.CopyTo(_previousRamps, 0);
        var rear = position + Vector3.Transform(Hinge(0) with { X = 0f }, rotation);
        var hingeSpeed = Vector3.Dot(Body.PointVelocity(rear), up);
        var pitchRate = -Vector3.Dot(Body.AngularVelocity, Vector3.Transform(Vector3.UnitX, rotation)); // As the angle of a ramp: its far end up.
        var jolt = (hingeSpeed - _hingeSpeed) / dt;
        var turn = (pitchRate - _pitchRate) / dt;
        (_hingeSpeed, _pitchRate) = (hingeSpeed, pitchRate);
        if (Ramps == RampState.Stowed && !SeeksRampLimits)
        {
            return false;
        }

        var upright = _deck!.Ramps.Stow == RampStow.Upright;
        var slide = RampSlideStart + (RampSlideTime * _deck.Ramps.Length);
        var moving = false;
        for (var side = 0; side < 2; side++)
        {
            ref var ramp = ref _ramps[side];
            var length = _deck.Ramps.Length;
            var ground = ramp.Out == 0f ? 0f : RampGround(world, side, ramp, position, rotation, up);
            switch (Ramps)
            {
                case RampState.Deploying when upright:
                    ramp.Ground = ground;
                    moving |= !ramp.TurnTo(ground, RampTurn, RampPush, dt);
                    break;
                case RampState.Deploying:
                    // Out of its slot, tipping over the lip as it goes, then its near end up on the floor, its tip on the ground.
                    var sliding = !RampMotion.MoveTo(ref ramp.Out, 1f, dt / slide);
                    var inside = length * (1f - ramp.Slid);
                    var lies = ramp.Tip(length, ground, sliding ? -MathF.Atan2(RampSlotPlay, MathF.Max(inside, 1e-3f)) : RampLowest, dt);
                    moving |= sliding || !lies || !RampMotion.MoveTo(ref ramp.Hook, 1f, dt / RampHookTime);
                    break;
                case RampState.Stowed:
                    if (MathF.Abs(_rampLimits[side] - ramp.Angle) > RampLean || ramp.Rate != 0f)
                    {
                        moving |= !ramp.TurnTo(MathF.Max(_rampLimits[side], ground), RampTurn, RampPush, dt); // The load has moved.
                    }

                    break;
                case RampState.Stowing when upright:
                    moving |= !ramp.TurnTo(MathF.Max(_rampLimits[side], ground), RampTurn, RampPush, dt);
                    ramp.Angle = MathF.Max(ramp.Angle, ground);
                    break;
                case RampState.Stowing:
                    ramp.Ground = ground;
                    if (ramp.Hook > 0f)
                    {
                        RampMotion.MoveTo(ref ramp.Hook, 0f, dt / RampHookTime);
                        ramp.Rate = 0f;
                        moving = true;
                    }
                    else if (ramp.Out < 1f || ramp.TurnTo(0f, RampTurn, RampPush, dt))
                    {
                        ramp.Angle = ramp.Rate = 0f;
                        moving |= !RampMotion.MoveTo(ref ramp.Out, 0f, dt / slide);
                    }
                    else
                    {
                        moving = true;
                    }

                    ramp.Angle = ramp.Out == 1f ? MathF.Max(ramp.Angle, ground) : ramp.Angle; // Its tip drags on rising ground.
                    break;
                default:
                    ramp.Swing(length, ground, jolt, turn, _platforms[1 + side].TakePressed(), dt);
                    moving |= ramp.Rate != 0f;
                    break;
            }
        }

        _platformsPlaced &= !moving;
        _rampsLean = Ramps == RampState.Stowed && moving;
        if (!moving && Ramps is (RampState.Deploying or RampState.Stowing))
        {
            Ramps = Ramps == RampState.Deploying ? RampState.Deployed : RampState.Stowed;
            EnableRamps();
        }

        return moving;
    }

    /// <summary>The angle at which a ramp lies on the ground, or on what stands highest under it.</summary>
    private float RampGround(PhysicsWorld world, int side, in RampMotion ramp, Vector3 position, Quaternion rotation, Vector3 up)
    {
        var ramps = _deck!.Ramps;
        var end = RampEnd(side, ramp.Slid, ramp.Hooked);
        var inside = ramps.Length * (1f - ramp.Slid); // Still under the floor: nothing to look for there.
        var reach = RampProbeAbove + (ramps.Length * -MathF.Sin(RampLowest));
        var cos = MathF.Cos(Math.Clamp(ramp.Angle, RampLowest, RampHighest));
        var highest = RampLowest;
        for (var i = 1; i <= RampProbes; i++)
        {
            var back = ramps.Length * cos * i / RampProbes;
            if (back <= inside)
            {
                continue;
            }

            var from = position + Vector3.Transform(end + new Vector3(0f, RampProbeAbove, back), rotation);
            var share = world.CastDistanceStatic(from, up * -reach);
            if (share >= 1f)
            {
                continue;
            }

            var height = RampProbeAbove - (share * reach) + ramps.Thickness; // Its lower face lies on it.
            highest = MathF.Max(highest, MathF.Atan2(height, back));
        }

        return MathF.Min(highest, RampHighest);
    }

    /// <summary>
    /// Under each rear corner while the ramps are down and the trailer stands: loading would tip it back, and lift what tows it.
    /// They push up only. Returns whether they are still moving.
    /// </summary>
    private bool StepStands(PhysicsWorld world, Vector3 position, Quaternion rotation, Vector3 up, float dt)
    {
        var raised = StandRaised;
        var drives = MathF.Abs(ForwardSpeed) > StandMoveSpeed || TowedBy is { Throttle: > 0f, HandbrakeEngaged: false };
        _driving = drives ? _driving + dt : 0f;
        var wanted = Ramps is RampState.Deploying or RampState.Deployed && _driving < StandMoveTime;
        if (!wanted && _stands[0] == raised && _stands[1] == raised)
        {
            return false;
        }

        var moving = false;
        var share = _deck!.MaxWeight * Gravity * 0.25f; // Half of the heaviest load, on two.
        for (var side = 0; side < 2; side++)
        {
            if (!wanted)
            {
                _stands[side] = Approach(_stands[side], raised, LegSpeed * dt);
                moving |= _stands[side] != raised;
                continue;
            }

            var hung = StandTop(side);
            var top = position + Vector3.Transform(hung, rotation);
            var reach = hung.Y + LegReach;
            var ground = hung.Y - (reach * world.CastDistanceStatic(top, up * -reach));
            if (_stands[side] > ground && (!_standing[side] || _stands[side] > 0f))
            {
                _stands[side] = MathF.Max(_stands[side] - (LegSpeed * dt), ground);
                _standing[side] = _stands[side] == ground;
                moving = true;
                continue;
            }

            _standing[side] = true; // As long as it is from now on, unless the tail had already sunk: it raises it.
            if (_stands[side] > 0f)
            {
                _stands[side] = MathF.Max(_stands[side] - (StandJackSpeed * dt), 0f);
                moving = true;
            }

            var compression = ground - _stands[side];
            if (compression <= 0f)
            {
                continue;
            }

            var foot = top - (up * (hung.Y - ground));
            var velocity = Body.PointVelocity(foot);
            var rate = -Vector3.Dot(velocity, up);
            var mass = Body.EffectiveMass(foot, up) * 0.5f;
            var stiffness = share / StandSag;
            var damping = 2f * StandDamping * MathF.Sqrt(stiffness * mass);

            // Implicit: stable however light the trailer is for its load.
            var force = MathF.Max(((stiffness * (compression + (rate * dt))) + (damping * rate)) / (1f + (dt * (damping + (stiffness * dt)) / mass)), 0f);
            var slide = velocity + (up * rate);
            var grip = MathF.Min(0.2f * mass / dt, LegFriction * force / MathF.Max(slide.Length(), 1e-4f));
            Body.AddForce((up * force) - (slide * grip), foot);
            moving |= MathF.Abs(rate) > SettleSpeed;
        }

        if (!wanted)
        {
            _standing[0] = _standing[1] = false;
        }

        return moving;
    }

    private readonly bool[] _standing = new bool[2]; // Their feet have met the ground.
}

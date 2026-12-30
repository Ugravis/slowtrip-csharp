using System.Numerics;
using Slowtrip.Physics;
using Slowtrip.Vehicles.Definitions;

namespace Slowtrip.Vehicles.Simulation;

/// <summary>
/// Balance of a two-wheeler, whatever drives it: a rider who holds the lean of a turn, the line and the bike under them, until a hit or a
/// slide is too much. It then falls, its rider with it, and lies there until someone stands it up.
/// </summary>
public sealed partial class Vehicle
{
    private const float QuickLeanRate = 11f; // The same of a motorcycle, which leans much further.
    private const float LeanRate = 8f; // rad/s: how lively the lean follows what the turn asks for, critically damped.
    private const float MostLeanPush = 70f; // rad/s² the rider can roll the bike with: a hard hit throws it down.
    private const float LineHold = 9f; // 1/s: how firmly the rider keeps the heading on the line steered...
    private const float MostLinePush = 60f; // ...at most this hard, rad/s².
    private const float PitchDamping = 6f; // 1/s, both wheels on the ground or not.
    private const float WeightShift = 0.3f; // m the rider moves back or forward against a wheel that lifts.
    private const float AirPitch = 14f; // 1/s²: in a jump, the rider points the bike where it goes...
    private const float SteepestLanding = 0.4f; // ...within this slope, sine.
    private const float PitchArm = 0.45f; // Drive and brake forces act this far up to the centre of mass: the rider braces against them.
    private const float MostWheelLoad = 4f; // Times its weight at rest: arms and legs take the rest of a blow.

    private const float FallenAngle = 0.9f; // rad of lean. From there it is down: the wheels no longer carry it.
    private const float NoseOver = -0.95f; // rad of pitch.
    private const float LoopOut = 1.2f;
    private const float ThrowingHit = 4.5f; // m/s lost at once, along the ground.
    private const float LongEnoughJump = 0.15f; // s in the air that make what follows a landing...
    private const float GoodLanding = 0.57f; // ...good if no further than 55° from upright, cosine...
    private const float LandingGrace = 0.7f; // ...and over after this, s.
    private const float LandingPush = 3f; // g the suspension stops a landing with, over most of its travel. What is left of the fall is taken off at once.
    private const float BounceShare = 0.4f; // Of the speed over that of a small one: the bike comes back up...
    private const float HighestBounce = 3.4f; // ...at most this fast, m/s: 60 cm.
    private const float BounceTime = 0.12f; // s to squeeze first.
    private const float SquatFrom = 3.2f; // m/s: from there, more than a hop, a landing bends the legs...
    private const float DeepestAt = 9f; // ...and all the way from here.
    private const float SquatRate = 1.8f; // 1/s: how fast they stretch again.
    private const float LowThrowingHit = 22f; // The same against something low, a rock, a log.
    private const float HeavyHit = 0.5f; // Of its mass: what is lighter does not stop it.
    private const float SaveTime = 0.25f; // s
    private const float FallTurning = 2.5f; // rad/s it keeps of its tumbling...
    private const float FallSliding = 0.6f; // ...and share of its speed.
    private const float FallDamping = 5f; // 1/s.
    private const float TipOver = 14f; // rad/s² that lay down one left standing on its wheels, or upside down.
    private const float LyingHeight = 0.42f; // m: centre of mass once the rider is off.
    private const float LyingWheel = 0.7f; // Half side of the box that stands for a round wheel, in radii.
    private const float StandUpLift = 0.12f; // m over where it lay.

    private const float LiftRate = 1.1f; // rad/s the rider lifts a wheel at, the other on the ground...
    private const float FlipRate = 3.2f; // ...and turns the bike at in a jump.
    private const float LiftResponse = 9f; // 1/s.
    private const float LiftArm = 0.75f; // m: at most as much as the whole weight on this arm.
    private const float LiftBuildUp = 6f; // 1/s: how fast the rider throws their weight.
    private const float LiftFrom = 1f; // m/s: not standing on a foot...
    private const float LiftFull = 2.5f; // ...and all of it from here.
    private const float LevelEnough = 0.94f; // Cosine: 20°.
    private const float HeldWeight = 0.5f; // Share of its weight.
    private const float Touch = 0.3f; // m/s taken in a step: the bike met something.

    private const float RoundTread = 0.03f; // m: half of what touches the ground of a wide round tire, however it leans.

    private static readonly Vector3 LyingInertiaBox = new(0.5f, 0.8f, 1.2f);

    private float _lost; // m/s taken by the current hit.
    private float _airborneFor; // s with nothing under it.
    private float _bounce; // m/s to come back up with, once the suspension is squeezed.
    private float _bounceIn; // s until then, at most.
    private float _squat; // How far the rider's legs bend to land, 0 to 1.
    private float _landing; // s left to a landing: whatever it shakes, the rider holds on.
    private float _overFor; // s, pitched or rolled too far.
    private Vector3 _ridingAt; // Velocity a step ago.
    private Vector3 _steadyVelocity; // Before the current hit, if any.
    private bool _fallen;
    private float _lift; // -1 the rear wheel, 1 the front one: the rider's weight, thrown forwards or back.

    /// <summary>Half the flat width of a tire's tread: all of it, but for the round ones of a two-wheeler, which roll from one side to the other.</summary>
    private float TreadHalfWidth(WheelDefinition wheel) => IsCycle ? MathF.Min(wheel.Width * 0.5f, RoundTread) : wheel.Width * 0.5f;

    /// <summary>It lies on the ground.</summary>
    public bool Fallen => _fallen;

    /// <summary>It threw its rider off since it was last taken: nobody is on it any more. Whoever drives it has to be put on foot.</summary>
    public bool RiderFell { get; private set; }

    /// <summary>Of the bike before the blow that threw its rider last, m/s.</summary>
    public Vector3 ThrownVelocity { get; private set; }

    /// <summary>
    /// Rolls the body to the lean the turn asks for, turns it along the line steered, and shifts the rider's weight against a wheel that lifts. Parked,
    /// the stand holds it on its side.
    /// </summary>
    private void Balance(Vector3 gravity, Vector3 forward, Vector3 right, Vector3 up, int contacts)
    {
        const float Rad = MathF.PI / 180f;
        var cycle = Definition.Cycle!;
        var spin = Body.AngularVelocity;
        var inverse = Body.InverseInertia;
        var rollInertia = 1f / Vector3.Dot(forward, Vector3.TransformNormal(forward, inverse));
        if (_fallen)
        {
            var turning = 1f / Vector3.Dot(right, Vector3.TransformNormal(right, inverse));
            Body.AddTorque(spin * (-FallDamping * MathF.Min(rollInertia, turning)));
            if (MathF.Abs(up.Y) > MathF.Cos(FallenAngle))
            {
                Body.AddTorque(forward * (rollInertia * MathF.CopySign(TipOver, -right.Y * up.Y)));
            }

            return;
        }

        // The lean that balances the turn, less what the rider does by hanging off.
        var g = gravity.Length();
        var lean = MathF.Asin(Math.Clamp(-right.Y, -1f, 1f)); // Whatever the pitch: a jump may go all the way round.
        var turn = MathF.Tan(_wheels[0].Steer) / Definition.Wheelbase;
        var asked = contacts > 0 ? MathF.Atan(ForwardSpeed * MathF.Abs(ForwardSpeed) * turn / g) : 0f;
        var share = cycle.MaxLean * Rad / MathF.Atan(cycle.Cornering);
        var most = cycle.MaxLean * Rad;
        asked = _drift > 0f ? float.Lerp(asked, _steer * MathF.Atan(cycle.Cornering), _drift) : asked; // The front wheel points the other way.
        asked = float.Lerp(Math.Clamp(asked * share, -most, most), -cycle.RestLean * Rad, LeaningOnFoot);
        var rate = IsMotorcycle ? QuickLeanRate : LeanRate;
        var off = contacts == 0 && up.Y < 0f ? 0f : asked - lean; // Upside down in a flip, the same roll leans it the other way: only steadied.
        var push = (rate * rate * off) - (2f * rate * Vector3.Dot(spin, forward));
        Body.AddTorque(forward * (rollInertia * Math.Clamp(push, -MostLeanPush, MostLeanPush)));

        var yawInertia = 1f / Vector3.Dot(up, Vector3.TransformNormal(up, inverse));
        var line = contacts > 0 ? -ForwardSpeed * turn : 0f; // To the left.
        var hold = Math.Clamp(LineHold * (line - Vector3.Dot(spin, up)), -MostLinePush, MostLinePush);
        Body.AddTorque(up * (yawInertia * hold * (1f - (IsMotorcycle ? SlideHeld : _drift))));

        // Positive about the right axis: nose up.
        var pitchInertia = 1f / Vector3.Dot(right, Vector3.TransformNormal(right, inverse));
        var front = _wheels[0].InContact;
        var rear = _wheels[2].InContact;
        if (_lift != 0f && !Frozen)
        {
            // The rider throws their weight: as long as they insist, past the point where it holds by itself, and over.
            var airborne = !front && !rear;
            var wanted = _lift * (airborne ? FlipRate : LiftRate) - Vector3.Dot(spin, right);
            var swung = airborne ? pitchInertia : pitchInertia + (Mass * CenterOfMass.Y * CenterOfMass.Y); // About the wheel on the ground.
            var against = airborne ? 0f : _lift * WeightShift * Mass * g;
            var arm = LiftArm * Mass * g * MathF.Abs(_lift);
            Body.AddTorque(right * Math.Clamp((swung * LiftResponse * wanted) + against, -arm, arm));
            SteadyLean(lean, right, up, g);
            return;
        }

        var pitch = -PitchDamping * pitchInertia * Vector3.Dot(spin, right);
        var nose = -Vector3.Transform(Vector3.UnitZ, Body.Rotation).Y; // Up, sine.
        if (front != rear && !Frozen && front == nose < 0f)
        {
            pitch += (front ? 1f : -1f) * WeightShift * (1f + MathF.Abs(nose)) * Mass * g;
        }
        else if (!front && !rear && !Frozen)
        {
            var velocity = Body.LinearVelocity;
            var travel = Math.Clamp(velocity.Y / MathF.Max(velocity.Length(), 3f), -SteepestLanding, SteepestLanding);
            pitch += AirPitch * pitchInertia * (travel - nose); // Lands on both wheels.
        }

        Body.AddTorque(right * pitch);
        SteadyLean(lean, right, up, g);
    }

    /// <summary>It lies on a side, or upside down.</summary>
    private static bool IsDown(Quaternion rotation) =>
        MathF.Abs(Vector3.Transform(Vector3.UnitX, rotation).Y) > MathF.Sin(FallenAngle) || Vector3.Transform(Vector3.UnitY, rotation).Y < 0f;

    /// <summary>Where the rider's weight goes: the driver's keys, once under way.</summary>
    private void UpdateLift(float dt)
    {
        var way = Math.Clamp((MathF.Abs(ForwardSpeed) - LiftFrom) / (LiftFull - LiftFrom), 0f, 1f);
        var airborne = !_wheels[0].InContact && !_wheels[2].InContact;
        _lift = Approach(_lift, Frozen || Dropping ? 0f : Controls.Lift * (airborne ? 1f : way), LiftBuildUp * dt);
    }

    /// <summary>Before the forces of a step: did the last one throw the bike down, or its rider off?</summary>
    private void WatchBalance(float dt)
    {
        if (_fallen)
        {
            return;
        }

        var rotation = Body.Rotation;
        var pitch = MathF.Asin(Math.Clamp(-Vector3.Transform(Vector3.UnitZ, rotation).Y, -1f, 1f));
        var velocity = Body.LinearVelocity;
        var rolling = _wheels[0].InContact || _wheels[2].InContact;
        var change = velocity - _ridingAt;
        foreach (var force in _tireForce)
        {
            change -= force * (dt / Mass); // Turning, braking or sliding, however hard, is no blow.
        }

        // Nor is coming down on the wheels, or meeting a ramp: what pushes mostly upwards is ground, only what stops the bike throws.
        change = change.Y > GoodLanding * change.Length() ? Vector3.Zero : change with { Y = 0f };
        _lost = _stepTime > 0f ? MathF.Max(_lost + change.Length() - (ImpactMeter.Fade * dt), 0f) : 0f;
        var before = _ridingAt;
        _steadyVelocity = _lost > 0f ? _steadyVelocity : _ridingAt;
        _ridingAt = velocity;

        // Every force of the last step is known: what else changed its velocity is the frame, or the rider, on something.
        // Lying on its side or its head, what holds its weight is enough: it may have come down gently.
        var touch = IsDown(rotation) ? MathF.Min(Touch, Gravity * dt * HeldWeight) : Touch;
        var struck = _stepTime > 0f && Vector3.Distance(velocity, _freeVelocity) > touch;
        if (!rolling && !struck)
        {
            _airborneFor += dt;
        }
        else
        {
            // About on its wheels is good enough, from any height.
            if (_airborneFor > LongEnoughJump && Vector3.Transform(Vector3.UnitY, rotation).Y > GoodLanding)
            {
                _landing = LandingGrace;
                var ground = _wheels[0].InContact ? _wheels[0].ContactNormal : _wheels[2].InContact ? _wheels[2].ContactNormal : Vector3.UnitY;
                TakeLanding(-Vector3.Dot(before, ground));
            }

            _airborneFor = 0f;
        }

        _landing = MathF.Max(_landing - dt, 0f);
        if (_landing > 0f)
        {
            _lost = _overFor = 0f;
            return;
        }

        var over = (IsDown(rotation) && !(IsMotorcycle && rolling)) || // Its wheels on the ground, a motorcycle is always picked up out of a turn.
            (!Frozen && (pitch < NoseOver || pitch > LoopOut));
        _overFor = over && (rolling || struck || Frozen) ? _overFor + dt : 0f;
        var lost = _overFor > (struck || Frozen ? 0f : SaveTime); // On its wheels, there is a moment to save it. In the air anything goes.
        var blow = !Frozen && _lost > ThrowingHit;
        if (blow && _lost < LowThrowingHit && !HitSomethingHigh())
        {
            blow = false;
            _lost = 0f;
        }

        if (lost || blow)
        {
            Fall();
        }
    }

    /// <summary>
    /// Rare: only a hit asks. What stopped the bike is as high as its rider, or is a vehicle: over a rock, a log or a kerb they hold on.
    /// </summary>
    private bool HitSomethingHigh()
    {
        const float Chest = 1f; // m over the wheels.
        const float Ahead = 1f; // m past the front wheel.
        if (_hitWorld is not { } world || world.TouchesMovable(Body, HeavyHit * Mass))
        {
            return true;
        }

        var way = _steadyVelocity with { Y = 0f };
        way = way.LengthSquared() > 1e-4f ? Vector3.Normalize(way) : Vector3.Transform(-Vector3.UnitZ, Body.Rotation);
        var from = Body.Position + new Vector3(0f, Chest, 0f);
        var front = Definition.Axles[0];
        return world.CastRayStatic(from, way * (front.Forward + front.Wheel.Radius + Ahead), out var hit) && hit.Normal.Y < GoodLanding;
    }

    /// <summary>From high enough, the legs bend, then the bike comes back up a little.</summary>
    /// <param name="speed">Into the ground, m/s.</param>
    private void TakeLanding(float speed)
    {
        var hard = MathF.Max(speed - SquatFrom, 0f);
        _squat = MathF.Max(_squat, MathF.Min(hard / (DeepestAt - SquatFrom), 1f));
        _bounce = MathF.Min(hard * BounceShare, HighestBounce);
        _bounceIn = BounceTime;
    }

    /// <summary>
    /// The legs of the rider, once a wheel meets ground faster than the suspension can take: what is too much goes, along the ground's normal only.
    /// The bike keeps its way along the ground, off a jump as at the foot of a ramp.
    /// </summary>
    private void AbsorbLanding(float dt)
    {
        const float Travel = 0.8f; // Share of it used.
        if (_fallen || Frozen)
        {
            _bounce = _squat = 0f;
            return;
        }

        _squat = MathF.Max(_squat - (SquatRate * dt), 0f);
        if (_bounce > 0f)
        {
            _bounceIn -= dt;
            if (_bounceIn <= 0f)
            {
                // Up from where the suspension is squeezed to: the softer, the lower.
                var squeezed = MathF.Max(((_wheels[0].Compression + _wheels[2].Compression) - (_layout[0].StaticCompression + _layout[2].StaticCompression)) * 0.5f, 0f);
                var back = MathF.Sqrt((_bounce * _bounce) + (2f * Gravity * squeezed));
                Body.AddForce(Vector3.UnitY * (Mass * MathF.Max(back - Body.LinearVelocity.Y, 0f) / dt));
                _bounce = 0f;
            }
        }

        for (var i = 0; i < _wheels.Length; i += 2)
        {
            ref readonly var w = ref _wheels[i];
            if (!w.InContact || w.OnEdge || w.ContactNormal.Y < GoodLanding)
            {
                continue;
            }

            var travel = MathF.Min(Definition.Axles[0].Suspension.Travel, Definition.Axles[1].Suspension.Travel) * Travel;
            var taken = MathF.Sqrt(2f * LandingPush * Gravity * travel);
            var closing = -Vector3.Dot(VelocityOver(w.Platform, w.ContactPoint), w.ContactNormal);
            var falling = MathF.Min(closing, -Vector3.Dot(Body.LinearVelocity, w.ContactNormal)); // Of the bike, not of a wheel swinging down.
            if (falling > taken)
            {
                Body.AddForce(w.ContactNormal * (Mass * (falling - taken) / dt));
                return;
            }
        }
    }

    /// <summary>
    /// Rare: allocates. The rider lets go: what is left is a light bike that lies down where it is, not a rider's weight tumbling about on two wheels.
    /// </summary>
    private void Fall()
    {
        var ridden = !Frozen;
        _fallen = true;
        _lost = 0f;
        var turning = Body.AngularVelocity;
        turning *= MathF.Min(FallTurning / MathF.Max(turning.Length(), 1e-3f), 1f);
        var sliding = Body.LinearVelocity * FallSliding;
        sliding.Y = MathF.Min(sliding.Y, 0f);
        Freeze();
        RiderFell = ridden;
        ThrownVelocity = _steadyVelocity;
        // The wheels, which are only cast on the ground, now lie on it.
        ColliderBox[] lying = [.. _colliders, .. Array.ConvertAll(_wheelColliders, w => w with { HalfExtents = w.HalfExtents * new Vector3(1f, LyingWheel, LyingWheel) })];
        PhysicsWorld.SetColliders(Body, lying, []);
        var center = Definition.Chassis.CenterOfMass with { Y = LyingHeight };
        Body.SetMass(Mass, center, PhysicsBody.BoxInertia(LyingInertiaBox, Mass, Vector3.Zero));
        Body.SetVelocity(sliding, turning);
    }

    /// <summary>
    /// Stands it up where it lies, facing the same way. Never turned up against the ground by force: its wheels would start from deep in it.
    /// </summary>
    private void StandUp()
    {
        var forward = Vector3.Transform(-Vector3.UnitZ, Body.Rotation);
        var yaw = MathF.Atan2(-forward.X, -forward.Z); // About +Y, 0 facing -Z.
        Teleport(Body.Position + new Vector3(0f, StandUpLift, 0f), Quaternion.CreateFromAxisAngle(Vector3.UnitY, yaw));
    }

    /// <summary>Put somewhere: whole again, its rider's weight back on it.</summary>
    private void ForgetFall()
    {
        RiderFell = false;
        _lost = _airborneFor = _landing = _bounce = _squat = _overFor = _lift = _hop = _hopFor = 0f;
        _hopPhase = HopPhase.None;
        if (_fallen)
        {
            _fallen = false;
            RefreshColliders();
            _loadsChanged = true;
            WeighCargo();
        }
    }

    /// <summary>
    /// The springs push along the leaning frame, so each bounce would also throw the bike sideways, and the two feed each other. What the lean gives
    /// sideways is made that of the weight at rest instead, within the grip there is.
    /// </summary>
    private void SteadyLean(float lean, Vector3 right, Vector3 up, float g)
    {
        var load = 0f;
        var grip = 0f;
        for (var i = 0; i < _wheels.Length; i++)
        {
            load += _wheels[i].Load;
            grip += _wheels[i].Load * Grip(i).Friction;
        }

        var level = (right * MathF.Cos(lean)) + (up * MathF.Sin(lean)); // Horizontal, to the right.
        var inwards = level;
        var way = Body.LinearVelocity with { Y = 0f };
        if (way.LengthSquared() > 0.25f)
        {
            way = Vector3.Normalize(way);
            inwards -= way * Vector3.Dot(level, way); // It only turns the bike: in a tight turn, the frame is aslant to its way, and would be pushed along it.
        }

        var wanted = Math.Clamp(Mass * g * MathF.Tan(Math.Clamp(lean, -FallenAngle, FallenAngle)), -grip, grip);
        Body.AddForce((inwards * wanted) - (level * (load * MathF.Sin(lean))));

        // Lengthwise, the ground pushes square to itself, however the bike is pitched: a wheelie is no slope.
        var ahead = Vector3.Cross(Vector3.UnitY, right);
        ahead = Vector3.Normalize(ahead + (Vector3.UnitY * 1e-6f));
        foreach (ref readonly var w in _wheels.AsSpan())
        {
            if (w.InContact && RollsOnGround(w) && w.Load > 0f)
            {
                var square = (w.ContactNormal * Vector3.Dot(up, w.ContactNormal)) - up;
                Body.AddForce(ahead * (w.Load * Vector3.Dot(square, ahead)), PushedAt(w.ContactPoint, Body.Rotation));
            }
        }
    }

    /// <summary>On the ground, not against a step or a rock. Pitched up in a wheelie, only the sweep of the tire finds it, as it does an edge: about level, it is none.</summary>
    private static bool RollsOnGround(in WheelState w) => !w.OnEdge || w.ContactNormal.Y > LevelEnough;

    /// <summary>Where an obstacle pushes a wheel. On a two-wheeler, in its plane: the rider's grip on the bar keeps it from being turned aside.</summary>
    private Vector3 PushedAt(Vector3 point, Quaternion rotation)
    {
        if (!IsCycle)
        {
            return point;
        }

        var right = Vector3.Transform(Vector3.UnitX, rotation);
        return point - (right * Vector3.Dot(point - Body.Position, right));
    }

    /// <summary>
    /// Where tire forces reach the body, m above the ground: side forces at the centre of mass, as the lean is all the rider's doing, drive
    /// and brake forces part of the way up.
    /// </summary>
    private static (float Roll, float Pitch) CycleForceHeights(ChassisDefinition chassis) =>
        (chassis.CenterOfMassHeight, chassis.CenterOfMassHeight * PitchArm);

    private enum HopPhase : byte
    {
        None,
        Crouching,
        Springing,
        Airborne,
        Landing,
    }

    private const float CrouchTime = 0.1f; // s
    private const float SpringTime = 0.12f;
    private const float HopLongest = 1.2f; // s in the air before it is no hop any more.
    private const float LandingTime = 0.3f; // Bent all along: the legs take in the landing and the rebound of the suspension.
    private const float HopRate = 13f; // 1/s: how fast the rider bends and stretches to spring...
    private const float ReachRate = 2.5f; // ...reaches for the ground on the way down...
    private const float AbsorbRate = 7f; // ...bends as the wheels land...
    private const float SettleRate = 1.8f; // ...and sits back down, never up past the saddle on the way: it would look like another hop.

    private HopPhase _hopPhase;
    private float _hopFor; // s, in this phase.
    private float _hop;
    private bool _hopHeld;

    /// <summary>Off the ground by the rider's own legs: they crouch, spring up, pull the bike up under them, and bend to land.</summary>
    public bool Hopping => _hopPhase != HopPhase.None;

    /// <summary>One press, one hop. The spring gives the bike the speed that takes it as high as <see cref="CycleDefinition.HopHeight"/>.</summary>
    private void UpdateHop(float dt)
    {
        var pressed = Controls.Jump && !_hopHeld;
        _hopHeld = Controls.Jump;
        var rolling = _wheels[0].InContact || _wheels[2].InContact;
        _hopFor += dt;
        var next = _hopPhase switch
        {
            HopPhase.None when pressed && _wheels[0].InContact && _wheels[2].InContact && !Frozen && !Dropping => HopPhase.Crouching,
            HopPhase.Crouching when _hopFor > CrouchTime => HopPhase.Springing,
            HopPhase.Springing when _hopFor > SpringTime => HopPhase.Airborne,
            HopPhase.Airborne when rolling && _hopFor > 0.05f => HopPhase.Landing,
            HopPhase.Airborne when _hopFor > HopLongest => HopPhase.None,
            HopPhase.Landing when _hopFor > LandingTime => HopPhase.None,
            _ => _hopPhase,
        };
        if (next != _hopPhase)
        {
            (_hopPhase, _hopFor) = (next, 0f);
        }

        if (_hopPhase == HopPhase.Springing)
        {
            // The bike rises during the spring too: speed for what is left of the height. Off the ground already, it is the rider's weight that pulls it up.
            const float Drop = Gravity * SpringTime * 0.5f;
            var wanted = MathF.Sqrt((Drop * Drop) + (2f * Gravity * Definition.Cycle!.HopHeight)) - Drop;
            var left = MathF.Max(SpringTime - _hopFor, dt);
            var up = Vector3.Transform(Vector3.UnitY, Body.Rotation);
            Body.AddForce(up * (Mass * Math.Clamp(((wanted - Body.LinearVelocity.Y) / left) + (rolling ? 0f : Gravity), 0f, 4f * Gravity)));
        }

        var (bend, rate) = _hopPhase switch
        {
            HopPhase.Crouching => (-1f, HopRate),
            HopPhase.Springing => (1f, HopRate),
            HopPhase.Airborne when Body.LinearVelocity.Y > 0f => (-0.7f, HopRate),
            HopPhase.Airborne => (-0.15f, ReachRate),
            HopPhase.Landing => (-0.8f, AbsorbRate),
            _ => (0f, SettleRate),
        };
        _hop = Approach(_hop, bend, rate * dt);
    }
}

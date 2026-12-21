using System.Numerics;
using Slowtrip.Physics;
using Slowtrip.Vehicles.Definitions;

namespace Slowtrip.Vehicles.Simulation;

public sealed partial class Vehicle
{
    private const float SteerRate = 1.2f; // Steering fraction per second towards lock.
    private const float SteerReturnRate = 2f; // Towards centre.
    private const float SteerSpeedFade = 8f; // m/s at which the lock halves.
    private const float ThrottleRise = 2f;
    private const float ThrottleFall = 5f;
    private const float BrakeRate = 5f;
    private const float ReverseSwitchSpeed = 0.8f; // Below it, pulling the axis back selects the other direction.
    private const float AirDensity = 1.2f;
    private const float HoldSpeed = 3f; // m/s. Off the pedals below it, the brakes ease the vehicle to a stop and hold it.
    private const float HoldBrake = 0.35f; // Brake fraction once stopped.

    private float _steer; // Rate-limited steering fraction, -1..1.

    /// <summary>
    /// Applies suspension, tire and drag forces for the coming physics step of <paramref name="dt"/>
    /// seconds. A sleeping vehicle with nothing to do is skipped (zero cost).
    /// </summary>
    public void Step(PhysicsWorld world, float dt)
    {
        if (!Body.IsActive)
        {
            if (!WantsToMove())
            {
                StopWheelProxy(dt);
                return;
            }

            Body.Wake();
        }

        var position = Body.Position;
        var rotation = Body.Rotation;
        var up = Vector3.Transform(Vector3.UnitY, rotation);
        var forward = Vector3.Transform(-Vector3.UnitZ, rotation);
        var right = Vector3.Transform(Vector3.UnitX, rotation);
        var velocity = Body.LinearVelocity;
        ForwardSpeed = Vector3.Dot(velocity, forward);

        UpdateDriver(dt);
        UpdateSteering(dt);
        ProbeGround(world, position, rotation, up);
        var contacts = 0;
        for (var a = 0; a < Definition.Axles.Length; a++)
        {
            contacts += SolveAxle(a, position, rotation, up, dt);
            _axleSideForce[a] = 0f; // Re-accumulated by the tires below, used by the next step.
        }

        // Powertrain: open differentials, even split between driven axles.
        var meanOmega = 0f;
        for (var i = 0; i < _wheels.Length; i++)
        {
            meanOmega += Definition.Axles[_layout[i].Axle].Driven ? _wheels[i].AngularVelocity : 0f;
        }

        meanOmega /= Math.Max(_drivenWheels, 1);
        var torque = Powertrain.Step(ref _powertrain, Definition.Powertrain, Throttle, meanOmega, dt, out var reflected);
        var wheelTorque = _drivenWheels > 0 ? torque / _drivenWheels : 0f;
        var wheelReflected = _drivenWheels > 0 ? reflected / _drivenWheels : 0f;

        for (var i = 0; i < _wheels.Length; i++)
        {
            SolveTire(i, rotation, forward, right, dt, contacts, wheelTorque, wheelReflected);
        }

        var speed = velocity.Length();
        if (speed > 0.1f)
        {
            Body.AddForce(-0.5f * AirDensity * Definition.Chassis.DragArea * speed * velocity);
        }

        // Wheel stand-ins go where the body is heading, over this step: they push the cones.
        _wheelProxy.MoveKinematic(position + (velocity * dt), Quaternion.Normalize(rotation), dt);
        _wheelProxyMoving = true;
    }

    /// <summary>Brings the wheel stand-ins to rest where the body is, once: a kinematic body keeps its last velocity.</summary>
    private void StopWheelProxy(float dt)
    {
        if (_wheelProxyMoving)
        {
            _wheelProxy.MoveKinematic(Body.Position, Body.Rotation, dt);
            _wheelProxyMoving = false;
        }
    }

    private bool WantsToMove() =>
        Controls.Drive != 0f || Controls.Steer != 0f || _steer != 0f || (EngineRunning && !HandbrakeEngaged);

    /// <summary>Automatic gearbox driving: one axis is throttle or brake depending on gear and motion.</summary>
    private void UpdateDriver(float dt)
    {
        var drive = Controls.Drive;
        float throttle = 0f, brake = 0f;
        if (!EngineRunning || HandbrakeEngaged)
        {
            // Parked: the gearbox holds (no drive torque), either pedal axis only brakes.
            brake = MathF.Abs(drive);
        }
        else if (drive == 0f)
        {
            // Off the pedals: coast, then come to rest and stay there (no creep, no rolling away).
            brake = HoldBrake * Math.Clamp(1f - (MathF.Abs(ForwardSpeed) / HoldSpeed), 0f, 1f);
        }
        else if (_powertrain.Gear >= PowertrainState.Neutral)
        {
            if (drive > 0f)
            {
                _powertrain.Gear = Math.Max(_powertrain.Gear, 1);
                throttle = drive;
            }
            else if (drive < 0f && ForwardSpeed > ReverseSwitchSpeed)
            {
                brake = -drive;
            }
            else if (drive < 0f)
            {
                _powertrain.Gear = PowertrainState.Reverse;
                throttle = -drive;
            }
        }
        else if (drive < 0f)
        {
            throttle = -drive;
        }
        else if (drive > 0f && ForwardSpeed < -ReverseSwitchSpeed)
        {
            brake = drive;
        }
        else if (drive > 0f)
        {
            _powertrain.Gear = 1;
            throttle = drive;
        }

        Throttle = Approach(Throttle, throttle, (throttle > Throttle ? ThrottleRise : ThrottleFall) * dt);
        Brake = Approach(Brake, brake, BrakeRate * dt);
    }

    private void UpdateSteering(float dt)
    {
        var target = Math.Clamp(Controls.Steer, -1f, 1f);
        var rate = MathF.Abs(target) > MathF.Abs(_steer) && MathF.Sign(target) != -MathF.Sign(_steer) ? SteerRate : SteerReturnRate;
        _steer = Approach(_steer, target, rate * dt);

        // Ackermann about the rearmost axle: the inner wheel turns more.
        var fade = 1f / (1f + (MathF.Abs(ForwardSpeed) / SteerSpeedFade));
        var pivot = Definition.Axles[^1].Forward;
        for (var a = 0; a < Definition.Axles.Length; a++)
        {
            var axle = Definition.Axles[a];
            var center = _steer * fade * axle.MaxSteer * (MathF.PI / 180f);
            var length = axle.Forward - pivot;
            if (MathF.Abs(center) < 1e-4f || length <= 0f)
            {
                _wheels[a * 2].Steer = _wheels[(a * 2) + 1].Steer = center;
                continue;
            }

            var radius = length / MathF.Tan(MathF.Abs(center));
            var half = axle.Track * 0.5f;
            var inner = MathF.Atan(length / (radius - half));
            var outer = MathF.Atan(length / (radius + half));
            var turnRight = center > 0f;
            _wheels[a * 2].Steer = MathF.CopySign(turnRight ? outer : inner, center); // Left wheel.
            _wheels[(a * 2) + 1].Steer = MathF.CopySign(turnRight ? inner : outer, center);
        }
    }

    /// <summary>One ray per wheel along the suspension axis: raw compression and contact.</summary>
    private void ProbeGround(PhysicsWorld world, Vector3 position, Quaternion rotation, Vector3 up)
    {
        for (var i = 0; i < _wheels.Length; i++)
        {
            ref readonly var l = ref _layout[i];
            ref var w = ref _wheels[i];
            var travel = Definition.Axles[l.Axle].Suspension.Travel;
            var radius = Definition.Axles[l.Axle].Wheel.Radius;
            var mount = position + Vector3.Transform(l.Mount, rotation);
            if (world.CastRayStatic(mount, -up * l.Reach, out var hit))
            {
                w.InContact = true;
                w.Compression = travel + radius - (hit.Fraction * l.Reach);
                w.ContactPoint = hit.Point;
                w.ContactNormal = hit.Normal;
            }
            else
            {
                w.InContact = false;
                w.Compression = float.NegativeInfinity;
            }
        }
    }

    /// <summary>Resolves an axle's kinematics, applies its spring forces, sets wheel loads. Returns wheels in contact.</summary>
    private int SolveAxle(int axleIndex, Vector3 position, Quaternion rotation, Vector3 up, float dt)
    {
        var axle = Definition.Axles[axleIndex];
        var s = axle.Suspension;
        ref var left = ref _wheels[axleIndex * 2];
        ref var right = ref _wheels[(axleIndex * 2) + 1];
        var rawLeft = left.Compression; // May exceed travel (bump stop) or be -inf (no ground).
        var rawRight = right.Compression;

        if (s.Kind == SuspensionKind.SolidAxle)
        {
            var ratio = s.SpringTrack / axle.Track;
            var minimum = _layout[axleIndex * 2].MinCompression;
            if (left.InContact && right.InContact)
            {
                // A wheel below the droop its partner allows hangs off the ground.
                left.InContact = rawLeft >= Suspension.SolidAxleDroop(rawRight, ratio);
                right.InContact = rawRight >= Suspension.SolidAxleDroop(rawLeft, ratio) || !left.InContact;
            }

            var l = left.InContact ? rawLeft : (right.InContact ? Suspension.SolidAxleDroop(MathF.Min(rawRight, s.Travel), ratio) : 0f);
            var r = right.InContact ? rawRight : (left.InContact ? Suspension.SolidAxleDroop(MathF.Min(rawLeft, s.Travel), ratio) : 0f);
            left.Compression = Math.Clamp(l, minimum, s.Travel);
            right.Compression = Math.Clamp(r, minimum, s.Travel);
            Suspension.SolidAxleSprings(l, r, ratio, out var springLeft, out var springRight);
            var antiRoll = s.AntiRoll * (left.Compression - right.Compression);
            var forceLeft = MathF.Max(SpringStep(ref left, s, springLeft, dt) + antiRoll, 0f);
            var forceRight = MathF.Max(SpringStep(ref right, s, springRight, dt) - antiRoll, 0f);

            var seatY = _layout[axleIndex * 2].Mount.Y - s.Travel;
            ApplyUp(position, rotation, up, new Vector3(-s.SpringTrack * 0.5f, seatY + springLeft, -axle.Forward), forceLeft);
            ApplyUp(position, rotation, up, new Vector3(s.SpringTrack * 0.5f, seatY + springRight, -axle.Forward), forceRight);

            // Massless beam: loads follow from the force and moment balance about the axle centre.
            // Side forces act at the ground, a wheel radius below it: they shift load across the whole
            // track, which is what keeps a beam-axle vehicle on its wheels in a turn.
            var total = forceLeft + forceRight;
            var difference = (ratio * (forceLeft - forceRight)) + (2f * axle.Wheel.Radius / axle.Track * _axleSideForce[axleIndex]);
            var loadLeft = left.InContact ? (right.InContact ? (total + difference) * 0.5f : total) : 0f;
            left.Load = Math.Clamp(loadLeft, 0f, total);
            right.Load = right.InContact ? total - left.Load : 0f;
            left.Camber = right.Camber = MathF.Atan2(right.Compression - left.Compression, axle.Track);
        }
        else
        {
            left.Compression = left.InContact ? MathF.Min(rawLeft, s.Travel) : 0f;
            right.Compression = right.InContact ? MathF.Min(rawRight, s.Travel) : 0f;
            var forceLeft = SpringStep(ref left, s, left.InContact ? rawLeft : 0f, dt);
            var forceRight = SpringStep(ref right, s, right.InContact ? rawRight : 0f, dt);
            var antiRoll = s.AntiRoll * (left.Compression - right.Compression);
            forceLeft = left.InContact ? MathF.Max(forceLeft + antiRoll, 0f) : 0f;
            forceRight = right.InContact ? MathF.Max(forceRight - antiRoll, 0f) : 0f;

            ApplyUp(position, rotation, up, WheelCenter(axleIndex * 2, left.Compression), forceLeft);
            ApplyUp(position, rotation, up, WheelCenter((axleIndex * 2) + 1, right.Compression), forceRight);
            left.Load = forceLeft;
            right.Load = forceRight;
            left.Camber = right.Camber = 0f;
        }

        return (left.InContact ? 1 : 0) + (right.InContact ? 1 : 0);
    }

    /// <summary>Spring force at a seat from its compression (clamped for state, raw for the bump stop).</summary>
    private static float SpringStep(ref WheelState w, SuspensionDefinition s, float compression, float dt)
    {
        var clamped = Math.Clamp(compression, -s.Travel, s.Travel);
        w.PreviousSpringCompression = w.SpringCompression;
        w.SpringCompression = clamped;
        var rate = (clamped - w.PreviousSpringCompression) / dt;
        return Suspension.SpringForce(s, compression, rate);
    }

    private void ApplyUp(Vector3 position, Quaternion rotation, Vector3 up, Vector3 localPoint, float force)
    {
        if (force > 0f)
        {
            Body.AddForce(up * force, position + Vector3.Transform(localPoint, rotation));
        }
    }

    private void SolveTire(int i, Quaternion rotation, Vector3 forward, Vector3 right, float dt, int contacts, float driveTorque, float reflectedInertia)
    {
        ref var w = ref _wheels[i];
        var axle = Definition.Axles[_layout[i].Axle];
        var drive = axle.Driven ? driveTorque : 0f;
        var inertia = axle.Wheel.Inertia + (axle.Driven ? reflectedInertia : 0f);
        var brake = (Brake * axle.BrakeTorque) + (HandbrakeEngaged ? axle.HandbrakeTorque : 0f);

        if (!w.InContact || w.Load <= 0f)
        {
            TireModel.SpinFree(ref w, drive, brake, inertia, dt);
        }
        else
        {
            // Contact frame: wheel heading projected on the ground plane.
            var n = w.ContactNormal;
            var (sin, cos) = MathF.SinCos(w.Steer);
            var heading = (forward * cos) + (right * sin);
            var fx = Vector3.Normalize(heading - (n * Vector3.Dot(heading, n)));
            var fy = Vector3.Cross(fx, n);
            var v = Body.PointVelocity(w.ContactPoint);
            var input = new TireInput
            {
                Load = w.Load,
                ForwardVelocity = Vector3.Dot(v, fx),
                SideVelocity = Vector3.Dot(v, fy),
                DriveTorque = drive,
                BrakeTorque = brake,
                Inertia = inertia,
                Radius = axle.Wheel.Radius,
                SideMass = Body.EffectiveMass(w.ContactPoint, fy) / Math.Max(contacts, 1),
            };
            TireModel.Solve(ref w, input, Definition.Tire, dt, out var forceX, out var forceY);
            var force = (fx * forceX) + (fy * forceY);
            Body.AddForce(force, w.ContactPoint + (n * _rollCenterHeight[_layout[i].Axle]));
            _axleSideForce[_layout[i].Axle] += Vector3.Dot(force, right);
        }

        w.SpinAngle += w.AngularVelocity * dt;
    }

    private static float Approach(float value, float target, float maxDelta) =>
        value < target ? MathF.Min(value + maxDelta, target) : MathF.Max(value - maxDelta, target);
}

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
    private const float RangeShiftBrake = 0.12f; // Brake fraction while easing down to engage low range (about 1 m/s²).
    private const float RangeShiftEase = 1f; // Seconds for that brake to fade in or out: no jolt either way.

    private float _steer; // Rate-limited steering fraction, -1..1.

    /// <summary>
    /// Applies suspension, tire and drag forces for the coming physics step of <paramref name="dt"/>
    /// seconds. A sleeping vehicle with nothing to do is skipped (zero cost).
    /// </summary>
    public void Step(PhysicsWorld world, float dt)
    {
        UpdatePressure(dt);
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

        UpdateRange(dt);
        UpdateDriver(dt);
        UpdateSteering(dt);
        var settling = false;
        for (var i = 0; i < _wheels.Length; i++)
        {
            settling |= ProbeTire(world, i, position, rotation, up, dt);
            settling |= BalanceTire(i, dt);
        }

        var contacts = 0;
        for (var a = 0; a < Definition.Axles.Length; a++)
        {
            contacts += SolveAxle(a, position, rotation, up, dt);
            _axleSideForce[a] = 0f; // Re-accumulated by the tires below, used by the next step.
        }

        if (settling || TirePressure != _tirePressureTarget)
        {
            Body.ResetSleepTimer(); // Jolt would freeze a slow rebound at its crest.
        }

        // Powertrain: the driven wheels' mean spin sets the engine speed, then the driveline shares the
        // torque between them (differentials open or locked, see Driveline).
        var drivenWheels = 0;
        var meanOmega = 0f;
        for (var a = 0; a < Definition.Axles.Length; a++)
        {
            _axleDriven[a] = Definition.Axles[a].Driven || _driveline.FourWheelDrive;
            if (_axleDriven[a])
            {
                drivenWheels += 2;
                meanOmega += _wheels[2 * a].AngularVelocity + _wheels[(2 * a) + 1].AngularVelocity;
            }
        }

        meanOmega /= Math.Max(drivenWheels, 1);
        var torque = Powertrain.Step(ref _powertrain, Definition.Powertrain, Throttle, meanOmega, TransferRatio, TopGear, dt, out var reflected);
        for (var i = 0; i < _wheels.Length; i++)
        {
            PrepareTire(i, forward, right, contacts);
        }

        var walls = 0;
        foreach (ref readonly var w in _wheels.AsSpan())
        {
            walls += w.WallNormal != Vector3.Zero ? 1 : 0;
        }

        var locked = _driveline.DiffLocked;
        Driveline.Solve(_spins, _axleDriven, locked, locked || _driveline.FourWheelDrive, torque, reflected, meanOmega, dt, _spinOmega, _spinTorque);
        for (var i = 0; i < _wheels.Length; i++)
        {
            ApplyTire(i, right, dt);
            ApplyEdgeStop(i, position, rotation, up, contacts, walls, dt);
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
        Controls.Drive != 0f || Controls.Steer != 0f || _steer != 0f || (EngineRunning && !HandbrakeEngaged)
        || TirePressure != _tirePressureTarget;

    /// <summary>Central inflation: the pressure follows the driver's target, and the grip follows the pressure.</summary>
    private void UpdatePressure(float dt)
    {
        if (TirePressure != _tirePressureTarget)
        {
            TirePressure = Simulation.TirePressure.Approach(TirePressure, _tirePressureTarget, Definition.Tire, dt);
            UpdateGrip();
        }
    }

    /// <summary>
    /// The transfer case leaves low range at once. It enters it once the vehicle is slow enough for its
    /// top gear (see <see cref="UpdateDriver"/> for the ease-down), straight in that gear: the speed
    /// only ever goes down, and the gearbox steps down from there if needed.
    /// </summary>
    private void UpdateRange(float dt)
    {
        if (!_driveline.LowRangeRequested)
        {
            _driveline.LowRange = false;
        }
        else if (!_driveline.LowRange && MathF.Abs(ForwardSpeed) <= LowRangeEngageSpeed)
        {
            _driveline.LowRange = true;
            if (_powertrain.Gear >= 1)
            {
                _powertrain.Gear = LowRangeTopGear;
            }
        }

        _rangeShiftBlend = Approach(_rangeShiftBlend, LowRangePending ? 1f : 0f, dt / RangeShiftEase);
    }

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

        // Low range asked for at speed: off the throttle at once (the usual ramp keeps it soft) so the
        // speed stops rising, and a light brake fades in, until it engages; then the brake fades out
        // and the throttle fades back. The driver's own braking still goes through.
        throttle *= LowRangePending ? 0f : 1f - _rangeShiftBlend;
        brake = MathF.Max(brake, _rangeShiftBlend * RangeShiftBrake);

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

    /// <summary>Contact frame and tire inputs of wheel <paramref name="i"/>, and its spin terms for the driveline.</summary>
    private void PrepareTire(int i, Vector3 forward, Vector3 right, int contacts)
    {
        ref readonly var w = ref _wheels[i];
        var axle = Definition.Axles[_layout[i].Axle];
        var inertia = axle.Wheel.Inertia;
        var brake = (Brake * axle.BrakeTorque) + (HandbrakeEngaged ? axle.HandbrakeTorque : 0f);
        if (!w.InContact || w.Load <= 0f)
        {
            _spins[i] = TireModel.AirSpin(w, brake, inertia);
            return;
        }

        // Contact frame: wheel heading projected on the ground plane.
        var n = w.ContactNormal;
        var (sin, cos) = MathF.SinCos(w.Steer);
        var heading = (forward * cos) + (right * sin);
        var fx = Vector3.Normalize(heading - (n * Vector3.Dot(heading, n)));
        var fy = Vector3.Cross(fx, n);
        var v = Body.PointVelocity(w.ContactPoint);
        _contactX[i] = fx;
        _contactY[i] = fy;
        _tireInputs[i] = new TireInput
        {
            Load = w.Load,
            ForwardVelocity = Vector3.Dot(v, fx),
            SideVelocity = Vector3.Dot(v, fy),
            BrakeTorque = brake,
            Inertia = inertia,
            Radius = axle.Wheel.Radius - w.TireDeflection, // Rolls on its squashed radius.
            SideMass = Body.EffectiveMass(w.ContactPoint, fy) / Math.Max(contacts, 1),
        };
        _spins[i] = TireModel.GroundSpin(w, _tireInputs[i], _grip[(int)w.Surface]);
    }

    /// <summary>Wheel <paramref name="i"/> takes the spin the driveline solved; on the ground, its tire pushes the body.</summary>
    private void ApplyTire(int i, Vector3 right, float dt)
    {
        ref var w = ref _wheels[i];
        var omega = _spinOmega[i];
        if (!w.InContact || w.Load <= 0f)
        {
            TireModel.SpinFree(ref w, omega);
            _tireForce[i] = Vector3.Zero;
        }
        else
        {
            ref var input = ref _tireInputs[i];
            input.DriveTorque = _spinTorque[i];
            TireModel.Solve(ref w, input, _grip[(int)w.Surface], omega, _spins[i].Force(omega), dt, out var forceX, out var forceY);
            var n = w.ContactNormal;
            var force = (_contactX[i] * forceX) + (_contactY[i] * forceY);
            Body.AddForce(force, w.ContactPoint + (n * _rollCenterHeight[_layout[i].Axle]));
            _tireForce[i] = force;
            _axleSideForce[_layout[i].Axle] += Vector3.Dot(force, right);
        }

        w.SpinAngle += w.AngularVelocity * dt;
    }

    private static float Approach(float value, float target, float maxDelta) =>
        value < target ? MathF.Min(value + maxDelta, target) : MathF.Max(value - maxDelta, target);
}

using System.Numerics;
using Slowtrip.Physics;
using Slowtrip.Vehicles.Definitions;

namespace Slowtrip.Vehicles.Simulation;

public sealed partial class Vehicle
{
    private const float Gravity = 9.81f;
    private const float ThrottleRise = 2f;
    private const float ThrottleFall = 5f;
    private const float AnchorBrake = 0.8f; // While its winch reels in another vehicle.
    private const float BrakeRate = 5f;
    private const float ReverseSwitchSpeed = 0.8f; // Below it, pulling the axis back selects the other direction.
    private const float AirDensity = 1.2f;
    private const float HoldSpeed = 3f; // m/s. Off the pedals below it, the brakes ease the vehicle to a stop and hold it.
    private const float HoldBrake = 0.35f; // Brake fraction once stopped.
    private const float BeltHoldBrake = 1f; // The same on tracks: their grip takes them up slopes that weaker brakes would not hold.
    private const float BeltCoastDecel = 2f; // m/s². Belts do not roll on by themselves: off the pedals, the transmission holds them back.
    private const float BeltCoastGain = 1f;
    private const float BeltStoppedSpeed = 0.8f;
    private const float CoastDecel = 0.5f; // m/s². Below HoldSpeed, the speed is eased down no faster than this: no jolt at the stop.
    private const float CoastGain = 0.25f; // Brake fraction per m/s above that eased speed (a slope pushing).
    private const float StoppedSpeed = 0.15f; // m/s. Below it the hold brake fades in...
    private const float HoldRise = 1f; // ...over this many seconds.
    private const float EmergencyBrake = 0.65f; // Parking brake pulled while moving: share of the service brakes, on every axle.
    private const float EmergencyFrom = 1f; // m/s. Below it only the parking brake's own axle holds...
    private const float EmergencyRise = 0.25f; // ...and the other brakes fade in or out over this many seconds.
    private const float ParkMargin = 1.5f; // On a slope, the parking brake holds this many times what pulls the vehicle down, on every wheel.
    private const float BeltPitchHeight = 0.45f; // On tracks: at that share of the height of the centre of mass. The arms of the road wheels and the pull of the belts hold the body level.
    private const float AntiPitch = 0.6f; // Share of the axle's link height (wheel centre, or arms) at which drive and brake forces act.
    private const float LaunchGrip = 0.5f; // Extra friction of the driven tires when launching from full revs...
    private const float LaunchTime = 1.5f; // ...fading out over this many seconds.
    private const float LaunchFrom = 1f; // m/s. Only from (nearly) a standstill.
    private const float RangeShiftBrake = 0.12f; // Brake fraction while easing down to engage low range (about 1 m/s²).
    private const float RearSteerTime = 1f; // Seconds for the rear axles to go from straight to fully steering, or back.
    private const float RangeShiftEase = 1f; // Seconds for that brake to fade in or out: no jolt either way.

    private float _steer; // Rate-limited steering fraction, -1..1.
    private float _steering; // Share of the front wheels' lock really used, -1..1.
    private float _coastSpeed = float.MaxValue; // Speed the off-pedal brake eases down to.
    private float _holdBlend; // 0..1, hold brake once stopped.
    private float _emergencyBlend; // 0..1, every axle braking under the parking brake.
    private float _parkHold; // Force the parking brake holds on each wheel, share of its load.

    /// <summary>
    /// Applies suspension, tire and drag forces for the coming physics step of <paramref name="dt"/>
    /// seconds. A sleeping vehicle with nothing to do is skipped (zero cost).
    /// </summary>
    public void Step(PhysicsWorld world, float dt)
    {
        StepTurret(dt);
        StepTipper(dt);
        WeighCargo();
        if (StrappedTo != null)
        {
            return;
        }

        StepBogieTracks(dt);
        UpdatePressure(dt);
        if (IsTrailer)
        {
            FollowTow();
        }
        else if (IsCycle)
        {
            WatchBalance(dt);
        }

        if (Definition.HasEngine)
        {
            UpdateIgnition(dt);
            UpdateBeacon();
            BurnFuel(dt);
            WearEngine(dt);
        }

        StepPlate(dt);
        if (!Body.IsActive)
        {
            if (!WantsToMove())
            {
                StopWheelProxy(dt);
                PressGround();
                ExpectVelocity(world, dt); // Another vehicle may run into it.
                return;
            }

            Body.Wake();
        }

        if (_hingedBody is { IsActive: false })
        {
            _hingedBody.Wake(); // Both or none: asleep, it would miss the forces of this step.
            _knuckle?.Wake();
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
        _parkHold = ParkHold(forward, up);
        UpdateDrift(velocity, forward, right, dt);
        UpdateSteering(dt);
        PlaceFrames();
        var settling = IsTrailer && StepLegs(world, position, rotation, up, dt);
        settling |= _deck != null && StepDeck(world, position, rotation, up, dt);
        for (var i = 0; i < _wheels.Length; i++)
        {
            ref readonly var on = ref _frames[_axleFrame[_layout[i].Axle]];
            settling |= ProbeTire(world, i, on.Position, on.Rotation, on.Up, dt);
            if (_fallen)
            {
                _tires[i].Height = float.NegativeInfinity;
            }

            var axle = _layout[i].Axle;
            switch (_suspensions[axle].Kind)
            {
                case SuspensionKind.OscillatingAxle: // Both wheels at once, those of a bogie too.
                    settling |= i % 2 == 1 && BalanceSwing(i - 1, i, _suspensions[axle].SwingTravel(_axles[axle].Track), dt);
                    break;
                case SuspensionKind.WheelBogie:
                    settling |= _bogiePartner[axle] < axle && BalanceSwing(i - 2, i, _suspensions[axle].SwingTravel(Definition.BogieSpan(axle)), dt);
                    break;
                default:
                    settling |= BalanceTire(i, dt);
                    break;
            }

            if (IsCycle)
            {
                i++; // The other half of the same wheel: no cast of its own.
                _tires[i] = _tires[i - 1];
                _wheels[i] = _wheels[i - 1];
            }
        }

        for (var a = 0; a < _bogiePartner.Length; a++)
        {
            if (_bogiePartner[a] is >= 0 and var partner)
            {
                _bogieEnds[a * 2] = _wheels[partner * 2].SpringCompression; // Taken before any axle moves: both see the same step.
                _bogieEnds[(a * 2) + 1] = _wheels[(partner * 2) + 1].SpringCompression;
            }
        }

        var contacts = 0;
        for (var a = 0; a < _axles.Length; a++)
        {
            ref var on = ref _frames[_axleFrame[a]];
            var touching = SolveAxle(world, a, on.Position, on.Rotation, on.Up, dt);
            on.Contacts += touching;
            contacts += touching;
            _axleSideForce[a] = 0f; // Re-accumulated by the tires below, used by the next step.
        }

        settling |= SwingFrames(dt);
        SteerDrop(contacts, forward, right, dt);
        foreach (ref readonly var w in _wheels.AsSpan())
        {
            settling |= MathF.Abs(w.Compression - w.PreviousCompression) > SettleSpeed * dt;
        }

        if (settling || TirePressure != _tirePressureTarget)
        {
            Body.ResetSleepTimer(); // Jolt would freeze a slow rebound at its crest.
        }

        // Powertrain: the driven wheels' mean spin sets the engine speed, then the driveline shares the
        // torque between them (differentials open or locked, see Driveline).
        var drivenWheels = 0;
        var meanOmega = 0f;
        for (var a = 0; !IsTracked && a < Definition.Axles.Length; a++)
        {
            _axleDriven[a] = Definition.Axles[a].Driven || _driveline.FourWheelDrive;
            if (_axleDriven[a])
            {
                drivenWheels += 2;
                meanOmega += _wheels[2 * a].AngularVelocity + _wheels[(2 * a) + 1].AngularVelocity;
            }
        }

        meanOmega /= Math.Max(drivenWheels, 1);
        var torque = 0f;
        var reflected = 0f;
        if (Definition.Cycle?.Pedals is { } pedals)
        {
            var effort = _kicking || Controls.Drive <= 0f ? 0f : Throttle; // Once the foot has pushed; the legs stop at once.
            torque = PedalDrive.Step(ref _pedals, pedals, effort, Sprinting, meanOmega, dt) + KickTorque() - PushBack(meanOmega);
            if (effort <= 0f && !Frozen)
            {
                PedalDrive.Rest(ref _pedals, pedals, RestAngle(), MathF.Abs(ForwardSpeed) < StopFrom ? SlowCranks : QuickCranks, meanOmega, dt);
            }
        }
        else if (IsHydrostatic && !IsTracked)
        {
            torque = HydrostaticTorque(meanOmega, dt, out reflected);
        }
        else if (!IsTrailer && !IsTracked)
        {
            UpdateLaunch(dt);
            UpdateBoost(dt);
            torque = Powertrain.Step(ref _powertrain, Definition.Powertrain, Throttle, meanOmega, ForwardSpeed / _driveRadius, TotalMass * _driveRadius * _driveRadius, TransferRatio, TopGear, HandbrakeEngaged, dt, out reflected);
            if (IsCycle)
            {
                torque = HoldTraction(torque) - PushBack(meanOmega);
            }
        }

        for (var i = 0; !IsTracked && i < _wheels.Length; i++)
        {
            ref readonly var on = ref _frames[_axleFrame[_layout[i].Axle]];
            PrepareTire(i, on.Forward, on.Right, on.Contacts, dt);
        }

        var walls = 0;
        foreach (ref readonly var w in _wheels.AsSpan())
        {
            walls += w.WallNormal != Vector3.Zero ? 1 : 0;
        }

        if (IsTracked)
        {
            DriveTracks(forward, right, contacts, dt);
        }
        else
        {
            var locked = _driveline.DiffLocked;
            Driveline.Solve(_spins, _axleDriven, locked, locked || _driveline.FourWheelDrive || IsHydrostatic, torque, reflected, meanOmega, dt, _spinOmega, _spinTorque);
            if (IsHydrostatic)
            {
                MeasureHydrostatic();
            }
        }

        for (var i = 0; IsTracked && i < _wheels.Length; i++)
        {
            ApplyTire(i, up, right, dt); // All of them first: what stops one contact holds the push of the whole belts.
        }

        if (IsTracked)
        {
            StopNoses(world, position, rotation, up, dt);
        }

        for (var i = 0; i < _wheels.Length; i++)
        {
            ref readonly var on = ref _frames[_axleFrame[_layout[i].Axle]];
            if (!IsTracked)
            {
                ApplyTire(i, on.Up, on.Right, dt);
            }

            ApplyEdgeStop(i, on.Position, on.Rotation, on.Up, on.Contacts, walls, dt);
        }

        ApplyUnderbody(dt);
        AssistRoll(world.Gravity, forward, right, contacts);
        AssistDrift(velocity, up, contacts);
        if (IsCycle)
        {
            Balance(world.Gravity, forward, right, up, contacts);
            AbsorbLanding(dt);
        }

        var speed = velocity.Length();
        if (speed > 0.1f)
        {
            Body.AddForce(-0.5f * AirDensity * DragArea * speed * velocity);
        }

        if (Definition.Chassis.DownforceArea > 0f)
        {
            Body.AddForce(-Downforce * up);
        }

        ExpectVelocity(world, dt);

        // Wheel stand-ins go where the body is heading, over this step: they push the cones.
        _wheelProxy.MoveKinematic(position + (velocity * dt), Quaternion.Normalize(rotation), dt);
        _hingedProxy?.MoveKinematic(_frames[1].Position + (_hingedBody!.LinearVelocity * dt), Quaternion.Normalize(_frames[1].Rotation), dt);
        _wheelProxyMoving = true;
    }

    /// <summary>Aerodynamic push towards the ground at this speed, N.</summary>
    private float Downforce => 0.5f * AirDensity * Definition.Chassis.DownforceArea * ForwardSpeed * ForwardSpeed;

    /// <summary>Brings the wheel stand-ins to rest where the body is, once: a kinematic body keeps its last velocity.</summary>
    private void StopWheelProxy(float dt)
    {
        if (_wheelProxyMoving)
        {
            _wheelProxy.MoveKinematic(Body.Position, Body.Rotation, dt);
            _hingedProxy?.MoveKinematic(_hingedBody!.Position, _hingedBody.Rotation, dt);
            _wheelProxyMoving = false;
        }
    }

    /// <summary>
    /// Takes <see cref="HandlingDefinition.RollAssist"/> of the overturning moment off the body. Only of what
    /// turns the vehicle: the side force that merely holds it on a bank does not count. Whole down to half of the wheels
    /// on the ground: lifting those inside the turn is when it is needed most.
    /// </summary>
    private void AssistRoll(Vector3 gravity, Vector3 forward, Vector3 right, int contacts)
    {
        var share = Definition.Handling.RollAssist * MathF.Min(2f * contacts / _wheels.Length, 1f);
        if (share <= 0f)
        {
            return;
        }

        var turning = Mass * Vector3.Dot(gravity, right);
        foreach (var force in _axleSideForce)
        {
            turning += force;
        }

        Body.AddTorque(forward * (share * turning * CenterOfMass.Y));
    }

    private bool WantsToMove() =>
        Controls.Drive != 0f || WorkLoad > 0f || (Assist.Active ? _steer != SteerTarget : Controls.Steer != 0f || _steer != 0f) || (EngineRunning && !HandbrakeEngaged)
        || BogieTracks is { Moving: true } || TirePressure != _tirePressureTarget || EngineSettling || Trailer is { Body.IsActive: true } || TowedBy is { Body.IsActive: true }
        || (IsPedalled && !Frozen && MathF.Abs(_pedals.RestSpeed) > StillCranks) || TowBar?.Other(this) is { Body.IsActive: true };

    /// <summary>The engine is still coming down to idle, or to a stop: a sleeping vehicle would freeze its speed there.</summary>
    private bool EngineSettling => _powertrain.EngineRpm > (EngineRunning ? Definition.Powertrain.IdleRpm + 1f : 0f);

    /// <summary>Inflation: the pressure follows the driver's target, and the grip follows the pressure.</summary>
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
    /// top gear (see <see cref="UpdateDriver"/> for the ease-down), straight in the gear that suits it: the speed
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
                _powertrain.Gear = Powertrain.GearFor(Definition.Powertrain, ForwardSpeed / _driveRadius, TransferRatio, TopGear);
            }
        }

        _rangeShiftBlend = Approach(_rangeShiftBlend, LowRangePending ? 1f : 0f, dt / RangeShiftEase);
    }

    /// <summary>
    /// Launch: handbrake released at rest with the engine revving. The driven tires bite harder, in
    /// proportion to the revs held, for a moment: full throttle from idle already takes all their
    /// normal grip, so the extra torque alone would only spin them.
    /// </summary>
    private void UpdateLaunch(float dt)
    {
        var p = Definition.Powertrain;
        if (Throttle <= 0f)
        {
            _launch = 0f;
        }
        else if (!HandbrakeEngaged)
        {
            _launch = MathF.Max(_launch - (dt / LaunchTime), 0f);
        }
        else
        {
            _launch = MathF.Abs(ForwardSpeed) < LaunchFrom
                ? Math.Clamp((_powertrain.EngineRpm - p.IdleRpm) / (p.MaxRpm - p.IdleRpm), 0f, 1f)
                : 0f;
        }
    }

    /// <summary>Grip of wheel <paramref name="i"/> on its ground, launch included.</summary>
    private TireGrip Grip(int i)
    {
        var grip = (RollsOnTracks(_layout[i].Axle) ? _trackGrip : _grip)[(int)_wheels[i].Surface];
        if (_drift > 0f && !_axles[_layout[i].Axle].FrontSteered)
        {
            grip = grip with { Friction = grip.Friction * float.Lerp(1f, Definition.Handling.DriftGrip, _drift) };
        }

        return _launch > 0f && !HandbrakeEngaged && _axleDriven[_layout[i].Axle]
            ? grip with { Friction = grip.Friction * (1f + (LaunchGrip * _launch)) }
            : grip;
    }

    /// <summary>Automatic gearbox driving: one axis is throttle or brake depending on gear and motion.</summary>
    private void UpdateDriver(float dt)
    {
        var drive = BogieTracks is { Moving: true } ? 0f : Controls.Drive; // Standing, until its tracks are on or off.
        float throttle = 0f, brake = 0f;
        var emergency = HandbrakeEngaged && MathF.Abs(ForwardSpeed) > EmergencyFrom;
        _emergencyBlend = Approach(_emergencyBlend, emergency ? 1f : 0f, dt / EmergencyRise);
        if (IsTrailer)
        {
            Brake = TowedBy?.Brake ?? Approach(Brake, Assist.Brake, BrakeRate * dt);
            return;
        }

        if (IsCycle)
        {
            UpdateRider(drive, dt);
            return;
        }

        if (drive != 0f || !EngineRunning || HandbrakeEngaged || WinchPulling)
        {
            ResetCoast();
        }

        // Under the handbrake the pedals work as usual but the clutch is open (see Powertrain.Step): the
        // engine revs in the gear chosen, and releasing the handbrake launches the vehicle.
        if (!EngineRunning)
        {
            // Nothing to drive with: either pedal axis only brakes. But restarted while rolling, the pedal asks to go on.
            var goingOn = Cranking && drive * ForwardSpeed > HoldSpeed;
            brake = drive == 0f && WinchAnchoring ? AnchorBrake : goingOn ? 0f : MathF.Abs(drive);
        }
        else if (drive == 0f)
        {
            // Off the pedals: coast, then come to rest and stay there (no creep, no rolling away). Not against its own winch.
            // Reeling in another vehicle: on the brakes, not to be the one that moves.
            brake = WinchAnchoring ? AnchorBrake : HandbrakeEngaged || WinchPulling ? 0f : CoastBrake(dt);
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

        if (IsTracked)
        {
            AskPivot(drive, ref throttle, ref brake);
        }

        // Low range asked for at speed: off the throttle at once (the usual ramp keeps it soft) so the
        // speed stops rising, and a light brake fades in, until it engages; then the brake fades out
        // and the throttle fades back. The driver's own braking still goes through.
        throttle *= (LowRangePending ? 0f : 1f - _rangeShiftBlend) * CornerThrottle();
        brake = MathF.Max(brake, MathF.Max(_rangeShiftBlend * RangeShiftBrake, Assist.Brake));

        Throttle = Approach(Throttle, throttle, (throttle > Throttle ? ThrottleRise : ThrottleFall) * dt);
        Brake = Approach(Brake, brake, BrakeRate * dt);
    }

    /// <summary>
    /// Off the pedals: nothing above <see cref="HoldSpeed"/>, but on tracks. Below, a light brake only where the vehicle
    /// does not slow by itself, then the hold brake once it stands.
    /// </summary>
    private float CoastBrake(float dt)
    {
        var speed = MathF.Abs(ForwardSpeed);
        if (speed > HoldSpeed)
        {
            ResetCoast();
            return IsTracked ? BeltCoastDecel / FullBraking : 0f;
        }

        var firm = IsTracked || IsHydrostatic; // Nothing of these rolls on by itself.
        var (most, gain, still) = firm ? (BeltHoldBrake, BeltCoastGain, BeltStoppedSpeed) : (HoldBrake, CoastGain, StoppedSpeed);
        _coastSpeed = MathF.Max(MathF.Min(_coastSpeed, speed) - ((firm ? BeltCoastDecel : CoastDecel) * dt), 0f);
        _holdBlend = speed < still ? MathF.Min(_holdBlend + (dt / HoldRise), 1f) : _holdBlend;
        return MathF.Max(MathF.Min((speed - _coastSpeed) * gain, most), _holdBlend * most);
    }

    /// <summary>
    /// The parking brake's own axles are not enough on a steep slope, loaded or nose down: nearly stopped, every wheel
    /// holds its share of the slope. Nothing on the flat, faster (the emergency brake takes over) or with a cable
    /// pulling: a winch drags a braked vehicle as before.
    /// </summary>
    private float ParkHold(Vector3 forward, Vector3 up) =>
        HandbrakeEngaged && !CablePulling && up.Y > 0f ? ParkMargin * MathF.Abs(forward.Y) / MathF.Max(up.Y, 0.5f) * (1f - _emergencyBlend) : 0f;

    private void ResetCoast()
    {
        _coastSpeed = float.MaxValue;
        _holdBlend = 0f;
    }

    /// <summary>Steering asked for, -1..1: the driver's, or along the cable towing the vehicle.</summary>
    private float SteerTarget => IsTracked && Assist.Active ? 0f : Math.Clamp(Assist.Active ? Assist.Steer / MathF.Max(Definition.Axles[0].MaxSteer * (MathF.PI / 180f), 1e-3f) : Controls.Steer, -1f, 1f);

    private void UpdateSteering(float dt)
    {
        if (Articulation != null)
        {
            StepArticulation(dt);
            return;
        }

        var target = SteerTarget;
        var rate = MathF.Abs(target) > MathF.Abs(_steer) && MathF.Sign(target) != -MathF.Sign(_steer) ? Definition.Handling.SteerRate : Definition.Handling.SteerReturnRate;
        _steer = Approach(_steer, target, rate * dt);

        if (IsTracked)
        {
            _steering = _steer; // Nothing turns but the driver's hands: see DriveTracks.
            return;
        }

        UpdateRearSteer(dt);
        var front = Definition.Axles[0];
        var maxSteer = front.MaxSteer * (MathF.PI / 180f);
        var center = _steer * SteerShare() * maxSteer;
        if (_drift > 0f)
        {
            center = Math.Clamp(center + (_drift * _slide), -maxSteer, maxSteer); // Countersteers: the front wheels follow the travel.
        }

        _steering = maxSteer > 0f ? center / maxSteer : 0f;

        // Ackermann: every steered wheel turns about the same point, level with the pivot. The inner ones
        // turn more, those behind the pivot the other way.
        var pivot = SteerPivot;
        var straight = MathF.Abs(center) < 1e-4f;
        var radius = straight ? 0f : (front.Forward - pivot) / MathF.Tan(MathF.Abs(center));
        for (var a = 0; a < Definition.Axles.Length; a++)
        {
            var axle = Definition.Axles[a];
            if (straight || axle.MaxSteer <= 0f)
            {
                _wheels[a * 2].Steer = _wheels[(a * 2) + 1].Steer = a == 0 ? center : 0f;
                continue;
            }

            var length = axle.Forward - pivot;
            var half = axle.Track * 0.5f;
            var amount = (axle.RearSteer ? _rearSteerBlend : 1f) * MathF.Sign(center);
            var inner = amount * MathF.Atan(length / (radius - half));
            var outer = amount * MathF.Atan(length / (radius + half));
            var turnRight = center > 0f;
            _wheels[a * 2].Steer = turnRight ? outer : inner; // Left wheel.
            _wheels[(a * 2) + 1].Steer = turnRight ? inner : outer;
        }
    }

    /// <summary>The point the vehicle turns about, distance ahead of the origin: it moves forward as the rear steering comes in.</summary>
    private float SteerPivot => Definition.Driveline.RearSteer is { } rear ? float.Lerp(_fixedSteerPivot, rear.PivotForward, _rearSteerBlend) : _fixedSteerPivot;

    /// <summary>Rear steering fades out with speed, and in or out when switched: the rear wheels never snap over.</summary>
    private void UpdateRearSteer(float dt)
    {
        if (Definition.Driveline.RearSteer is { } rear)
        {
            var share = _driveline.RearSteer ? Math.Clamp((rear.OffSpeed - MathF.Abs(ForwardSpeed)) / (rear.OffSpeed - rear.FullSpeed), 0f, 1f) : 0f;
            _rearSteerBlend = Approach(_rearSteerBlend, share, dt / RearSteerTime);
        }
    }

    /// <summary>
    /// Share of the steering lock worth using at this speed: the angle that turns as tight as the tires
    /// hold, or as the vehicle stays upright, plus the slip angle the front tires need for it. More would
    /// only make them slide.
    /// </summary>
    private float SteerShare()
    {
        var front = Definition.Axles[0];
        if (front.MaxSteer <= 0f)
        {
            return 1f;
        }

        var tire = Definition.Tire;
        var downforce = Downforce / (Mass * Gravity);
        var tip = MathF.Min(_tipThreshold, Trailer?._tipThreshold ?? float.MaxValue);
        var lateral = MathF.Min(tire.Friction * (1f + downforce), Definition.Handling.SteerTipShare * tip); // In g.
        lateral *= IsMotorcycle ? CorneringAtSpeed : 1f;
        var turn = MathF.Atan((front.Forward - SteerPivot) * lateral * Gravity / MathF.Max(ForwardSpeed * ForwardSpeed, 1f));
        var slip = IsCycle ? 0f : lateral / tire.LateralStiffness; // Leaning, a tire pushes sideways without any.
        return MathF.Min((turn + slip) / (front.MaxSteer * (MathF.PI / 180f)), 1f);
    }

    /// <summary>Resolves an axle's kinematics, applies its spring forces, sets wheel loads. Returns wheels in contact.</summary>
    private int SolveAxle(PhysicsWorld world, int axleIndex, Vector3 position, Quaternion rotation, Vector3 up, float dt)
    {
        var axle = _axles[axleIndex];
        var s = _suspensions[axleIndex];
        if (s.Kind == SuspensionKind.WheelBogie)
        {
            return _bogiePartner[axleIndex] > axleIndex ? SolveWheelBogie(world, axleIndex, position, rotation, up, dt) : 0; // The second one goes with the first.
        }

        ref var left = ref _wheels[axleIndex * 2];
        ref var right = ref _wheels[(axleIndex * 2) + 1];
        var rawLeft = left.Compression; // May exceed travel (bump stop) or be -inf (no ground).
        var rawRight = right.Compression;

        if (s.IsBeam)
        {
            var ratio = s.SpringTrack / axle.Track;
            var minimum = _layout[axleIndex * 2].MinCompression;
            var bogie = _bogiePartner[axleIndex] >= 0;
            var swings = s.Kind == SuspensionKind.OscillatingAxle;
            var endLeft = _bogieEnds[axleIndex * 2]; // The packs' other ends, on the other axle.
            var endRight = _bogieEnds[(axleIndex * 2) + 1];
            var seatLeft = bogie ? Suspension.BogieDroop(s, endLeft) : 0f; // Where the springs leave the seats of an axle in the air.
            var seatRight = bogie ? Suspension.BogieDroop(s, endRight) : 0f;

            // Ground farther than a wheel hangs, or than it can fall in a step, does not touch it.
            float hangLeft, hangRight;
            if (swings)
            {
                HangSwing(s, axle.Track, ref left, ref right, dt, out hangLeft, out hangRight);
            }
            else
            {
                hangLeft = Suspension.Fall(s, left.PreviousCompression, AxleDroop(right, rawRight, seatLeft), dt);
                left.InContact &= rawLeft >= hangLeft;
                hangRight = Suspension.Fall(s, right.PreviousCompression, AxleDroop(left, rawLeft, seatRight), dt);
                right.InContact &= rawRight >= hangRight;
            }

            var l = left.InContact ? rawLeft : hangLeft;
            var r = right.InContact ? rawRight : hangRight;
            var lifted = LiftAxle(world, axleIndex, position, rotation, up, ref l, ref r, dt);
            left.Compression = Math.Clamp(l, minimum, s.Travel);
            right.Compression = Math.Clamp(r, minimum, s.Travel);
            Suspension.SolidAxleSprings(l, r, swings ? 0f : ratio, out var springLeft, out var springRight);
            var antiRoll = s.AntiRoll * (left.Compression - right.Compression);
            var flexLeft = bogie ? Suspension.BogieFlex(springLeft, endLeft) : springLeft;
            var flexRight = bogie ? Suspension.BogieFlex(springRight, endRight) : springRight;
            var forceLeft = SpringStep(ref left, s, springLeft, flexLeft, dt);
            var forceRight = SpringStep(ref right, s, springRight, flexRight, dt);
            var sideLoad = 2f * axle.Wheel.Radius / axle.Track * _axleSideForce[axleIndex];
            if (swings)
            {
                antiRoll = Suspension.SwingStop(_swingStopped[axleIndex * 2], _swingHold[axleIndex * 2] - sideLoad, ratio, left.InContact, right.InContact);
            }

            if (left.InContact || right.InContact)
            {
                antiRoll = Suspension.BeamAntiRoll(antiRoll, forceLeft + forceRight, (ratio * (forceLeft - forceRight)) + sideLoad, ratio);
                forceLeft += antiRoll;
                forceRight -= antiRoll;
            }

            if (bogie && !left.InContact && !right.InContact && !lifted)
            {
                forceLeft = forceRight = 0f; // Hanging on its stops: the pack pushes on nothing.
            }

            var seatY = _layout[axleIndex * 2].Mount.Y - s.Travel;
            ApplyUp(BodyOf(axleIndex), position, rotation, up, new Vector3(-s.SpringTrack * 0.5f, seatY + springLeft, -axle.Forward), forceLeft);
            ApplyUp(BodyOf(axleIndex), position, rotation, up, new Vector3(s.SpringTrack * 0.5f, seatY + springRight, -axle.Forward), forceRight);

            // Massless beam: loads follow from the force and moment balance about the axle centre.
            // Side forces act at the ground, a wheel radius below it: they shift load across the whole
            // track, which is what keeps a beam-axle vehicle on its wheels in a turn.
            var total = forceLeft + forceRight;
            var difference = (ratio * (forceLeft - forceRight)) + sideLoad;
            var loadLeft = left.InContact ? (right.InContact ? (total + difference) * 0.5f : total) : 0f;
            left.Load = Math.Clamp(loadLeft, 0f, total);
            right.Load = right.InContact ? total - left.Load : 0f;
            FinishAxle(lifted, l, r, total);
            left.Camber = right.Camber = MathF.Atan2(right.Compression - left.Compression, axle.Track);

            float AxleDroop(in WheelState other, float raw, float seat) => other.InContact ? Suspension.BeamDroop(MathF.Min(raw, s.Travel), ratio, seat) : seat;
        }
        else
        {
            var bogie = _bogiePartner[axleIndex] >= 0; // On tracks: each side has its own.
            var endLeft = _bogieEnds[axleIndex * 2];
            var endRight = _bogieEnds[(axleIndex * 2) + 1];
            var hangLeft = Suspension.Fall(s, left.PreviousCompression, bogie ? Suspension.BogieDroop(s, endLeft) : 0f, dt);
            var hangRight = Suspension.Fall(s, right.PreviousCompression, bogie ? Suspension.BogieDroop(s, endRight) : 0f, dt);
            left.InContact &= rawLeft >= hangLeft;
            right.InContact &= rawRight >= hangRight;
            var l = left.InContact ? rawLeft : hangLeft;
            var r = right.InContact ? rawRight : hangRight;
            var lifted = LiftAxle(world, axleIndex, position, rotation, up, ref l, ref r, dt);
            left.Compression = MathF.Min(l, s.Travel);
            right.Compression = MathF.Min(r, s.Travel);
            var forceLeft = SpringStep(ref left, s, l, bogie ? Suspension.BogieFlex(l, endLeft) : l, dt);
            var forceRight = SpringStep(ref right, s, r, bogie ? Suspension.BogieFlex(r, endRight) : r, dt);
            var antiRoll = s.AntiRoll * (left.Compression - right.Compression);
            forceLeft = left.InContact || lifted ? MathF.Max(forceLeft + antiRoll, 0f) : 0f;
            forceRight = right.InContact || lifted ? MathF.Max(forceRight - antiRoll, 0f) : 0f;
            if (IsCycle)
            {
                forceLeft = forceRight = MathF.Min(forceLeft, MostWheelLoad * _layout[axleIndex * 2].StaticLoad);
            }


            ApplyUp(BodyOf(axleIndex), position, rotation, up, WheelCenter(axleIndex * 2, left.Compression), forceLeft);
            ApplyUp(BodyOf(axleIndex), position, rotation, up, WheelCenter((axleIndex * 2) + 1, right.Compression), forceRight);
            left.Load = left.InContact ? forceLeft : 0f;
            right.Load = right.InContact ? forceRight : 0f;
            FinishAxle(lifted, l, r, forceLeft + forceRight);
            left.Camber = right.Camber = 0f;
        }

        SettleHub(ref left, s, dt);
        SettleHub(ref right, s, dt);
        return (left.InContact ? 1 : 0) + (right.InContact ? 1 : 0);

        void FinishAxle(bool lifted, float l, float r, float total)
        {
            _wheels[axleIndex * 2].Relief = _wheels[(axleIndex * 2) + 1].Relief = 0f;
            if (lifted)
            {
                ShareUnderbodyLoad(axleIndex, l, r, total, dt);
            }
        }
    }

    /// <summary>
    /// Where the two wheels of a beam that rocks hang, <paramref name="track"/> apart, and which of them the ground reaches: first the one on the higher ground, then the other, as low as
    /// the beam rocking over that one lets it.
    /// </summary>
    private static void HangSwing(SuspensionDefinition s, float track, ref WheelState left, ref WheelState right, float dt, out float hangLeft, out float hangRight)
    {
        if (left.Compression >= right.Compression)
        {
            Hang(ref left, ref right, out hangLeft, out hangRight);
        }
        else
        {
            Hang(ref right, ref left, out hangRight, out hangLeft);
        }

        const float Touching = 1e-4f; // m. On its stop, it is right there.

        void Hang(ref WheelState high, ref WheelState low, out float hangHigh, out float hangLow)
        {
            hangHigh = Suspension.Fall(s, high.PreviousCompression, 0f, dt);
            high.InContact &= high.Compression >= hangHigh;
            hangLow = Suspension.Fall(s, low.PreviousCompression, high.InContact ? Suspension.SwingDroop(s, track, MathF.Min(high.Compression, s.Travel)) : 0f, dt);
            low.InContact &= low.Compression >= hangLow - Touching;
        }
    }

    /// <summary>A hanging wheel's hub is where the suspension left it: the tire starts from there when it lands.</summary>
    private static void SettleHub(ref WheelState w, SuspensionDefinition s, float dt)
    {
        if (!w.InContact)
        {
            w.HubCompression = w.Compression;
            w.HubRate = (w.Compression - MathF.Min(w.PreviousCompression, s.Travel)) / dt;
        }
    }

    /// <summary>Spring force at a seat from its compression (clamped for state, raw for the bump stop) and how much the spring bends.</summary>
    private static float SpringStep(ref WheelState w, SuspensionDefinition s, float compression, float flex, float dt)
    {
        var clamped = Math.Clamp(compression, -s.Travel, s.Travel);
        w.PreviousSpringCompression = w.SpringCompression;
        w.SpringCompression = clamped;
        w.BumpForce = Suspension.BumpStopForce(s, compression);
        var rate = (clamped - w.PreviousSpringCompression) / dt;
        return Suspension.SpringForce(s, compression, rate, flex);
    }

    private static void ApplyUp(PhysicsBody body, Vector3 position, Quaternion rotation, Vector3 up, Vector3 localPoint, float force)
    {
        if (force != 0f)
        {
            body.AddForce(up * force, position + Vector3.Transform(localPoint, rotation));
        }
    }

    /// <summary>Contact frame and tire inputs of wheel <paramref name="i"/>, and its spin terms for the driveline.</summary>
    private void PrepareTire(int i, Vector3 forward, Vector3 right, int contacts, float dt)
    {
        ref readonly var w = ref _wheels[i];
        var axle = _axles[_layout[i].Axle];
        var inertia = IsTracked ? 2f * Definition.Tracks!.BeltMass / _wheels.Length : axle.Wheel.Inertia;
        inertia += RollsOnTracks(_layout[i].Axle) ? BogieTracks!.Definition.PairMass * 0.25f * axle.Wheel.Radius * axle.Wheel.Radius : 0f; // A quarter of a pair goes with each wheel.
        var brake = (MathF.Max(Brake, _emergencyBlend * EmergencyBrake) * axle.BrakeTorque) + (HandbrakeEngaged ? axle.HandbrakeTorque : 0f);
        brake = MathF.Max(brake, _parkHold * MathF.Max(w.Load, 0f) * axle.Wheel.Radius);
        brake += Assist.Active ? Definition.TowDrag * MathF.Max(w.Load, 0f) * axle.Wheel.Radius : 0f;
        brake = IsTracked ? BeltResistance(i, w.InContact ? MathF.Max(w.Load, 0f) : 0f) : brake;
        if (!w.InContact || w.Load <= 0f)
        {
            _spins[i] = TireModel.AirSpin(w, brake, inertia);
            _spins[i].Omega0 = IsTracked ? _belts[i & 1] : _spins[i].Omega0;
            return;
        }

        // Contact frame: wheel heading projected on the ground plane.
        var n = w.ContactNormal;
        var (sin, cos) = MathF.SinCos(w.Steer);
        var heading = (forward * cos) + (right * sin);
        var fx = Vector3.Normalize(heading - (n * Vector3.Dot(heading, n)));
        var fy = Vector3.Cross(fx, n);
        var body = BodyOf(_layout[i].Axle);
        var v = VelocityOver(body, w.Platform, w.ContactPoint);
        _contactX[i] = fx;
        _contactY[i] = fy;

        // A floor and what rides on it push on each other from both sides: each takes half of what would stop them in a step.
        var shared = w.Platform != null || HasDeck;
        var sideMass = MassAgainst(body, w.Platform, w.ContactPoint, fy) / Math.Max(contacts, 1) * (shared ? 0.5f : 1f);
        _tireInputs[i] = new TireInput
        {
            Load = w.Load,
            ForwardVelocity = Vector3.Dot(v, fx),
            SideVelocity = Vector3.Dot(v, fy),
            BrakeTorque = brake,
            Inertia = inertia,
            Radius = IsTracked ? 1f : axle.Wheel.Radius - w.TireDeflection, // Rolls on its squashed radius. A belt: see TrackDrive.
            SideMass = sideMass,
            SideGrip = IsTracked ? BeltSideGrip : BogieSideGrip(_layout[i].Axle),
            MostPatchDamping = shared ? sideMass / dt : 0f,
        };
        _spins[i] = TireModel.GroundSpin(w, _tireInputs[i], Grip(i));
        _spins[i].Omega0 = IsTracked ? _belts[i & 1] : _spins[i].Omega0;
    }

    /// <summary>Wheel <paramref name="i"/> takes the spin the driveline solved; on the ground, its tire pushes the body.</summary>
    private void ApplyTire(int i, Vector3 up, Vector3 right, float dt)
    {
        ref var w = ref _wheels[i];
        var omega = _spinOmega[i];
        if (!w.InContact || w.Load <= 0f)
        {
            TireModel.SpinFree(ref w, omega);
            _tireForce[i] = Vector3.Zero;
            _ridePush[i] = Vector3.Zero;
        }
        else
        {
            ref var input = ref _tireInputs[i];
            input.DriveTorque = _spinTorque[i];
            TireModel.Solve(ref w, input, Grip(i), omega, _spins[i].Force(omega), dt, out var forceX, out var forceY);
            var n = w.ContactNormal;
            if (IsMotorcycle)
            {
                n = Vector3.Normalize(n - (right * Vector3.Dot(n, right))); // In the plane of the bike, where its centre of mass is: it leans too far to do without.
            }

            var force = (_contactX[i] * forceX) + (_contactY[i] * forceY);
            // Side forces reach the body at the roll centre; drive and brake forces much lower, so the body
            // squats and dives.
            var body = BodyOf(_layout[i].Axle);
            body.AddForce(_contactX[i] * forceX, w.ContactPoint + (n * _pitchCenterHeight[_layout[i].Axle]));
            body.AddForce(_contactY[i] * forceY, w.ContactPoint + (n * _rollCenterHeight[_layout[i].Axle]));
            _tireForce[i] = force;
            _ridePush[i] = w.Platform == null ? Vector3.Zero : (-w.Load * up) - force;
            PushPlatform(w.Platform, _ridePush[i], w.ContactPoint);
            _axleSideForce[_layout[i].Axle] += Vector3.Dot(force, right);
        }

        if (IsTracked)
        {
            w.AngularVelocity = omega / (_layout[i].Axle < Definition.Axles.Length ? Definition.Axles[_layout[i].Axle].Wheel.Radius : _axles[_layout[i].Axle].Wheel.RimFlangeRadius);
        }

        w.SpinAngle += w.AngularVelocity * dt;
    }

    private static float Approach(float value, float target, float maxDelta) =>
        value < target ? MathF.Min(value + maxDelta, target) : MathF.Max(value - maxDelta, target);
}

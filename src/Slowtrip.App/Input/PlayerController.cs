using System.Numerics;
using SDL;
using Slowtrip.Gameplay.Characters;
using Slowtrip.Gameplay.Interaction;
using Slowtrip.Input;
using Slowtrip.Render;
using Slowtrip.Vehicles.Definitions;
using Slowtrip.Vehicles.Display;
using Slowtrip.Vehicles.Interiors;
using Slowtrip.Vehicles.Simulation;
using static SDL.SDL3;

namespace Slowtrip.App.Input;

/// <summary>How the player sees while driving.</summary>
public enum VehicleView
{
    /// <summary>Third person, behind the vehicle: <see cref="ChaseCameraLogic"/>.</summary>
    Chase,

    /// <summary>First person, from the driver's eyes: <see cref="CockpitCameraLogic"/>.</summary>
    Cockpit,

    /// <summary>Third person around the last axle, or behind the trailer or the vehicle on a tow bar, to place the tail. Long vehicles and those that tow only, until the driver changes vehicle or gets out.</summary>
    Rear,
}

/// <summary>
/// SDL side of the player camera (<see cref="CameraMode.Player"/>): at the wheel, the chase or the
/// cockpit view, or the rear of a long vehicle (V); on foot, a first-person walker (WASD, Shift runs, C crouches, Space jumps, held
/// keeps jumping) that
/// can get into the vehicle it faces (E); C at the wheel gets out. One cursor state for all
/// views (<see cref="MouseLook"/>): Esc frees it, a click captures it again, and so does getting in, out or into another vehicle. Allocation-free per frame.
/// </summary>
public sealed unsafe class PlayerController
{
    /// <summary>Distance from the eye to a vehicle within which E gets in, meters.</summary>
    private const float CycleNearer = 2f; // m closer a bicycle may be seen from; twice that by default.
    private const float InteractionReach = 2.5f;

    private readonly MouseLook _mouse;
    private const float PickupLength = 7f; // m. Longer vehicles are seen from farther.
    private const float LongVehicle = 9f; // m. From there on, the rear has its own view.
    private const float TrailerShare = 0.25f; // Of a trailer's length, to step back once it is attached: it need not be seen whole.
    private const float SetbackTime = 0.4f; // s, about, to step back once a trailer is attached.

    private readonly ChaseCameraLogic _chase = new();
    private readonly CockpitCameraLogic _cockpit = new();
    private readonly InteractionPicker _picker = new() { Reach = InteractionReach };
    private readonly InteractionPicker _usePicker = new();
    private int _useVehicle = -1; // Whose interior the use picker looks at, in VehicleFleet.All.
    private MapSession _session;
    private Camera _chaseCamera = Camera.Create(Vector3.Zero, 0f, 0f);
    private Camera _cockpitCamera = Camera.Create(Vector3.Zero, 0f, 0f);
    private Camera _footCamera = Camera.Create(Vector3.Zero, 0f, 0f);
    private BoostView _boostView;
    private FallView _fall;
    private Camera _fallCamera;
    private FootCameraMotion _footMotion; // On the camera shown only: picking stays steady.
    private bool _setbackKnown; // False to step back at once: another vehicle, another view.
    private bool _jumpPressed;
    private bool _clicksArmed; // False until both mouse buttons are up: the click that captures the cursor, or picks in a menu, moves no bed.
    private bool _useArmed = true; // False from getting in with E until E is released: it would work a pump nearby.
    private bool _crouchArmed = true; // False from getting out with C until C is released.

    public PlayerController(SDL_Window* window, MapSession session)
    {
        _mouse = new MouseLook(window);
        _session = session;
        _chase.GroundHeight = session.Terrain.SampleHeight;
    }

    /// <summary>The view at the wheel. Kept from one vehicle to the next, but for <see cref="VehicleView.Rear"/>.</summary>
    public VehicleView View { get; private set; } = VehicleView.Chase;

    public bool OnFoot => _session.OnFoot;

    /// <summary>The view the player sees now.</summary>
    public Camera Camera => Tumbling ? _fallCamera : OnFoot ? _footMotion.Apply(_footCamera, ViewSettings.CameraMotion) : _boostView.Apply(View == VehicleView.Cockpit ? _cockpitCamera : _chaseCamera, ViewSettings.CameraMotion);

    /// <summary>Thrown off a two-wheeler, and not up yet: no key does anything.</summary>
    public bool Tumbling => _fall.Active && OnFoot;

    /// <summary>Seen from the driver's eyes, inside the vehicle.</summary>
    public bool InCockpit => !OnFoot && View == VehicleView.Cockpit;

    /// <inheritdoc cref="FreeCameraLogic.Captured"/>
    public bool Captured => _mouse.Captured;

    /// <inheritdoc cref="FreeCameraLogic.OwnsMouse"/>
    public bool OwnsMouse => _mouse.OwnsMouse;

    /// <summary>Vehicle (fleet index) the player would get into with E, on foot or from the fly camera; -1 when none.</summary>
    public int InteractionTarget => _picker.Target;

    /// <summary>What E does with the doors or the interior of <see cref="UseVehicle"/>, on foot; it goes before getting into <see cref="InteractionTarget"/>.</summary>
    public InteriorUse Use => OnFoot && UseVehicle?.Interior is { } interior ? interior.UseOf(_usePicker.Target) : default;

    /// <summary>The vehicle or trailer that <see cref="Use"/> is about; null for none.</summary>
    public Vehicle? UseVehicle => _useVehicle >= 0 ? _session.Fleet.All[_useVehicle] : null;

    /// <summary>The steps of whoever is on foot.</summary>
    public ref readonly FootCameraMotion FootMotion => ref _footMotion;

    private Vehicle Vehicle => _session.Fleet.Active;

    /// <summary>The vehicle it pulls on a tow bar; null for none.</summary>
    private Vehicle? OnBar => Vehicle.TowBar is { } bar && bar.Tow == Vehicle ? bar.Towed : null;

    private bool HasRearView => Vehicle.Trailer != null || OnBar != null || Vehicle.Definition.Chassis.Length >= LongVehicle;

    /// <summary>Follows another map: its vehicles, its player.</summary>
    public void Bind(MapSession session)
    {
        _fall.Cancel();
        _session = session;
        _chase.GroundHeight = session.Terrain.SampleHeight;
        LeaveRearView();
        _setbackKnown = false;
        _chase.Reset();
        _cockpit.Reset();
        _footMotion = default;
        ClearTargets();
        if (session.OnFoot)
        {
            _footCamera.Position = session.Pedestrian.InterpolatedEye(1f);
        }
    }

    /// <inheritdoc cref="MouseLook.Capture"/>
    public void Capture() => _mouse.Capture();

    /// <inheritdoc cref="MouseLook.ReleaseCursor"/>
    public void ReleaseCursor() => _mouse.ReleaseCursor();

    /// <summary>Another vehicle took the driver (Tab, reset): views start over behind and inside it.</summary>
    public void OnVehicleChanged()
    {
        LeaveRearView();
        _setbackKnown = false;
        _chase.Reset();
        _cockpit.Reset();
        _fall.Cancel();
    }

    /// <summary>The rear view is for one manoeuvre: it is asked for again each time.</summary>
    private void LeaveRearView() => View = View == VehicleView.Rear ? VehicleView.Chase : View;

    /// <param name="uiWantsMouse">True when the cursor is over the UI: presses and wheel are then ignored.</param>
    public void ProcessEvent(in SDL_Event e, bool uiWantsMouse)
    {
        _mouse.ProcessEvent(e, uiWantsMouse);
        if ((SDL_EventType)e.type == SDL_EventType.SDL_EVENT_MOUSE_WHEEL && !uiWantsMouse && !OnFoot && View != VehicleView.Cockpit)
        {
            _chase.Zoom(e.wheel.y);
        }
    }

    /// <summary>V: chase/cockpit/rear. C: get out; Shift+C: to the back, in a vehicle with an interior. E: use the door or fitting faced, else get into the target. Space: jump. Returns true when used.</summary>
    public bool HandleKey(SDL_Scancode key, SDL_Keymod mod)
    {
        switch (key)
        {
            case SDL_Scancode.SDL_SCANCODE_V when !OnFoot:
                View = View switch
                {
                    VehicleView.Chase => VehicleView.Cockpit,
                    VehicleView.Cockpit when HasRearView => VehicleView.Rear,
                    _ => VehicleView.Chase,
                };
                _cockpit.Reset();
                _setbackKnown = false;
                return true;
            case SDL_Scancode.SDL_SCANCODE_C when !OnFoot:
                if ((mod & SDL_Keymod.SDL_KMOD_SHIFT) == 0 || !GoToRear())
                {
                    ExitVehicle();
                }

                return true;
            case SDL_Scancode.SDL_SCANCODE_E when OnFoot && Use.Kind is InteriorUseKind.Door or InteriorUseKind.Furniture:
                if (!UseVehicle!.Interior!.Toggle(Use))
                {
                    _session.ClimbIntoBed(UseVehicle, Use);
                }

                return true;
            case SDL_Scancode.SDL_SCANCODE_E when OnFoot:
                if (!TryEnterTarget())
                {
                    return false;
                }

                Capture();
                return true;
            case SDL_Scancode.SDL_SCANCODE_SPACE when OnFoot:
                _jumpPressed = true;
                return true;
            default:
                return false;
        }
    }

    /// <summary>Picks what <paramref name="view"/> faces, for a camera that is not the walker's (fly).</summary>
    public void PickTarget(in Camera view)
    {
        ClearUse();
        _session.UpdateVehicleBoxes(); // Only kept up to date by the simulation while on foot.
        _picker.Update(view.Position, view.Forward, _session.VehicleBoxes, _session.VehicleBoxOwners);
    }

    /// <summary>Takes the wheel of <see cref="InteractionTarget"/>, or of the vehicle the player is inside when they face its seat. False when there is none.</summary>
    public bool TryEnterTarget()
    {
        var target = Use.Kind == InteriorUseKind.Wheel ? _useVehicle : InteractionTarget;
        if (target < 0)
        {
            return false;
        }

        _session.EnterVehicle(target);
        _useArmed = false;
        ClearTargets();
        OnVehicleChanged();
        return true;
    }

    /// <summary>Takes the wheel of the vehicle <paramref name="step"/> places further in the fleet, from another one or on foot. Captures the cursor.</summary>
    public void SwitchVehicle(int step)
    {
        _session.EnterVehicle(_session.Fleet.ActiveIndex + step);
        ClearTargets();
        OnVehicleChanged();
        Capture();
    }

    /// <summary>Gets out of the vehicle, facing the way it faces. Captures the cursor.</summary>
    public void ExitVehicle()
    {
        _session.ExitVehicle();
        StandUp(0f);
    }

    /// <summary>Thrown off a two-wheeler (<see cref="MapSession.TakeFall"/>): on foot already, where the fall ends. The view goes there by the ground, in their eyes.</summary>
    public void OnThrown()
    {
        const float Short = 0.5f; // m left before what stops them.
        var shown = _boostView.Apply(View == VehicleView.Cockpit ? _cockpitCamera : _chaseCamera, ViewSettings.CameraMotion);
        var bike = Vehicle;
        var position = bike.Body.Position;
        var rotation = bike.Body.Rotation;
        var eyes = position + Vector3.Transform(CyclePose.Sight(bike.Definition, bike.Posture, 0f).Eye, rotation);
        var way = bike.ThrownVelocity with { Y = 0f };
        var speed = way.Length();
        var ahead = Vector3.Normalize(speed > 1f ? way : (Vector3.Transform(-Vector3.UnitZ, rotation) with { Y = 1e-4f }));
        var slide = FallView.Slide(speed);
        if (slide > 0f && _session.Physics.CastRayStatic(eyes, ahead * (slide + Short), out var hit))
        {
            slide = MathF.Max((hit.Fraction * (slide + Short)) - Short, 0f);
        }

        var feet = eyes + (ahead * slide);
        _session.PlaceOnFoot(feet with { Y = _session.Terrain.SampleHeight(feet.X, feet.Z) });
        StandUp(0f);
        ClearTargets();
        _footCamera.Yaw = MathF.Atan2(-ahead.X, -ahead.Z);
        _fall.Start(eyes, _footCamera.Yaw, bike.ThrownVelocity.Length(), Vector3.Transform(Vector3.UnitX, rotation).Y > 0f ? -1f : 1f, shown);
        _fallCamera = shown;
    }

    /// <summary>Leaves the wheel for the room behind it, facing it. Captures the cursor. False when the vehicle has none.</summary>
    public bool GoToRear() => StandIn(Vehicle);

    /// <summary>On foot in the room of a vehicle or a trailer, facing its rear. Captures the cursor. False when it has none.</summary>
    public bool StandIn(Vehicle vehicle)
    {
        if (!_session.StandIn(vehicle))
        {
            return false;
        }

        StandUp(MathF.PI);
        return true;
    }

    /// <summary>Now on foot, looking <paramref name="turn"/> radians away from where the vehicle faces.</summary>
    private void StandUp(float turn)
    {
        var forward = Vector3.Transform(-Vector3.UnitZ, Vehicle.Body.Rotation);
        _footCamera.Yaw = MathF.Atan2(-forward.X, -forward.Z) + turn;
        _footCamera.Pitch = 0f;
        _footCamera.Roll = 0f;
        _footCamera.Position = _session.Pedestrian.InterpolatedEye(1f);
        _footMotion = default;
        _crouchArmed = false;
        ClearTargets();
        Capture();
    }

    /// <summary>Puts the player on foot where <paramref name="view"/> is (eyes there), looking the same way: they fall from there.</summary>
    public void DropAt(in Camera view)
    {
        var pedestrian = _session.Pedestrian;
        _session.PlaceOnFoot(view.Position - new Vector3(0f, pedestrian.Settings.Height - pedestrian.Settings.EyeBelowTop, 0f));
        _footCamera = view;
        _footCamera.Roll = 0f;
        _footMotion = default;
        ClearTargets();
    }

    private void ClearTargets()
    {
        _picker.Clear();
        ClearUse();
    }

    private void ClearUse()
    {
        _usePicker.Clear();
        _useVehicle = -1;
    }

    /// <summary>From inside, anything about the view's axis; from outside, only a door pointed at: the rest of the body is for getting in.</summary>
    private void PickUse(in Camera eye)
    {
        var inside = _session.Inside;
        if (inside >= 0)
        {
            PickUseOf(inside, inside: true, eye);
            return;
        }

        // One does not get into a trailer: its door is looked for by itself, whatever vehicle stands by.
        if (!PickUseOf(_picker.Target, inside: false, eye) && _session.RoomyTrailerNear(eye.Position, InteractionReach) is >= 0 and var trailer)
        {
            PickUseOf(trailer, inside: false, eye);
        }
    }

    /// <summary>Returns whether something is faced there.</summary>
    /// <param name="vehicle">Index in <see cref="VehicleFleet.All"/>, -1 for none.</param>
    private bool PickUseOf(int vehicle, bool inside, in Camera eye)
    {
        const float InsideReach = 2.2f; // To the wheel from behind the seats.
        const float InsideCone = 14f * MathF.PI / 180f;
        const float OutsideCone = 2f * MathF.PI / 180f;
        if (vehicle != _useVehicle)
        {
            _usePicker.Clear();
        }

        _useVehicle = vehicle;
        _usePicker.Reach = inside ? InsideReach : InteractionReach;
        _usePicker.ConeHalfAngle = inside ? InsideCone : OutsideCone;
        var targets = _session.InteriorTargets(vehicle, eye.Position, out var owners, out var background);
        return _usePicker.Update(eye.Position, eye.Forward, targets, owners, background) >= 0;
    }

    /// <summary>
    /// Before the simulation steps: driving keys into the vehicle, or on foot mouse look and walking
    /// keys into the pedestrian; the use key (E, held). <paramref name="keyboardFree"/> false (a text field has focus) reads no key.
    /// </summary>
    /// <param name="clicksFree">False when clicks are for a menu.</param>
    public void ReadInput(bool keyboardFree, bool clicksFree)
    {
        var useHeld = SDL_GetKeyboardState(null)[(int)SDL_Scancode.SDL_SCANCODE_E];
        _useArmed |= !useHeld;
        _session.UseHeld = keyboardFree && useHeld && _useArmed;
        if (!OnFoot)
        {
            var controls = keyboardFree ? VehicleInput.Read(Vehicle.IsCycle) : VehicleControls.None;
            controls.Aims = true;
            controls.Aim = -(View == VehicleView.Cockpit ? _cockpitCamera : _chaseCamera).Yaw;
            if (View == VehicleView.Cockpit && Vehicle.Turret is { Definition: { CarriesBody: true, Mode: TurretMode.View } })
            {
                // The driver turns with the cab: it goes as far round as they turn their head, not after a view that it takes along.
                var ahead = Vector3.Transform(-Vector3.UnitZ, Vehicle.Body.Rotation);
                controls.Aim = MathF.Atan2(ahead.X, -ahead.Z) - _cockpit.HeadYaw;
            }

            if (Vehicle.Turret is { Working: true }) // Left and right turn it, not the vehicle.
            {
                (controls.Swing, controls.Steer) = (controls.Steer, 0f);
            }

            controls.Tip = ReadTip(clicksFree);
            Vehicle.Controls = controls;
            return;
        }

        var pedestrian = _session.Pedestrian;
        if (Tumbling)
        {
            _mouse.TakeLook();
            _jumpPressed = false;
            pedestrian.Input = default;
            return;
        }

        FreeCameraLogic.ApplyLook(ref _footCamera, _mouse.TakeLook());
        if (!keyboardFree)
        {
            pedestrian.Input = new PedestrianInput(Vector2.Zero, _footCamera.Yaw, Run: false, Crouch: false);
            _jumpPressed = false;
            return;
        }

        var keys = SDL_GetKeyboardState(null);
        var crouchHeld = keys[(int)SDL_Scancode.SDL_SCANCODE_C];
        _crouchArmed |= !crouchHeld;
        var move = new Vector2(
            Axis(keys, SDL_Scancode.SDL_SCANCODE_D, SDL_Scancode.SDL_SCANCODE_A) + Axis(keys, SDL_Scancode.SDL_SCANCODE_RIGHT, SDL_Scancode.SDL_SCANCODE_LEFT),
            Axis(keys, SDL_Scancode.SDL_SCANCODE_W, SDL_Scancode.SDL_SCANCODE_S) + Axis(keys, SDL_Scancode.SDL_SCANCODE_UP, SDL_Scancode.SDL_SCANCODE_DOWN));
        var run = keys[(int)SDL_Scancode.SDL_SCANCODE_LSHIFT] || keys[(int)SDL_Scancode.SDL_SCANCODE_RSHIFT];
        var jumpHeld = keys[(int)SDL_Scancode.SDL_SCANCODE_SPACE];
        pedestrian.Input = new PedestrianInput(move, _footCamera.Yaw, run, crouchHeld && _crouchArmed, jumpHeld);
        if (_jumpPressed)
        {
            pedestrian.RequestJump();
            _jumpPressed = false;
        }
    }

    /// <summary>The mouse buttons, held, while the cursor is captured: left raises a bed, right lowers it.</summary>
    private float ReadTip(bool clicksFree)
    {
        var buttons = SDL_GetMouseState(null, null);
        var left = (buttons & SDL_MouseButtonFlags.SDL_BUTTON_LMASK) != 0;
        var right = (buttons & SDL_MouseButtonFlags.SDL_BUTTON_RMASK) != 0;
        _clicksArmed = clicksFree && Captured && (_clicksArmed || (!left && !right));
        return _clicksArmed ? (left ? 1f : 0f) - (right ? 1f : 0f) : 0f;
    }

    /// <summary>Not the shown camera: nobody drives or walks, and pending mouse look is dropped.</summary>
    public void ClearInput()
    {
        Vehicle.Controls = VehicleControls.None;
        _session.Pedestrian.Input = default;
        _session.UseHeld = false;
        _jumpPressed = false;
        _clicksArmed = false;
        _mouse.TakeLook();
    }

    /// <summary>
    /// After the simulation steps: every view follows its subject, posed between the last two steps
    /// (<paramref name="alpha"/>). The chase view always follows the active vehicle, so it is ready
    /// when coming back. On foot, picks the interaction target.
    /// </summary>
    public void UpdateCameras(float alpha, float dt, bool shown)
    {
        var look = shown && !OnFoot ? _mouse.TakeLook() : Vector2.Zero;
        if (Tumbling)
        {
            _fall.Update(dt);
            var standing = _footCamera;
            standing.Position = _session.Pedestrian.InterpolatedEye(alpha);
            _fallCamera = _fall.View(standing, _session.Terrain.SampleHeight(standing.Position.X, standing.Position.Z));
            if (Tumbling)
            {
                return;
            }
        }

        Vehicle.InterpolateBody(alpha, out var position, out var rotation);
        if (View != VehicleView.Cockpit && look != Vector2.Zero)
        {
            _chase.Orbit(look);
        }

        if (!HasRearView)
        {
            LeaveRearView(); // Its trailer is gone.
        }

        _boostView.Update(OnFoot ? 0f : BoostView.Widening(Vehicle.Sprinting, Vehicle.Boost, Vehicle.IsMotorcycle ? Vehicle.ForwardSpeed : 0f), dt);
        var target = position;
        var facing = rotation;
        var least = Vehicle.IsCycle ? -CycleNearer : MathF.Max(Vehicle.Definition.Chassis.Length - PickupLength, 0f);
        var setback = Vehicle.IsCycle ? 2f * least : least + (Vehicle.Trailer is { } towed ? TrailerShare * towed.Definition.Trailer!.OverallLength(towed.Definition.Chassis)
            : OnBar is { } pulled ? TrailerShare * pulled.Definition.Chassis.Length : 0f);
        if (View == VehicleView.Rear)
        {
            var tailFirst = OnBar != null && Vehicle.TowBar!.End == VehicleSide.Rear; // Its nose is then the far end.
            var last = (OnBar is { } onBar ? (tailFirst ? onBar : onBar.Trailer ?? onBar) : Vehicle.Trailer) ?? Vehicle;
            last.InterpolateBody(alpha, out target, out facing);
            var c = last.Definition.Chassis;
            var axle = last.Definition.Axles[tailFirst ? 0 : ^1].Forward;
            target += Vector3.Transform(new Vector3(0f, 0f, -axle), facing);
            var end = tailFirst ? c.BodyForward + (c.Length * 0.5f) - axle : axle - c.BodyForward + (c.Length * 0.5f);
            setback = least = MathF.Max(end, 0f); // Its overhang.
            facing = tailFirst ? facing * Quaternion.CreateFromAxisAngle(Vector3.UnitY, MathF.PI) : facing;
            Avoid(last, alpha, over: false);
            if (last != Vehicle)
            {
                Avoid(Vehicle, alpha, over: false);
            }
        }
        else if ((Vehicle.Trailer ?? OnBar) is { } behind)
        {
            Avoid(behind, alpha, over: true);
        }

        _chase.LeastSetback = least;

        _chase.Setback = _setbackKnown ? float.Lerp(setback, _chase.Setback, MathF.Exp(-dt / SetbackTime)) : setback;
        _setbackKnown = true;
        _chase.Update(ref _chaseCamera, target, Vector3.Transform(-Vector3.UnitZ, facing), Vehicle.ForwardSpeed, dt);
        if (!OnFoot && View == VehicleView.Cockpit)
        {
            _cockpit.Look(look);
            var definition = Vehicle.Definition;
            var (neck, eye) = Vehicle.IsCycle ? CyclePose.Sight(definition, Vehicle.Posture, Vehicle.InterpolateCranks(alpha)) : (definition.Driver.NeckPivot, definition.Driver.EyePosition);
            var head = new HeadMount(neck, eye, definition.Chassis.CabOffset - definition.CabHalfWidth, Vehicle.IsCycle ? CyclePose.SightTilt : 0f);
            Vehicle.InterpolateBodywork(alpha, out position, out rotation); // On a turntable, turns with it.
            _cockpit.Update(ref _cockpitCamera, head, position, rotation, Vehicle.ForwardSpeed, dt);
        }

        if (OnFoot)
        {
            _footCamera.Yaw += _session.TakeCarriedYaw();
            _footCamera.Position = _session.Pedestrian.InterpolatedEye(alpha);
            _footMotion.Update(_session.Pedestrian.Velocity, _session.Pedestrian.Grounded, dt);
            _picker.Update(_footCamera.Position, _footCamera.Forward, _session.VehicleBoxes, _session.VehicleBoxOwners);
            PickUse(_footCamera);
            if (_session.Inside >= 0)
            {
                _picker.Clear(); // Its walls are all around.
            }
        }
        else if (shown)
        {
            ClearTargets();
        }
    }

    private void Avoid(Vehicle vehicle, float alpha, bool over)
    {
        vehicle.InterpolateBody(alpha, out var position, out var rotation);
        var c = vehicle.Definition.Chassis;
        var half = new Vector3(c.Width, vehicle.LoadedHeight, c.Length) * 0.5f; // Down to the ground.
        _chase.Avoid(position + Vector3.Transform(new Vector3(0f, half.Y, -c.BodyForward), rotation), rotation, half, over);
    }

    /// <summary>
    /// Where to show the prompt of <see cref="InteractionTarget"/>: the centre of its body, fixed on it
    /// whatever the player does, and seen from any side.
    /// </summary>
    public bool TryGetPromptAnchor(out Vector3 anchor)
    {
        var target = InteractionTarget;
        if (target < 0)
        {
            anchor = default;
            return false;
        }

        anchor = _session.VehicleAnchor(target);
        return true;
    }

    private static float Axis(SDLBool* keys, SDL_Scancode positive, SDL_Scancode negative) =>
        (keys[(int)positive] ? 1f : 0f) - (keys[(int)negative] ? 1f : 0f);
}

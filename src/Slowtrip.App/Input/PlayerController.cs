using System.Numerics;
using SDL;
using Slowtrip.Gameplay.Characters;
using Slowtrip.Gameplay.Interaction;
using Slowtrip.Input;
using Slowtrip.Render;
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

    /// <summary>Third person around the last axle, or behind the trailer, to place the tail. Long vehicles and those with a trailer only, until the driver changes vehicle or gets out.</summary>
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
    private const float InteractionReach = 2.5f;

    private readonly MouseLook _mouse;
    private const float PickupLength = 7f; // m. Longer vehicles are seen from farther.
    private const float LongVehicle = 9f; // m. From there on, the rear has its own view.
    private const float TrailerShare = 0.25f; // Of a trailer's length, to step back once it is attached: it need not be seen whole.
    private const float SetbackTime = 0.4f; // s, about, to step back once a trailer is attached.

    private readonly ChaseCameraLogic _chase = new();
    private readonly CockpitCameraLogic _cockpit = new();
    private readonly InteractionPicker _picker = new() { Reach = InteractionReach };
    private MapSession _session;
    private Camera _chaseCamera = Camera.Create(Vector3.Zero, 0f, 0f);
    private Camera _cockpitCamera = Camera.Create(Vector3.Zero, 0f, 0f);
    private Camera _footCamera = Camera.Create(Vector3.Zero, 0f, 0f);
    private bool _setbackKnown; // False to step back at once: another vehicle, another view.
    private bool _jumpPressed;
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
    public Camera Camera => OnFoot ? _footCamera : View == VehicleView.Cockpit ? _cockpitCamera : _chaseCamera;

    /// <summary>Seen from the driver's eyes, inside the vehicle.</summary>
    public bool InCockpit => !OnFoot && View == VehicleView.Cockpit;

    /// <inheritdoc cref="FreeCameraLogic.Captured"/>
    public bool Captured => _mouse.Captured;

    /// <inheritdoc cref="FreeCameraLogic.OwnsMouse"/>
    public bool OwnsMouse => _mouse.OwnsMouse;

    /// <summary>Vehicle (fleet index) the player would get into with E, on foot or from the fly camera; -1 when none.</summary>
    public int InteractionTarget => _picker.Target;

    private Vehicle Vehicle => _session.Fleet.Active;

    private bool HasRearView => Vehicle.Trailer != null || Vehicle.Definition.Chassis.Length >= LongVehicle;

    /// <summary>Follows another map: its vehicles, its player.</summary>
    public void Bind(MapSession session)
    {
        _session = session;
        _chase.GroundHeight = session.Terrain.SampleHeight;
        LeaveRearView();
        _setbackKnown = false;
        _chase.Reset();
        _cockpit.Reset();
        _picker.Clear();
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

    /// <summary>V: chase/cockpit/rear. C: get out. E: get into the target. Space: jump. Returns true when used.</summary>
    public bool HandleKey(SDL_Scancode key)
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
                ExitVehicle();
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
        _session.UpdateVehicleBoxes(); // Only kept up to date by the simulation while on foot.
        _picker.Update(view.Position, view.Forward, _session.VehicleBoxes, _session.VehicleBoxOwners);
    }

    /// <summary>Takes the wheel of <see cref="InteractionTarget"/>. False when there is none.</summary>
    public bool TryEnterTarget()
    {
        if (InteractionTarget < 0)
        {
            return false;
        }

        _session.EnterVehicle(InteractionTarget);
        _useArmed = false;
        _picker.Clear();
        OnVehicleChanged();
        return true;
    }

    /// <summary>Takes the wheel of the vehicle <paramref name="step"/> places further in the fleet, from another one or on foot. Captures the cursor.</summary>
    public void SwitchVehicle(int step)
    {
        _session.EnterVehicle(_session.Fleet.ActiveIndex + step);
        _picker.Clear();
        OnVehicleChanged();
        Capture();
    }

    /// <summary>Gets out of the vehicle, facing the way it faces. Captures the cursor.</summary>
    public void ExitVehicle()
    {
        var forward = Vector3.Transform(-Vector3.UnitZ, Vehicle.Body.Rotation);
        _session.ExitVehicle();
        _footCamera.Yaw = MathF.Atan2(-forward.X, -forward.Z);
        _footCamera.Pitch = 0f;
        _footCamera.Roll = 0f;
        _footCamera.Position = _session.Pedestrian.InterpolatedEye(1f);
        _crouchArmed = false;
        _picker.Clear();
        Capture();
    }

    /// <summary>Puts the player on foot where <paramref name="view"/> is (eyes there), looking the same way: they fall from there.</summary>
    public void DropAt(in Camera view)
    {
        var pedestrian = _session.Pedestrian;
        _session.PlaceOnFoot(view.Position - new Vector3(0f, pedestrian.Settings.Height - pedestrian.Settings.EyeBelowTop, 0f));
        _footCamera = view;
        _footCamera.Roll = 0f;
        _picker.Clear();
    }

    /// <summary>
    /// Before the simulation steps: driving keys into the vehicle, or on foot mouse look and walking
    /// keys into the pedestrian; the use key (E, held). <paramref name="keyboardFree"/> false (a text field has focus) reads no key.
    /// </summary>
    public void ReadInput(bool keyboardFree)
    {
        var useHeld = SDL_GetKeyboardState(null)[(int)SDL_Scancode.SDL_SCANCODE_E];
        _useArmed |= !useHeld;
        _session.UseHeld = keyboardFree && useHeld && _useArmed;
        if (!OnFoot)
        {
            Vehicle.Controls = keyboardFree ? VehicleInput.Read() : VehicleControls.None;
            return;
        }

        FreeCameraLogic.ApplyLook(ref _footCamera, _mouse.TakeLook());
        var pedestrian = _session.Pedestrian;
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

    /// <summary>Not the shown camera: nobody drives or walks, and pending mouse look is dropped.</summary>
    public void ClearInput()
    {
        Vehicle.Controls = VehicleControls.None;
        _session.Pedestrian.Input = default;
        _session.UseHeld = false;
        _jumpPressed = false;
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
        Vehicle.InterpolateBody(alpha, out var position, out var rotation);
        if (View != VehicleView.Cockpit && look != Vector2.Zero)
        {
            _chase.Orbit(look);
        }

        if (!HasRearView)
        {
            LeaveRearView(); // Its trailer is gone.
        }

        var target = position;
        var facing = rotation;
        var least = MathF.Max(Vehicle.Definition.Chassis.Length - PickupLength, 0f);
        var setback = least + (Vehicle.Trailer is { } towed ? TrailerShare * towed.Definition.Trailer!.OverallLength(towed.Definition.Chassis) : 0f);
        if (View == VehicleView.Rear)
        {
            var last = Vehicle.Trailer ?? Vehicle;
            last.InterpolateBody(alpha, out target, out facing);
            target += Vector3.Transform(new Vector3(0f, 0f, -last.Definition.Axles[^1].Forward), facing);
            setback = least = MathF.Max(last.Definition.Axles[^1].Forward - last.Definition.Chassis.BodyForward + (last.Definition.Chassis.Length * 0.5f), 0f); // Its overhang.
            Avoid(last, alpha, over: false);
            if (last != Vehicle)
            {
                Avoid(Vehicle, alpha, over: false);
            }
        }
        else if (Vehicle.Trailer is { } behind)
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
            var head = new HeadMount(definition.Driver.NeckPivot, definition.Driver.EyePosition, -definition.CabHalfWidth);
            _cockpit.Update(ref _cockpitCamera, head, position, rotation, Vehicle.ForwardSpeed, dt);
        }

        if (OnFoot)
        {
            _footCamera.Position = _session.Pedestrian.InterpolatedEye(alpha);
            _picker.Update(_footCamera.Position, _footCamera.Forward, _session.VehicleBoxes, _session.VehicleBoxOwners);
        }
        else if (shown)
        {
            _picker.Clear();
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

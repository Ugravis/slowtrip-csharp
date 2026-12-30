using System.Numerics;
using Hexa.NET.ImGui;
using SDL;
using Slowtrip.App.Gui;
using Slowtrip.App.Input;
using Slowtrip.Render.Props;
using Slowtrip.Vehicles.Definitions;
using Slowtrip.Vehicles.Interiors;
using Slowtrip.Vehicles.Simulation;
using static SDL.SDL3;

namespace Slowtrip.App;

/// <summary>Quick menu (X held): what it offers in each situation, and what its options do.</summary>
public sealed unsafe partial class GameWorld
{
    private readonly QuickMenu _quickMenu = new();

    /// <summary>True while the quick menu takes the mouse and Escape.</summary>
    public bool QuickMenuOpen => _quickMenu.IsOpen;

    /// <summary>X opens the menu (not over the map view); while open, it goes first. False: the event is for the game.</summary>
    private bool HandleQuickMenuEvent(in SDL_Event e)
    {
        if (!_quickMenu.IsOpen)
        {
            var pressed = (SDL_EventType)e.type == SDL_EventType.SDL_EVENT_KEY_DOWN && !e.key.repeat && e.key.scancode == SDL_Scancode.SDL_SCANCODE_X
                && (e.key.mod & (SDL_Keymod.SDL_KMOD_GUI | SDL_Keymod.SDL_KMOD_CTRL)) == 0;
            if (!pressed || _cameraMode == CameraMode.Map || ImGui.GetIO().WantCaptureKeyboard)
            {
                return false;
            }

            OpenQuickMenu();
            return true;
        }

        var handled = _quickMenu.ProcessEvent(e, CursorCaptured, out var command);
        if (command.Run is { } action)
        {
            RunQuickAction(action);
        }

        if (command.Pressure is { } pressure && _active.Fleet.Driving)
        {
            ActiveVehicle.TirePressureTarget = pressure;
        }

        if (!_quickMenu.IsOpen && !CursorCaptured)
        {
            float x, y;
            SDL_GetMouseState(&x, &y);
            ImGui.GetIO().AddMousePosEvent(x, y); // The UI did not see the mouse move meanwhile.
        }

        return handled;
    }

    private void OpenQuickMenu()
    {
        Vector2 cursor;
        if (CursorCaptured)
        {
            cursor = ImGui.GetIO().DisplaySize * 0.5f;
        }
        else
        {
            if (CameraOwnsMouse)
            {
                _player.ReleaseCursor(); // Ends a drag under way.
                _cameraController.ReleaseCursor();
            }

            // The OS cursor, where it is: never moved, whatever SDL last heard of it.
            int left, top;
            SDL_GetGlobalMouseState(&cursor.X, &cursor.Y);
            SDL_GetWindowPosition(_gpu.Window, &left, &top);
            cursor -= new Vector2(left, top);
        }

        _quickMenu.Open(cursor);
    }

    private void DrawQuickMenu()
    {
        if (_keepQuickMenuOpen && !_quickMenu.IsOpen)
        {
            OpenQuickMenu();
        }

        if (!_quickMenu.IsOpen)
        {
            return;
        }

        var io = ImGui.GetIO();
        var pixels = io.DisplaySize * io.DisplayFramebufferScale;
        var backdrop = _frameRenderer.RequestBlurredBackdrop((uint)MathF.Round(pixels.X), (uint)MathF.Round(pixels.Y), QuickMenu.GlassBlur);
        _quickMenu.Draw(QuickMenuOptions(), backdrop, CursorCaptured);
    }

    /// <summary>At the wheel: the vehicle's own options. On foot or flying: the hotbar's items, getting in, flying, changing vehicle.</summary>
    private QuickMenuContent QuickMenuOptions()
    {
        var content = default(QuickMenuContent);
        if (_cameraMode == CameraMode.Player && !_active.OnFoot)
        {
            AddVehicleOptions(ref content);
            return content;
        }

        var use = _cameraMode == CameraMode.Player ? _player.Use : default;
        if (use.Kind is InteriorUseKind.Door or InteriorUseKind.Furniture)
        {
            content.Add(QuickAction.Use);
            content.UseLabel = UseText(_player.UseVehicle!, use);
        }

        if (_player.InteractionTarget >= 0 || use.Kind == InteriorUseKind.Wheel)
        {
            content.Add(QuickAction.GetIn);
        }

        content.Add(QuickAction.Flashlight, Held == HeldItem.Flashlight);
        AddTowBarOptions(ref content);
        if (_cameraMode == CameraMode.Fly)
        {
            content.Add(QuickAction.DropHere);
            content.Add(QuickAction.BackToPlayer);
            if (!_active.OnFoot)
            {
                content.Add(QuickAction.NextVehicle);
            }
        }
        else
        {
            AddDeckOptions(ref content);
            content.Add(QuickAction.Fly);
            content.Add(QuickAction.NextVehicle);
        }

        return content;
    }

    private void AddTowBarOptions(ref QuickMenuContent content)
    {
        var bar = _towBarAiming ? null : TowBarInCharge;
        content.Add(QuickAction.TowBar, _towBarAiming || bar != null);
        if (AtTheWheel && OthersBraked is { } braked) // On foot, Shift+P only.
        {
            content.Add(QuickAction.OtherHandbrake, braked);
        }
    }

    private void AddDeckOptions(ref QuickMenuContent content)
    {
        if (DeckInReach is not { } deck)
        {
            return;
        }

        if (_active.Fleet.CanMoveRamps(deck))
        {
            content.Add(QuickAction.Ramps, RampsAreDown(deck));
        }

        if (_active.Fleet.CanMoveNeckRamps(deck))
        {
            content.Add(QuickAction.NeckRamps, deck.NeckRampsFolded);
        }

        if (_active.Fleet.CanToggleStraps(deck))
        {
            content.Add(QuickAction.Straps, WouldUnstrap(deck));
        }
    }

    /// <summary>What E could do here: every action a prompt offers is in the menu too.</summary>
    private void AddStationOptions(ref QuickMenuContent content)
    {
        if (_active.InteractableFor(VehicleAction.Refuel) >= 0)
        {
            content.Add(QuickAction.Refuel, _active.Refuelling);
        }

        if (_active.InteractableFor(VehicleAction.Repair) >= 0)
        {
            content.Add(QuickAction.Repair);
        }

        if (_active.InteractableFor(VehicleAction.LoadCargo) >= 0 && SlowEnoughToLoad)
        {
            content.Add(QuickAction.Cargo);
        }
    }

    private void AddVehicleOptions(ref QuickMenuContent content)
    {
        var vehicle = ActiveVehicle;
        var fitted = vehicle.Definition.Driveline;
        if (fitted.FourWheelDrive)
        {
            content.Add(QuickAction.FourWheelDrive, vehicle.FourWheelDrive);
        }

        if (fitted.DiffLocks)
        {
            content.Add(QuickAction.DiffLock, vehicle.DiffLocked);
        }

        if (fitted.LowRangeRatio > 0f)
        {
            content.Add(QuickAction.LowRange, vehicle.LowRangeRequested, vehicle.LowRangePending);
        }

        if (fitted.RearSteer != null)
        {
            content.Add(QuickAction.RearSteer, vehicle.RearSteer);
        }

        if (vehicle.Turret is { } turret)
        {
            var works = turret.Definition.Mode == TurretMode.Work;
            content.Add(works ? QuickAction.WorkMode : QuickAction.TurretLock, works ? turret.Working : turret.Locked);
        }

        if (vehicle.BogieTracks is { } tracks && (vehicle.CanFitTracks || tracks.Moving)) // Standing only.
        {
            content.Add(QuickAction.BogieTracks, tracks.Wanted, tracks.Moving);
        }

        var fleet = _active.Fleet;
        if (fleet.CanDetachTrailer || fleet.TrailerInReach != null)
        {
            content.Add(QuickAction.Trailer, vehicle.Trailer != null);
        }

        AddDeckOptions(ref content);
        AddStationOptions(ref content);
        if (vehicle.Interior != null)
        {
            content.Add(QuickAction.ToRear);
        }

        if (vehicle.Definition.HasEngine)
        {
            content.Add(QuickAction.Engine, vehicle.EngineRunning || vehicle.Cranking);
        }

        content.Add(QuickAction.Handbrake, vehicle.HandbrakeEngaged);
        content.Add(QuickAction.Headlights, vehicle.HeadlightsOn);
        if (vehicle.Definition.Lights.Beacon != null)
        {
            content.Add(QuickAction.Beacon, vehicle.BeaconOn);
        }

        if (OwnWinches.Length > 0)
        {
            content.Add(QuickAction.Winch, _winchPanel.IsOpen);
        }

        if (!vehicle.IsCycle)
        {
            AddTowBarOptions(ref content);
        }

        content.Add(QuickAction.View);
        content.Add(QuickAction.Recover);
        content.Add(QuickAction.Exit);
        content.Add(QuickAction.Fly);
        content.Add(QuickAction.NextVehicle);

        if (vehicle.IsTracked)
        {
            return; // No tires.
        }

        var pressures = vehicle.Definition.Tire.Pressure;
        content.SetTires(pressures, vehicle.TirePressure, vehicle.TirePressureTarget);
        for (var i = 0; i < QuickActions.PresetCount; i++)
        {
            var active = MathF.Abs(vehicle.TirePressureTarget - pressures.Of((TirePressurePreset)i)) < 0.01f;
            content.Add(QuickActions.FirstPreset + i, active);
        }
    }

    /// <summary>Options act like their keys, so both follow the same rules.</summary>
    private void RunQuickAction(QuickAction action)
    {
        if (action >= QuickActions.FirstPreset)
        {
            if (_active.Fleet.Driving)
            {
                ActiveVehicle.TirePressureTarget = ActiveVehicle.Definition.Tire.Pressure.Of((TirePressurePreset)(action - QuickActions.FirstPreset));
            }
        }
        else if (action is QuickAction.WorkMode or QuickAction.TurretLock)
        {
            ActiveVehicle.Turret?.Toggle(); // Not its key, that may choose what E does.
        }
        else if (action == QuickAction.Beacon)
        {
            ActiveVehicle.ToggleBeacon();
        }
        else if (action == QuickAction.Winch)
        {
            ToggleWinches();
        }
        else if (action == QuickAction.TowBar)
        {
            ToggleTowBar();
        }
        else if (action == QuickAction.OtherHandbrake)
        {
            ToggleOtherHandbrakes();
        }
        else if (action == QuickAction.GetIn && _cameraMode == CameraMode.Player)
        {
            if (_player.TryEnterTarget()) // Not E, that a door faced would take.
            {
                _player.Capture();
            }
        }
        else if (action == QuickAction.Refuel)
        {
            _active.StartRefuelling();
        }
        else if (action == QuickAction.Repair)
        {
            _active.RepairNow();
        }
        else if (action == QuickAction.Cargo)
        {
            ToggleCargo();
        }
        else if (action == QuickAction.NeckRamps)
        {
            ToggleNeckRamps();
        }
        else
        {
            HandleGameKey(QuickActions.Key(action, out _), action is QuickAction.BackToPlayer or QuickAction.ToRear ? SDL_Keymod.SDL_KMOD_LSHIFT : SDL_Keymod.SDL_KMOD_NONE);
        }
    }
}

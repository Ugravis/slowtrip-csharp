using System.Numerics;
using Hexa.NET.ImGui;
using SDL;
using Slowtrip.App.Gui;
using Slowtrip.App.Input;
using Slowtrip.Input;
using Slowtrip.Render;
using Slowtrip.Render.Vehicles;
using Slowtrip.Sim.Courses;
using Slowtrip.Vehicles.Simulation;
using Slowtrip.Vehicles.Winching;
using static SDL.SDL3;

namespace Slowtrip.App;

/// <summary>Winches of the driven vehicle and its trailer (T): panel, choice of an anchor in the scene, commands.</summary>
public sealed unsafe partial class GameWorld
{
    private const int MaxHooked = 4; // Cards that fit side by side.

    private readonly WinchPanelLogic _winchPanel = new();
    private readonly WinchPanelLogic _hookedPanel = new(); // Winches of others hooked to the driven vehicle.
    private readonly Winch[] _hooked = new Winch[MaxHooked];
    private readonly AnchorSelector _anchorSelector = new();
    private readonly CableRenderer _cables;
    private Vehicle? _winchVehicle; // The panel is about this one: closed when another is driven.
    private WinchCommand _winchHeld; // Panel button held, as of the last frame drawn.
    private int _hookedCount;
    private WinchCommand _hookedHeld; // As _winchHeld, on the other panel.
    private WinchTarget _hoveredAnchor; // As of the last frame drawn.
    private bool _winchFreedCursor; // The panel took the cursor from the camera: given back when it closes.

    private bool _winchWantsCursor; // Opened from the quick menu: takes the cursor once that one is closed.

    private readonly Winch[] _ownWinches = new Winch[MaxHooked];

    /// <summary>The driven vehicle's winches, then those of the trailer it tows: worked the same.</summary>
    private ReadOnlySpan<Winch> OwnWinches
    {
        get
        {
            var own = ActiveVehicle.Winches;
            var towed = ActiveVehicle.Trailer is { } trailer ? trailer.Winches : default;
            if (towed.IsEmpty)
            {
                return own;
            }

            own.CopyTo(_ownWinches);
            towed.CopyTo(_ownWinches.AsSpan(own.Length));
            return _ownWinches.AsSpan(0, own.Length + towed.Length);
        }
    }

    private bool AtTheWheel => _cameraMode == CameraMode.Player && !_active.OnFoot;

    /// <summary>
    /// T: opens the panel, unhooks, closes; without a winch, unhooks those others have on the vehicle. Shift+T: which
    /// winches the commands act on.
    /// </summary>
    private void HandleWinchKey(bool shift)
    {
        SyncWinchPanel();
        if (AtTheWheel && OwnWinches.Length == 0)
        {
            HandleHookedToggle(shift);
            return;
        }

        if (shift && _winchPanel.IsOpen)
        {
            _winchPanel.Cycle();
            return;
        }

        switch (_winchPanel.Toggle())
        {
            case WinchPanelAction.Opened:
                _winchWantsCursor = true;
                FreeCursorForWinch();
                break;
            case WinchPanelAction.Detach:
                DetachWinches(_winchPanel.ToDetach);
                break;
            case WinchPanelAction.Closed:
                DetachWinches(_winchPanel.ToDetach);
                OnWinchPanelClosed();
                break;
        }
    }

    /// <summary>Quick menu: opens the panel, or unhooks every winch of the vehicle and closes it.</summary>
    private void ToggleWinches()
    {
        SyncWinchPanel();
        if (!_winchPanel.IsOpen)
        {
            HandleWinchKey(shift: false);
            return;
        }

        DetachWinches(uint.MaxValue);
        CloseWinchPanel();
    }

    /// <summary>Not under the quick menu: its pointer would jump.</summary>
    private void FreeCursorForWinch()
    {
        if (_winchWantsCursor && _winchPanel.IsOpen && !_quickMenu.IsOpen)
        {
            _winchWantsCursor = false;
            _winchFreedCursor = _player.Captured;
            _player.ReleaseCursor();
        }
    }

    private void DetachWinches(uint winches)
    {
        var own = OwnWinches;
        for (var i = 0; i < own.Length; i++)
        {
            if ((winches & (1u << i)) != 0)
            {
                own[i].Detach();
            }
        }
    }

    /// <summary>The other panel's T or Shift+T. It stays as long as there are cables.</summary>
    private void HandleHookedToggle(bool shift)
    {
        if (shift)
        {
            _hookedPanel.Cycle();
        }
        else if (_hookedPanel.IsOpen)
        {
            _hookedPanel.Toggle();
            for (var i = 0; i < _hookedCount; i++)
            {
                if ((_hookedPanel.ToDetach & (1u << i)) != 0)
                {
                    _hooked[i].Detach();
                }
            }
        }

        SyncHookedPanel();
    }

    /// <summary>The other panel follows the cables hooked to the driven vehicle.</summary>
    private void SyncHookedPanel()
    {
        _hookedCount = 0;
        if (AtTheWheel)
        {
            foreach (var vehicle in _active.Fleet.All)
            {
                foreach (var winch in vehicle.Winches)
                {
                    if (winch.Target.Vehicle is { } hooked && (hooked == ActiveVehicle || hooked.TowedBy == ActiveVehicle) && _hookedCount < MaxHooked)
                    {
                        _hooked[_hookedCount++] = winch;
                    }
                }
            }
        }

        _hookedPanel.Update(_hookedCount, (1u << _hookedCount) - 1);
        _hookedPanel.Show();
        _hookedHeld = _hookedCount > 0 ? _hookedHeld : WinchCommand.Hold;
    }

    /// <summary>Closes the panel, leaving the cables as they are.</summary>
    private void CloseWinchPanel()
    {
        if (_winchPanel.IsOpen)
        {
            _winchPanel.Close();
            OnWinchPanelClosed();
        }
    }

    private void OnWinchPanelClosed()
    {
        _winchHeld = WinchCommand.Hold;
        _hoveredAnchor = default;
        if (_winchFreedCursor && _cameraMode == CameraMode.Player)
        {
            _player.Capture();
        }

        _winchFreedCursor = false;
        _winchWantsCursor = false;
    }

    /// <summary>
    /// The panel follows the driven vehicle's winches. It closes when the player leaves the vehicle, and
    /// shows by itself on one whose cables are out.
    /// </summary>
    private void SyncWinchPanel()
    {
        SyncHookedPanel();
        var vehicle = AtTheWheel ? ActiveVehicle : null;
        var winches = vehicle != null ? OwnWinches : default;
        var attached = 0u;
        for (var i = 0; i < winches.Length; i++)
        {
            attached |= winches[i].Attached ? 1u << i : 0u;
        }

        if (_winchVehicle == vehicle)
        {
            _winchPanel.Update(winches.Length, attached);
            return;
        }

        _winchVehicle = vehicle;
        _hookedPanel.Close();
        _hookedHeld = WinchCommand.Hold;
        SyncHookedPanel();
        if (attached == 0)
        {
            CloseWinchPanel();
        }

        _winchPanel.Close(); // Another selection starts.
        _winchPanel.Update(winches.Length, attached);
        _winchHeld = WinchCommand.Hold;
        _hoveredAnchor = default;
        if (attached != 0)
        {
            _winchPanel.Show(); // The cursor stays as it is: nothing to give back when it closes.
            _winchFreedCursor = false;
            _winchWantsCursor = false;
        }
    }

    /// <summary>
    /// Before the simulation steps: Y and H, or the panels' buttons, held. The keys act on the vehicle's own winches
    /// while their panel is open, else on those hooked to it.
    /// </summary>
    private void UpdateWinches(bool keyboardFree)
    {
        SyncWinchPanel();
        FreeCursorForWinch();
        var key = WinchCommand.Hold;
        if (keyboardFree)
        {
            var keys = SDL_GetKeyboardState(null);
            key = keys[(int)SDL_Scancode.SDL_SCANCODE_Y] ? WinchCommand.ReelIn
                : keys[(int)SDL_Scancode.SDL_SCANCODE_H] ? WinchCommand.PayOut
                : key;
        }

        foreach (var vehicle in _active.Fleet.All)
        {
            foreach (var winch in vehicle.Winches)
            {
                winch.Command = WinchCommand.Hold;
            }
        }

        var own = _winchPanel.IsOpen;
        if (own)
        {
            Command(OwnWinches, _winchPanel, key != WinchCommand.Hold ? key : _winchHeld);
        }

        Command(_hooked.AsSpan(0, _hookedCount), _hookedPanel, !own && key != WinchCommand.Hold ? key : _hookedHeld);
    }

    private static void Command(ReadOnlySpan<Winch> winches, WinchPanelLogic panel, WinchCommand command)
    {
        for (var i = 0; i < winches.Length; i++)
        {
            if (winches[i].Attached && panel.IsSelected(i))
            {
                winches[i].Command = command;
            }
        }
    }

    /// <summary>A click on an offered anchor hooks the winch being aimed. False: the click is for the game.</summary>
    private bool HandleAnchorClick(in SDL_Event e)
    {
        if ((SDL_EventType)e.type != SDL_EventType.SDL_EVENT_MOUSE_BUTTON_DOWN || e.button.button != SDL_BUTTON_LEFT
            || !_hoveredAnchor.Exists || ImGuiPlatform.WantCaptureMouse || !AtTheWheel)
        {
            return false;
        }

        if (_winchPanel.Aiming is >= 0 and var aiming && aiming < OwnWinches.Length)
        {
            OwnWinches[aiming].Attach(_hoveredAnchor);
        }

        _hoveredAnchor = default;
        return true;
    }

    private void PrepareCables(float alpha) => _cables.Build(_active.Fleet.All, _active.Fleet.TowBars, _active.Physics, alpha);

    /// <summary>Anchor marks, then the panel, whose buttons act like their keys, then the cables of other vehicles.</summary>
    /// <param name="bottom">Screen y the panels stand on.</param>
    private void DrawWinchUi(in Camera camera, float bottom)
    {
        SyncWinchPanel();
        var winches = OwnWinches;
        var aiming = _winchPanel.Aiming;
        _hoveredAnchor = default;
        if (winches.Length > 0 && (aiming >= 0 || _devPanel.ShowAnchors))
        {
            var winch = winches[aiming >= 0 ? aiming : BitOperations.TrailingZeroCount(_winchPanel.Selected)];
            _anchorSelector.Update(winch, _active.Fleet.All, _active.Anchors);
            var candidates = _anchorSelector.Candidates;
            if (_devPanel.ShowAnchors)
            {
                AnchorMarkers.DrawVerdicts(camera, candidates);
            }

            if (aiming >= 0)
            {
                var free = !_quickMenu.IsOpen && !_player.OwnsMouse && !ImGui.GetIO().WantCaptureMouse;
                var hovered = free ? AnchorMarkers.Pick(camera, candidates, ImGui.GetIO().MousePos) : -1;
                _hoveredAnchor = hovered >= 0 ? candidates[hovered].Target : default;
                if (hovered >= 0)
                {
                    AnchorMarkers.DrawLine(camera, winch.Position(), candidates[hovered].Position);
                    ImGui.SetMouseCursor(ImGuiMouseCursor.Hand);
                }

                AnchorMarkers.Draw(camera, candidates, hovered);
            }
        }

        var own = _winchPanel.IsOpen;
        if (own)
        {
            var result = DrawWinchPanel(winches, _winchPanel, bottom, new WinchHudMode(Hooked: false, CommandKeys: true, ToggleKey: true));
            _winchHeld = result.Held;
            bottom = WinchHud.Top;
            if (result.Toggled || result.Cycled)
            {
                HandleWinchKey(result.Cycled);
            }
        }

        if (_hookedCount > 0)
        {
            var result = DrawWinchPanel(_hooked.AsSpan(0, _hookedCount), _hookedPanel, bottom, new WinchHudMode(Hooked: true, CommandKeys: !own, ToggleKey: winches.Length == 0));
            _hookedHeld = result.Held;
            if (result.Toggled || result.Cycled)
            {
                HandleHookedToggle(result.Cycled);
            }
        }
    }

    private WinchHudResult DrawWinchPanel(ReadOnlySpan<Winch> winches, WinchPanelLogic panel, float bottom, in WinchHudMode mode)
    {
        var pulling = false;
        foreach (var winch in winches)
        {
            pulling |= winch.Command == WinchCommand.ReelIn || (winch.Tension > 0f && ActiveVehicle.Controls.Drive != 0f);
        }

        var result = WinchHud.Draw(winches, panel, _catalog, pulling, bottom, mode);
        result.Handbrake?.ToggleHandbrake();
        if (result.Picked >= 0)
        {
            panel.Pick(result.Picked);
        }

        return result;
    }

    /// <summary>Dev option: at the winching station with the panel open.</summary>
    private void StartAtWinches()
    {
        _active.SendToStation((int)StationId.Winching);
        _player.OnVehicleChanged();
        HandleWinchKey(shift: false);
    }
}

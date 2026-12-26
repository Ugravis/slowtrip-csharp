using System.Numerics;
using Hexa.NET.ImGui;
using SDL;
using Slowtrip.App.Gui;
using Slowtrip.App.Input;
using Slowtrip.Render;
using Slowtrip.Render.Props;
using Slowtrip.Vehicles.Definitions;
using Slowtrip.Vehicles.Simulation;
using Slowtrip.Vehicles.Towing;
using static SDL.SDL3;

namespace Slowtrip.App;

/// <summary>
/// The triangular tow bar (U): choosing the end of a vehicle to pull in the scene, at the wheel with the cursor, on foot or flying with the
/// crosshair, then its panel. Choosing a winch's anchor gives it up, and the other way round.
/// </summary>
public sealed unsafe partial class GameWorld
{
    private const float TowBarFootReach = 8f; // m from the walker to the points offered, and to the bar the panel is about.
    private const float TowBarWidth = 0.07f; // m, of its arms, as drawn over the scene.

    private readonly TowBarSelector _towBarSelector = new();
    private bool _towBarAiming;
    private Vehicle? _towBarVehicle; // Driven while the panel was last up, null on foot: another one starts over.
    private TowBarFit _hoveredTowBar; // As of the last frame drawn.
    private bool _towBarHovered;
    private bool _towBarWantsCursor; // Takes the cursor once the quick menu is closed.
    private bool _towBarFreedCursor; // Given back once there is no more panel.

    /// <summary>The bar of the driven vehicle, whichever end it is at, or the nearest one on foot or flying; null for none.</summary>
    private TowBar? TowBarInCharge => AtTheWheel ? ActiveVehicle.TowBar
        : HandsFree ? _active.Fleet.FindTowBar(Camera.Position, TowBarFootReach)
        : null;

    /// <summary>U, or the quick menu: starts choosing where the bar goes, gives it up, or takes the bar away.</summary>
    private void ToggleTowBar()
    {
        if (AtTheWheel && ActiveVehicle.IsCycle)
        {
            return; // Nothing to hook one to.
        }

        if (!_towBarAiming && TowBarInCharge is { } bar)
        {
            _active.Fleet.DetachTowBar(bar.Tow);
            GiveTowBarCursorBack();
        }
        else
        {
            TakeTowBar();
        }
    }

    /// <summary>The hotbar: starts choosing where a bar goes, or gives it up. Never takes away one already fitted, even near.</summary>
    private void TakeTowBar()
    {
        if (_towBarAiming)
        {
            StopTowBarAiming();
        }
        else if (_cameraMode != CameraMode.Map)
        {
            if (_winchPanel.Aiming >= 0)
            {
                CloseWinchPanel(); // Cables already hooked stay so.
            }

            _towBarAiming = true;
            _towBarVehicle = AtTheWheel ? ActiveVehicle : null;
            _towBarWantsCursor = AtTheWheel; // On foot the view aims: the crosshair chooses.
            if (HandsFree)
            {
                _active.Pedestrian.FlashlightOn = false; // One item in hand.
            }
        }
    }

    /// <summary>The vehicle whose parking brake the panel shows: at the other end from the driver, or the one pulled for someone on foot.</summary>
    private Vehicle OtherOn(TowBar bar) => AtTheWheel ? bar.Other(ActiveVehicle) : bar.Towed;

    /// <summary>On the other end of the bar, or of a cable of the driven vehicle and its trailer or hooked to them. A trailer brakes with what tows it.</summary>
    private bool IsLinked(Vehicle vehicle, TowBar? bar)
    {
        if (bar != null && OtherOn(bar) == vehicle)
        {
            return true;
        }

        if (!AtTheWheel || vehicle == ActiveVehicle)
        {
            return false;
        }

        foreach (var winch in OwnWinches)
        {
            if (winch.Target.Vehicle is { } hooked && (hooked.TowedBy ?? hooked) == vehicle)
            {
                return true;
            }
        }

        foreach (var winch in _hooked.AsSpan(0, _hookedCount))
        {
            if ((winch.Vehicle.TowedBy ?? winch.Vehicle) == vehicle)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>One of the vehicles on a cable or on the bar has its parking brake on; null when there is none.</summary>
    private bool? OthersBraked
    {
        get
        {
            bool? braked = null;
            var bar = TowBarInCharge;
            foreach (var vehicle in _active.Fleet.All)
            {
                if (IsLinked(vehicle, bar))
                {
                    braked = braked == true || vehicle.HandbrakeEngaged;
                }
            }

            return braked;
        }
    }

    /// <summary>Shift+P: releases the parking brakes of the vehicles on a cable or on the bar, or puts them all on when none is. False when there is none.</summary>
    private bool ToggleOtherHandbrakes()
    {
        if (OthersBraked is not { } braked)
        {
            return false;
        }

        var bar = TowBarInCharge;
        foreach (var vehicle in _active.Fleet.All)
        {
            if (vehicle.HandbrakeEngaged == braked && IsLinked(vehicle, bar))
            {
                vehicle.ToggleHandbrake();
            }
        }

        return true;
    }

    private void StopTowBarAiming()
    {
        _towBarAiming = false;
        _towBarHovered = false;
        _towBarWantsCursor = false;
        GiveTowBarCursorBack();
    }

    private void GiveTowBarCursorBack()
    {
        if (_towBarFreedCursor && _cameraMode == CameraMode.Player)
        {
            _player.Capture();
        }

        _towBarFreedCursor = false;
    }

    /// <summary>Every frame, after the winches: gives up when a winch is being aimed, or when the player is no longer where they started.</summary>
    private void UpdateTowBar()
    {
        if (!_towBarAiming && !_towBarFreedCursor)
        {
            return;
        }

        if (_cameraMode == CameraMode.Map || _towBarVehicle != (AtTheWheel ? ActiveVehicle : null))
        {
            _towBarFreedCursor = false; // Whoever took over has set the cursor.
            StopTowBarAiming();
            return;
        }

        if (_towBarAiming && _winchPanel.Aiming >= 0)
        {
            _winchFreedCursor |= _towBarFreedCursor; // Still needed free: the winch panel gives it back.
            _towBarFreedCursor = false;
            StopTowBarAiming();
            return;
        }

        if (!_towBarAiming && TowBarInCharge == null)
        {
            GiveTowBarCursorBack(); // The vehicles were moved: the bar is gone.
            return;
        }

        if (_towBarWantsCursor && !_quickMenu.IsOpen) // Not under the quick menu: its pointer would jump.
        {
            _towBarWantsCursor = false;
            _towBarFreedCursor = _player.Captured;
            _player.ReleaseCursor();
        }
    }

    /// <summary>A click on an offered point fits the bar. False: the click is for the game.</summary>
    private bool HandleTowBarClick(in SDL_Event e)
    {
        if ((SDL_EventType)e.type != SDL_EventType.SDL_EVENT_MOUSE_BUTTON_DOWN || e.button.button != SDL_BUTTON_LEFT || !_towBarAiming || !_towBarHovered
            || (!CursorCaptured && ImGuiPlatform.WantCaptureMouse))
        {
            return false;
        }

        if (_active.Fleet.AttachTowBar(_hoveredTowBar))
        {
            _heldMotion.Snap(HeldItem.None); // It is on the vehicles now, not put away.
            _towBarAiming = false; // The cursor stays free for the panel, as with a winch.
        }

        _towBarHovered = false;
        return true;
    }

    /// <summary>Marks on the vehicles to pull while choosing, the bar the hovered one would get, then the panel.</summary>
    /// <returns>Screen y the next panel up stands on.</returns>
    private float DrawTowBarUi(in Camera camera)
    {
        var bottom = AtTheWheel ? VehicleHud.Top : Hotbar.Top;
        _towBarHovered = false;
        if (_towBarAiming)
        {
            AimTowBar(camera);
        }

        var bar = _towBarAiming ? null : TowBarInCharge;
        if (!_towBarAiming && bar == null)
        {
            return bottom;
        }

        var pulling = AtTheWheel && ActiveVehicle.Controls.Drive != 0f;
        var clicked = TowBarHud.Draw(bar, bar != null ? OtherOn(bar) : null, _towBarSelector.Points.Length, pulling, _catalog, bottom);
        if ((clicked & TowBarHudActions.Handbrake) != 0)
        {
            OtherOn(bar!).ToggleHandbrake();
        }

        if ((clicked & TowBarHudActions.Close) != 0)
        {
            ToggleTowBar();
        }

        return TowBarHud.Top;
    }

    private void AimTowBar(in Camera camera)
    {
        var fleet = _active.Fleet;
        if (!AtTheWheel)
        {
            _towBarSelector.Update(camera.Position, TowBarFootReach, fleet.Vehicles);
        }
        else
        {
            _towBarSelector.Update(ActiveVehicle, fleet.Vehicles);
        }

        var io = ImGui.GetIO();
        var points = _towBarSelector.Points;
        var crosshair = CursorCaptured;
        var free = !_quickMenu.IsOpen && (crosshair ? !AtTheWheel : !CameraOwnsMouse && !io.WantCaptureMouse);
        var hovered = free ? AnchorMarkers.Pick(camera, points, crosshair ? io.DisplaySize * 0.5f : io.MousePos) : -1;
        if (hovered >= 0)
        {
            _towBarHovered = true;
            _hoveredTowBar = _towBarSelector.Fits[hovered];
            AnchorMarkers.DrawTriangle(camera, _hoveredTowBar.Tip(), _hoveredTowBar.Foot(-1), _hoveredTowBar.Foot(1), TowBarWidth);
            if (!crosshair)
            {
                ImGui.SetMouseCursor(ImGuiMouseCursor.Hand);
            }
        }

        AnchorMarkers.Draw(camera, points, hovered);
    }

    /// <summary>Dev option: the first other vehicle that a bar fits, behind the driven one, on its bar with its brake off.</summary>
    private void StartWithTowBar(string towedId)
    {
        const float Gap = 1.3f; // m between the two bodies.
        var fleet = _active.Fleet;
        var index = fleet.IndexOf(towedId);
        if (index < 0 || index == fleet.ActiveIndex)
        {
            throw new ArgumentException($"'{towedId}' cannot be towed.");
        }

        if (_active.Course != null)
        {
            _active.SendToStation(0); // Out of the row of parked vehicles.
            _player.OnVehicleChanged();
        }

        var towed = fleet.Vehicles[index];
        var (front, rear) = (towed.Definition.Chassis, ActiveVehicle.Definition.Chassis);
        var behind = (rear.Length * 0.5f) - rear.BodyForward + Gap + (front.Length * 0.5f) + front.BodyForward;
        var heading = Vector3.Transform(-Vector3.UnitZ, ActiveVehicle.Body.Rotation);
        var at = ActiveVehicle.Body.Position - (heading * behind);
        fleet.Place(towed, new Vector2(at.X, at.Z), Vector2.Normalize(new Vector2(heading.X, heading.Z)));
        for (var i = 0; i < 1.0 / SimStep; i++)
        {
            fleet.Tick((float)SimStep);
        }

        _towBarSelector.Update(ActiveVehicle, fleet.Vehicles);
        foreach (ref readonly var fit in _towBarSelector.Fits)
        {
            if (fit.Towed == towed && fit.End == VehicleSide.Front && fleet.AttachTowBar(fit))
            {
                towed.HandbrakeEngaged = false;
                return;
            }
        }

        throw new ArgumentException($"No tow bar fits between {ActiveVehicle.Definition.Id} and '{towedId}'.");
    }
}

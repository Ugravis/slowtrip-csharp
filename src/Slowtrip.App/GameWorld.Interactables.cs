using System.Numerics;
using System.Text.Unicode;
using Hexa.NET.ImGui;
using SDL;
using Slowtrip.App.Gui;
using Slowtrip.App.Localization;
using Slowtrip.Render;
using Slowtrip.Vehicles.Simulation;

namespace Slowtrip.App;

/// <summary>Prompts and progress of what the driver can do where they are (E, Q for the others).</summary>
public sealed unsafe partial class GameWorld
{
    private const float PromptFallbackY = 0.7f; // Of the screen's height, for what is out of view.
    private const float PromptOverCoupler = 0.5f; // m: it stays in sight.

    /// <summary>Its progress takes the middle of the screen.</summary>
    private bool UsingInteractable => _active.Refuelling || (_active.UseHeld && _active.SelectedInteractable() is >= 0 and var index && _active.CargoSiteOf(index) == null);

    /// <summary>
    /// At the wheel, on what is in range, or low on the screen when it is out of view. While in use, its progress instead,
    /// in the middle of the screen.
    /// </summary>
    private void DrawInteractablePrompt(in Camera camera)
    {
        DrawIncompatibleTrailer(camera);
        if (_active.SelectedAction is not { } action || _exchange.IsOpen)
        {
            return;
        }

        if (UsingInteractable)
        {
            if (_active.Refuelling || action == VehicleAction.Refuel)
            {
                RefuelPopup.Draw(ActiveVehicle);
            }

            return;
        }

        var display = ImGui.GetIO().DisplaySize;
        if (!camera.Project(ActionAnchor(action), display, out var screen)
            || screen.X < 0f || screen.Y < 0f || screen.X > display.X || screen.Y > display.Y)
        {
            screen = new Vector2(display.X * 0.5f, display.Y * PromptFallbackY);
        }

        var following = (VehicleAction)_active.Actions.Following;
        if (!_active.Actions.HasOthers)
        {
            InteractionPrompt.Draw(screen, "E"u8, UiText.Text(ActionText(action)));
            return;
        }

        Span<byte> key = stackalloc byte[8]; // The letter next to E on this keyboard.
        InteractionPrompt.Draw(screen, "E"u8, UiText.Text(ActionText(action)), ControlsList.Key(key, SDL_Scancode.SDL_SCANCODE_Q), UiText.Text(ActionText(following)));
    }

    /// <summary>Over the coupler of a trailer the vehicle has backed up to but cannot attach: which hitch it needs, or that goods are in the way.</summary>
    private void DrawIncompatibleTrailer(in Camera camera)
    {
        var blocked = _active.Fleet.TrailerBlocked;
        if (_exchange.IsOpen || _active.SelectedAction != null || (blocked ?? _active.Fleet.TrailerIncompatible) is not { } trailer
            || !camera.Project(CouplerAnchor(trailer), ImGui.GetIO().DisplaySize, out var screen))
        {
            return;
        }

        if (blocked != null)
        {
            InteractionPrompt.DrawNotice(screen, UiText.Text(TextId.TrailerBedLoaded), UiText.Text(TextId.HitchGooseneck));
            return;
        }

        Span<byte> detail = stackalloc byte[96];
        Utf8.TryWrite(detail, $"{UiText.Text(TextId.TrailerNeedsHitch)} · {UiText.Text(UiNames.Coupling(trailer.Definition.Trailer!.Coupling))}", out var n);
        InteractionPrompt.DrawNotice(screen, UiText.Text(TextId.TrailerIncompatible), detail[..n]);
    }

    private Vector3 CouplerAnchor(Vehicle trailer) =>
        trailer.InterpolatePoint(trailer.Coupler + new Vector3(0f, PromptOverCoupler, 0f), (float)_clock.Alpha);

    private Vector3 ActionAnchor(VehicleAction action)
    {
        if (action != VehicleAction.AttachTrailer)
        {
            return _active.InteractableFor(action) is >= 0 and var index ? _active.InteractableAnchor(index) : default;
        }

        return _active.Fleet.TrailerNearby is { } trailer ? CouplerAnchor(trailer) : default;
    }

    private TextId ActionText(VehicleAction action) => action switch
    {
        VehicleAction.AttachTrailer => _active.Fleet.TrailerInReach != null ? TextId.InteractAttachTrailer : TextId.InteractStopToAttach,
        VehicleAction.Refuel => TextId.FuelPumpFill,
        VehicleAction.Repair => TextId.RepairVehicle,
        _ => SlowEnoughToLoad ? TextId.CargoOpen : TextId.CargoStopFirst,
    };
}

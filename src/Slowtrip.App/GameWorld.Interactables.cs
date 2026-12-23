using System.Numerics;
using Hexa.NET.ImGui;
using Slowtrip.App.Gui;
using Slowtrip.App.Localization;
using Slowtrip.Render;
using Slowtrip.Sim.Interactables;

namespace Slowtrip.App;

/// <summary>Prompts and progress of what the player can use on the map (E held).</summary>
public sealed unsafe partial class GameWorld
{
    private const float PromptFallbackY = 0.7f; // Of the screen's height, for what is out of view.

    /// <summary>Its progress takes the middle of the screen.</summary>
    private bool UsingInteractable => _active.UseHeld && _active.UsableInteractable() is >= 0 and var index && _active.CargoSiteOf(index) == null;

    /// <summary>
    /// At the wheel, on what is in range, or low on the screen when it is out of view. While in use, its progress instead,
    /// in the middle of the screen.
    /// </summary>
    private void DrawInteractablePrompt(in Camera camera)
    {
        var index = _active.UsableInteractable();
        if (index < 0)
        {
            return;
        }

        if (_exchange.IsOpen)
        {
            return;
        }

        if (UsingInteractable)
        {
            switch (_active.Interactables[index].Kind)
            {
                case InteractableKind.FuelPump:
                    RefuelPopup.Draw(ActiveVehicle);
                    break;
            }

            return;
        }

        var display = ImGui.GetIO().DisplaySize;
        if (!camera.Project(_active.InteractableAnchor(index), display, out var screen)
            || screen.X < 0f || screen.Y < 0f || screen.X > display.X || screen.Y > display.Y)
        {
            screen = new Vector2(display.X * 0.5f, display.Y * PromptFallbackY);
        }

        switch (_active.Interactables[index].Kind)
        {
            case InteractableKind.FuelPump:
                InteractionPrompt.Draw(screen, "E"u8, UiText.Text(TextId.FuelPumpFill));
                break;
            case InteractableKind.RepairStation:
                InteractionPrompt.Draw(screen, "E"u8, UiText.Text(TextId.RepairVehicle));
                break;
            case InteractableKind.SupplyDepot or InteractableKind.BaseCamp:
                InteractionPrompt.Draw(screen, "E"u8, UiText.Text(SlowEnoughToLoad ? TextId.CargoOpen : TextId.CargoStopFirst));
                break;
        }
    }
}

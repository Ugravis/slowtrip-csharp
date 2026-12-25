using System.Numerics;
using Hexa.NET.ImGui;
using Slowtrip.App.Gui;
using Slowtrip.App.Localization;
using Slowtrip.Render;
using Slowtrip.Vehicles.Definitions;
using Slowtrip.Vehicles.Interiors;
using Slowtrip.Vehicles.Simulation;

namespace Slowtrip.App;

/// <summary>Doors and fittings of the vehicles people walk in, on foot (E).</summary>
public sealed unsafe partial class GameWorld
{
    /// <summary>On the door or fitting faced; in the middle of the screen, a little low, when it is out of view.</summary>
    private void DrawUsePrompt(in Camera camera, Vehicle vehicle, InteriorUse use)
    {
        var display = ImGui.GetIO().DisplaySize;
        var anchor = vehicle.InterpolatePoint(vehicle.Interior!.AnchorOf(use), (float)_clock.Alpha);
        if (!camera.Project(anchor, display, out var screen) || screen.X < 0f || screen.Y < 0f || screen.X > display.X || screen.Y > display.Y)
        {
            screen = new Vector2(display.X * 0.5f, display.Y * PromptFallbackY);
        }

        InteractionPrompt.Draw(screen, "E"u8, UiText.Text(UseText(vehicle, use)));
    }

    private static TextId UseText(Vehicle vehicle, InteriorUse use)
    {
        var interior = vehicle.Interior!;
        var room = vehicle.Definition.Interior!;
        if (use.Kind == InteriorUseKind.Door)
        {
            var open = interior.IsOpen(use.Index);
            return room.Doors[use.Index].Kind switch
            {
                DoorKind.HingedPair => open ? TextId.InteractCloseRearDoors : TextId.InteractOpenRearDoors,
                DoorKind.Hinged when !Array.Exists(room.Furniture, f => f.Kind == FurnitureKind.Toilet) => open ? TextId.InteractCloseShower : TextId.InteractOpenShower,
                _ => open ? TextId.InteractCloseDoor : TextId.InteractOpenDoor,
            };
        }

        if (use.Kind != InteriorUseKind.Furniture)
        {
            return TextId.InteractDrive;
        }

        var on = interior.IsOn(use.Index);
        return room.Furniture[use.Index].Kind switch
        {
            FurnitureKind.Bed => TextId.InteractClimbIntoBed,
            FurnitureKind.Hob => on ? TextId.InteractHobOff : TextId.InteractHobOn,
            FurnitureKind.Lamp => on ? TextId.InteractLightOff : TextId.InteractLightOn,
            _ => on ? TextId.InteractWaterOff : TextId.InteractWaterOn,
        };
    }

    /// <summary>Dev option: on foot inside the active vehicle, or else its trailer, its doors open and everything on.</summary>
    private void StartInside()
    {
        var vehicle = ActiveVehicle.Interior == null && ActiveVehicle.Trailer is { } trailer ? trailer : ActiveVehicle;
        if (vehicle.Interior is not { } interior)
        {
            throw new ArgumentException($"'{vehicle.Definition.Id}' has no interior.");
        }

        var room = vehicle.Definition.Interior!;
        for (var i = 0; i < room.Doors.Length; i++)
        {
            interior.Toggle(new InteriorUse(InteriorUseKind.Door, i));
        }

        for (var i = 0; i < room.Furniture.Length; i++)
        {
            interior.Toggle(new InteriorUse(InteriorUseKind.Furniture, i));
        }

        _player.StandIn(vehicle);
    }
}

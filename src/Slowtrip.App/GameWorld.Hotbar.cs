using Slowtrip.App.Gui;
using Slowtrip.App.Input;
using Slowtrip.Input;
using Slowtrip.Render;
using Slowtrip.Render.Lighting;
using Slowtrip.Render.Props;

namespace Slowtrip.App;

/// <summary>What the player has in hand, on foot or flying: one <see cref="Hotbar"/> item at a time, taking one puts the other away.</summary>
public sealed unsafe partial class GameWorld
{
    private readonly HeldItemRenderer _heldItem;
    private HeldItemMotion _heldMotion;

    /// <summary>On foot or flying: there are hands to hold something.</summary>
    private bool HandsFree => _cameraMode == CameraMode.Fly || (_cameraMode == CameraMode.Player && _active.OnFoot && !_player.Tumbling);

    /// <summary>The tow bar is in hand until it is fitted.</summary>
    private HeldItem Held => !HandsFree ? HeldItem.None
        : _towBarAiming ? HeldItem.TowBar
        : _active.Pedestrian.FlashlightOn ? HeldItem.Flashlight
        : HeldItem.None;

    /// <summary>L, 1, or the quick menu.</summary>
    private void ToggleFlashlight()
    {
        var on = Held != HeldItem.Flashlight;
        if (on && _towBarAiming)
        {
            StopTowBarAiming();
        }

        _active.Pedestrian.FlashlightOn = on;
    }

    /// <summary>The item in hand, and its light: before those of the vehicles, always within the budget.</summary>
    private void PrepareHeldItem(in Camera camera, ref SceneLights lights)
    {
        var held = Held;
        if (_cameraMode == CameraMode.Player && _active.OnFoot)
        {
            _heldMotion.Update(held, _player.FootMotion, ViewSettings.CameraMotion, _frameTime);
        }
        else
        {
            _heldMotion.Snap(held); // Flying, nobody walks.
        }

        var lit = held == HeldItem.Flashlight && _heldMotion.Item == held && _heldMotion.Ready;
        _heldItem.Build(_heldMotion.Item, lit, camera, _heldMotion.Offset, _heldMotion.Pitch);
        if (lit)
        {
            Flashlight.AddTo(ref lights, camera);
        }
    }

    private void DrawHotbar()
    {
        var clicked = Hotbar.Draw(Held switch
        {
            HeldItem.Flashlight => QuickAction.Flashlight,
            HeldItem.TowBar => QuickAction.TowBar,
            _ => null,
        });
        if (clicked is { } item)
        {
            TakeItem(item);
        }
    }

    /// <summary>A digit or a click on the hotbar: takes the item in hand, or puts it away.</summary>
    private void TakeItem(QuickAction item)
    {
        if (item == QuickAction.TowBar)
        {
            TakeTowBar();
        }
        else
        {
            RunQuickAction(item);
        }
    }

    /// <summary>Dev option: on foot, or flying, with that item in hand.</summary>
    private void StartHolding(HeldItem item, bool flying)
    {
        if (!_active.OnFoot)
        {
            _player.ExitVehicle();
        }

        if (flying)
        {
            SetCameraMode(CameraMode.Fly);
        }

        if (item == HeldItem.Flashlight)
        {
            ToggleFlashlight();
        }
        else if (item == HeldItem.TowBar)
        {
            ToggleTowBar();
        }
    }
}

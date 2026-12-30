using SDL;
using Slowtrip.App.Localization;
using Slowtrip.Vehicles.Definitions;

namespace Slowtrip.App.Gui;

/// <summary>Options of the quick menu, in display order. Values are <see cref="Slowtrip.Input.MenuHit"/> item ids.</summary>
public enum QuickAction
{
    // Mechanics.
    FourWheelDrive,
    DiffLock,
    LowRange,
    RearSteer,
    WorkMode,
    TurretLock,
    BogieTracks,
    Trailer,
    Ramps,
    NeckRamps,
    Straps,

    // General.
    GetIn,
    Engine,
    Handbrake,
    Headlights,
    Beacon,
    Flashlight,
    Winch,
    TowBar,
    OtherHandbrake,
    View,
    Recover,
    Exit,
    Fly,
    DropHere,
    BackToPlayer,
    NextVehicle,

    // What only some places and vehicles offer: after the above.
    ToRear,
    Use,
    Refuel,
    Repair,
    Cargo,

    // Tire pressure presets, in TirePressurePreset order.
    PressureRoad,
    PressureGravel,
    PressureMud,
    PressureRock,
    PressureSand,
}

/// <summary>What the quick menu offers now, one bit per <see cref="QuickAction"/>. Rebuilt every frame it is open.</summary>
public struct QuickMenuContent
{
    /// <summary>Options offered.</summary>
    public ulong Shown { get; private set; }

    /// <summary>Toggles that are on.</summary>
    public ulong On { get; private set; }

    /// <summary>Asked for, waiting to engage.</summary>
    public ulong Pending { get; private set; }

    /// <summary>Shows the tire pressure slider and presets.</summary>
    public bool Tires { get; private set; }

    /// <summary>What the tires take. Set along with <see cref="Tires"/>.</summary>
    public PressureDefinition? Pressures { get; private set; }

    /// <summary>Pressure now, bar.</summary>
    public float Pressure { get; private set; }

    /// <summary>Pressure asked for, bar.</summary>
    public float PressureTarget { get; private set; }

    /// <summary>What <see cref="QuickAction.Use"/> does now.</summary>
    public TextId UseLabel { get; set; }

    public void Add(QuickAction action, bool on = false, bool pending = false)
    {
        var bit = 1UL << (int)action;
        Shown |= bit;
        On |= on ? bit : 0;
        Pending |= pending ? bit : 0;
    }

    public void SetTires(PressureDefinition pressures, float pressure, float target)
    {
        Tires = true;
        Pressures = pressures;
        Pressure = pressure;
        PressureTarget = target;
    }
}

/// <summary>Fixed traits of each <see cref="QuickAction"/>.</summary>
internal static class QuickActions
{
    public const QuickAction FirstGeneral = QuickAction.GetIn;
    public const QuickAction FirstPreset = QuickAction.PressureRoad;
    public const int PresetCount = 5;

    /// <summary>A state the player flips back and forth: may be run by dragging across it. Others change the view or the vehicle.</summary>
    public static bool IsToggle(QuickAction action) => action < QuickAction.Trailer
        || action is QuickAction.Engine or QuickAction.Handbrake or QuickAction.Headlights or QuickAction.Beacon or QuickAction.Flashlight or QuickAction.Winch or QuickAction.TowBar or QuickAction.OtherHandbrake;

    public static TextId Label(QuickAction action, bool on) => action switch
    {
        QuickAction.FourWheelDrive => TextId.HudFourWheelDrive,
        QuickAction.DiffLock => TextId.HudDiffLock,
        QuickAction.LowRange => TextId.HudLowRange,
        QuickAction.RearSteer => TextId.HudRearSteer,
        QuickAction.WorkMode => TextId.HudWorkMode,
        QuickAction.TurretLock => TextId.HudTurretLock,
        QuickAction.BogieTracks => TextId.HudBogieTracks,
        QuickAction.Trailer => on ? TextId.TrailerDetach : TextId.TrailerAttach,
        QuickAction.Ramps => on ? TextId.DeckStowRamps : TextId.DeckDeployRamps,
        QuickAction.NeckRamps => on ? TextId.DeckLowerNeckRamps : TextId.DeckFoldNeckRamps,
        QuickAction.Straps => on ? TextId.DeckUnstrap : TextId.DeckStrap,
        QuickAction.GetIn => TextId.InteractDrive,
        QuickAction.Refuel => TextId.QuickRefuel,
        QuickAction.Repair => TextId.RepairVehicle,
        QuickAction.Cargo => TextId.CargoOpen,
        QuickAction.ToRear => TextId.ControlToRear,
        QuickAction.Engine => on ? TextId.QuickEngineStop : TextId.QuickEngineStart,
        QuickAction.Handbrake => TextId.ControlHandbrake,
        QuickAction.Headlights => TextId.ControlHeadlights,
        QuickAction.Beacon => TextId.HudBeacon,
        QuickAction.Flashlight => TextId.ControlFlashlight,
        QuickAction.Winch => TextId.QuickWinch,
        QuickAction.TowBar => TextId.QuickTowBar,
        QuickAction.OtherHandbrake => TextId.QuickOtherHandbrake,
        QuickAction.View => TextId.ControlView,
        QuickAction.Recover => TextId.QuickRecover,
        QuickAction.Exit => TextId.QuickExit,
        QuickAction.Fly => TextId.QuickFly,
        QuickAction.DropHere => TextId.ControlDrop,
        QuickAction.BackToPlayer => TextId.ControlBackToPlayer,
        QuickAction.NextVehicle => TextId.QuickNextVehicle,
        QuickAction.PressureGravel => TextId.HudPressureGravel,
        QuickAction.PressureMud => TextId.HudPressureMud,
        QuickAction.PressureRock => TextId.HudPressureRock,
        QuickAction.PressureSand => TextId.HudPressureSand,
        _ => TextId.HudPressureRoad,
    };

    public static ReadOnlySpan<byte> Icon(QuickAction action) => action switch
    {
        QuickAction.FourWheelDrive => LucideIcons.Cog,
        QuickAction.DiffLock => LucideIcons.Lock,
        QuickAction.LowRange => LucideIcons.Turtle,
        QuickAction.RearSteer => LucideIcons.ShipWheel,
        QuickAction.WorkMode => LucideIcons.Construction,
        QuickAction.TurretLock => LucideIcons.Lock,
        QuickAction.BogieTracks => LucideIcons.LinkBroken,
        QuickAction.Trailer => LucideIcons.Link,
        QuickAction.Ramps => LucideIcons.Ramp,
        QuickAction.NeckRamps => LucideIcons.Ramp,
        QuickAction.Straps => LucideIcons.Lasso,
        QuickAction.Use => LucideIcons.Settings,
        QuickAction.GetIn => LucideIcons.LogIn,
        QuickAction.Refuel => LucideIcons.Gauge,
        QuickAction.Repair => LucideIcons.Wrench,
        QuickAction.Cargo => LucideIcons.Container,
        QuickAction.ToRear => LucideIcons.LogIn,
        QuickAction.Engine => LucideIcons.Power,
        QuickAction.Handbrake => LucideIcons.ParkingSquare,
        QuickAction.Headlights => LucideIcons.Lightbulb,
        QuickAction.Beacon => LucideIcons.Siren,
        QuickAction.Flashlight => LucideIcons.Flashlight,
        QuickAction.Winch => LucideIcons.Anchor,
        QuickAction.TowBar => LucideIcons.Triangle,
        QuickAction.OtherHandbrake => LucideIcons.ParkingSquare,
        QuickAction.View => LucideIcons.SwitchCamera,
        QuickAction.Recover => LucideIcons.RotateCcw,
        QuickAction.Exit => LucideIcons.LogOut,
        QuickAction.Fly => LucideIcons.Plane,
        QuickAction.DropHere => LucideIcons.PlaneLanding,
        QuickAction.BackToPlayer => LucideIcons.Undo,
        _ => LucideIcons.ArrowRightLeft,
    };

    /// <summary>Key doing the same: a letter named after the keyboard layout, or <paramref name="name"/> when not empty.</summary>
    public static SDL_Scancode Key(QuickAction action, out ReadOnlySpan<byte> name)
    {
        name = action switch
        {
            QuickAction.FourWheelDrive => "1"u8,
            QuickAction.DiffLock => "2"u8,
            QuickAction.LowRange => "3"u8,
            QuickAction.RearSteer => "4"u8,
            QuickAction.BogieTracks => "5"u8,
            QuickAction.NextVehicle => "Tab"u8,
            _ => default,
        };
        return action switch
        {
            QuickAction.FourWheelDrive => SDL_Scancode.SDL_SCANCODE_1,
            QuickAction.DiffLock => SDL_Scancode.SDL_SCANCODE_2,
            QuickAction.LowRange => SDL_Scancode.SDL_SCANCODE_3,
            QuickAction.RearSteer => SDL_Scancode.SDL_SCANCODE_4,
            QuickAction.BogieTracks => SDL_Scancode.SDL_SCANCODE_5,
            QuickAction.WorkMode or QuickAction.TurretLock => SDL_Scancode.SDL_SCANCODE_Q,
            QuickAction.Trailer => SDL_Scancode.SDL_SCANCODE_G,
            QuickAction.Ramps => SDL_Scancode.SDL_SCANCODE_K,
            QuickAction.NeckRamps => SDL_Scancode.SDL_SCANCODE_UNKNOWN, // None: from the menu and the panel only.
            QuickAction.Beacon => SDL_Scancode.SDL_SCANCODE_UNKNOWN, // None: from the menu only.
            QuickAction.Straps => SDL_Scancode.SDL_SCANCODE_J,
            QuickAction.Use or QuickAction.GetIn or QuickAction.Refuel or QuickAction.Repair or QuickAction.Cargo => SDL_Scancode.SDL_SCANCODE_E,
            QuickAction.ToRear => SDL_Scancode.SDL_SCANCODE_C,
            QuickAction.Engine => SDL_Scancode.SDL_SCANCODE_I,
            QuickAction.Handbrake or QuickAction.OtherHandbrake => SDL_Scancode.SDL_SCANCODE_P,
            QuickAction.Headlights or QuickAction.Flashlight => SDL_Scancode.SDL_SCANCODE_L,
            QuickAction.Winch => SDL_Scancode.SDL_SCANCODE_T,
            QuickAction.TowBar => SDL_Scancode.SDL_SCANCODE_U,
            QuickAction.View => SDL_Scancode.SDL_SCANCODE_V,
            QuickAction.Recover => SDL_Scancode.SDL_SCANCODE_R,
            QuickAction.Exit => SDL_Scancode.SDL_SCANCODE_C,
            QuickAction.NextVehicle => SDL_Scancode.SDL_SCANCODE_TAB,
            _ => SDL_Scancode.SDL_SCANCODE_F,
        };
    }
}

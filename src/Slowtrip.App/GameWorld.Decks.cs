using System.Numerics;
using Hexa.NET.ImGui;
using SDL;
using Slowtrip.App.Gui;
using Slowtrip.App.Input;
using Slowtrip.App.Localization;
using Slowtrip.Render;
using Slowtrip.Vehicles.Definitions;
using Slowtrip.Vehicles.Simulation;
using Slowtrip.Vehicles.Towing;

namespace Slowtrip.App;

/// <summary>Trailers that carry vehicles: their ramps (K) and straps (J), at the wheel of what tows them or stands on them, or on foot beside them.</summary>
public sealed unsafe partial class GameWorld
{
    private const float DeckReach = 1.5f; // m from the trailer or its ramps, on foot.
    private const float PromptSpeed = 0.3f; // m/s over the floor of a vehicle that is still driving on it: no prompt.
    private const float DeckPromptHeight = 0.6f; // m over the floor.

    /// <summary>The trailer whose ramps and straps the player can work now; null when there is none.</summary>
    private Vehicle? DeckInReach => _cameraMode != CameraMode.Player ? null
        : _active.OnFoot ? _active.Fleet.FindDeck(_active.Pedestrian.Position, DeckReach)
        : _active.Fleet.DeckInCharge;

    private void ToggleRamps()
    {
        if (DeckInReach is { } deck)
        {
            _active.Fleet.ToggleRamps(deck);
        }
    }

    private void ToggleStraps()
    {
        if (DeckInReach is { } deck)
        {
            _active.Fleet.ToggleStraps(deck);
        }
    }

    /// <summary>The ramps up to the neck: from the panel and the quick menu only.</summary>
    private void ToggleNeckRamps()
    {
        if (DeckInReach is { } deck)
        {
            _active.Fleet.ToggleNeckRamps(deck);
        }
    }

    private bool _strappedPedal; // Held at the last frame.

    private void ToggleIgnition()
    {
        if (ActiveVehicle.StrappedTo != null)
        {
            _strappedToast.Show(ActiveVehicle, TextId.StrappedNoStart);
        }

        ActiveVehicle.ToggleIgnition();
    }

    private void ToggleHandbrake()
    {
        if (ActiveVehicle.StrappedTo != null)
        {
            _strappedToast.Show(ActiveVehicle, TextId.StrappedHandbrake);
        }

        ActiveVehicle.ToggleHandbrake();
    }

    /// <summary>The pedals start the engine too: a strapped vehicle says why it does not, once each time one goes down.</summary>
    private void WatchStrappedPedals()
    {
        var pedal = AtTheWheel && ActiveVehicle.StrappedTo != null && ActiveVehicle.Controls.Drive != 0f;
        if (pedal && !_strappedPedal)
        {
            _strappedToast.Show(ActiveVehicle, TextId.StrappedNoStart);
        }

        _strappedPedal = pedal;
    }

    /// <summary>
    /// On foot beside such a trailer: what J and K do now, over the nearest point of its floor, or why the load cannot be strapped.
    /// At the wheel of a vehicle that stands on it, low on the screen. The trailer's panel does it for the driver who tows it.
    /// </summary>
    private void DrawDeckPrompt(in Camera camera)
    {
        if (DeckInReach is not { } deck || (!_active.OnFoot && (deck == ActiveVehicle.Trailer || MathF.Abs(ActiveVehicle.ForwardSpeed - deck.ForwardSpeed) > PromptSpeed)))
        {
            return;
        }

        var fleet = _active.Fleet;
        var display = ImGui.GetIO().DisplaySize;
        var low = new Vector2(display.X * 0.5f, display.Y * PromptFallbackY);
        var screen = low;
        if (_active.OnFoot && (!camera.Project(DeckAnchor(deck, camera.Position), display, out screen) || screen.X < 0f || screen.Y < 0f || screen.X > display.X || screen.Y > display.Y))
        {
            screen = low;
        }

        Span<byte> straps = stackalloc byte[8]; // The letters on this keyboard.
        Span<byte> ramps = stackalloc byte[8];
        var strapsKey = ControlsList.Key(straps, SDL_Scancode.SDL_SCANCODE_J);
        var rampsKey = ControlsList.Key(ramps, SDL_Scancode.SDL_SCANCODE_K);
        var strapsText = UiText.Text(QuickActions.Label(QuickAction.Straps, WouldUnstrap(deck)));
        var rampsText = UiText.Text(QuickActions.Label(QuickAction.Ramps, RampsAreDown(deck)));
        var canStrap = fleet.CanToggleStraps(deck);
        var canMove = fleet.CanMoveRamps(deck);
        var verdict = fleet.CanStrap(deck);
        if (!canStrap && verdict == StrapVerdict.NotWhole)
        {
            InteractionPrompt.DrawNotice(screen, UiText.Text(TextId.DeckStrap), UiText.Text(DeckHud.Reason(verdict)));
        }
        else if (canStrap && canMove)
        {
            InteractionPrompt.Draw(screen, strapsKey, strapsText, rampsKey, rampsText);
        }
        else if (canStrap)
        {
            InteractionPrompt.Draw(screen, strapsKey, strapsText);
        }
        else if (canMove)
        {
            InteractionPrompt.Draw(screen, rampsKey, rampsText);
        }
    }

    /// <summary>J would let the loads go rather than strap something more.</summary>
    private bool WouldUnstrap(Vehicle deck) => deck.Loads.Count > 0 && _active.Fleet.CanStrap(deck) != StrapVerdict.Ready;

    private static bool RampsAreDown(Vehicle deck) => deck.Ramps is RampState.Deployed or RampState.Deploying;

    /// <summary>Over the point of its floor nearest to the eye.</summary>
    private Vector3 DeckAnchor(Vehicle deck, Vector3 eye)
    {
        deck.InterpolateBody((float)_clock.Alpha, out var position, out var rotation);
        var c = deck.Definition.Chassis;
        var local = Vector3.Transform(eye - position, Quaternion.Conjugate(rotation));
        var half = c.Length * 0.5f;
        var nearest = new Vector3(Math.Clamp(local.X, -c.Width * 0.5f, c.Width * 0.5f), c.BeltHeight + DeckPromptHeight, Math.Clamp(local.Z, -c.BodyForward - half, -c.BodyForward + half));
        return position + Vector3.Transform(nearest, rotation);
    }

    /// <summary>Dev option: those vehicles on the trailer attached, one behind the other from the front of its floor, two-wheelers in pairs, strapped.</summary>
    private void StartLoaded(ReadOnlySpan<string> vehicleIds)
    {
        const float Gap = 0.4f;
        const float HeadGap = 0.15f;
        var fleet = _active.Fleet;
        if (ActiveVehicle.Trailer is not { HasDeck: true } deck)
        {
            throw new ArgumentException("Nothing can be loaded: no trailer that carries vehicles is attached.");
        }

        var c = deck.Definition.Chassis;
        var incline = deck.Definition.Trailer!.Deck!.NeckRampLength;
        var front = c.LowerForward + (c.LowerLength * 0.5f) - (incline > 0f ? incline : HeadGap);
        var ramps = deck.Definition.Trailer.Deck.Ramps;
        var right = false; // Of a pair, the next one.
        foreach (var id in vehicleIds)
        {
            var index = fleet.IndexOf(id);
            if (index < 0 || index == fleet.ActiveIndex)
            {
                throw new ArgumentException($"'{id}' cannot be loaded.");
            }

            var load = fleet.Vehicles[index];
            var body = load.Definition.Chassis;
            var forward = front - body.BodyForward - (body.Length * 0.5f);
            if (forward + load.Definition.Axles[^1].Forward - load.Definition.Axles[^1].Wheel.Radius < c.BodyForward - (c.Length * 0.5f)) // Its tail may stick out.
            {
                throw new ArgumentException($"No room left for '{id}'.");
            }

            load.Teleport(deck.Body.Position + Vector3.Transform(new Vector3(!load.IsCycle ? 0f : right ? ramps.Offset : -ramps.Offset, c.BeltHeight + 0.05f, -forward), deck.Body.Rotation), deck.Body.Rotation);
            right = load.IsCycle && !right;
            front -= right ? 0f : body.Length + Gap;
        }

        for (var i = 0; i < 2.0 / SimStep; i++)
        {
            fleet.Tick((float)SimStep);
        }

        if (fleet.ToggleStraps(deck) is var verdict and not StrapVerdict.Ready)
        {
            throw new ArgumentException($"The load was not strapped: {verdict}.");
        }
    }
}

using System.Numerics;

namespace Slowtrip.Input;

/// <summary>What the cursor is over in a hold menu.</summary>
/// <param name="Item">Item id, 0 to <see cref="HoldMenuLogic.MaxItems"/> - 1, or <see cref="HoldMenuLogic.None"/>.</param>
/// <param name="Sweeps">The item can be run by dragging across it (toggles); false for one-shot actions.</param>
/// <param name="Slider">Over the menu's slider.</param>
public readonly record struct MenuHit(int Item, bool Sweeps = false, bool Slider = false)
{
    public static MenuHit Nothing => new(HoldMenuLogic.None);
}

/// <summary>
/// Platform-free state machine of a menu shown while a key is held. Letting go of the key runs the
/// hovered item. Meanwhile a click runs an item at once, a drag runs every sweepable item it crosses,
/// once each, and a press on the slider drags it. An item run by the mouse does not run again on
/// letting go, unless the cursor left it in between. The owner does the hit testing: it knows the
/// layout. Allocation-free.
/// </summary>
public sealed class HoldMenuLogic
{
    /// <summary>No item.</summary>
    public const int None = -1;

    /// <summary>Item ids are below this.</summary>
    public const int MaxItems = 64;

    /// <summary>
    /// Cursor travel before anything is hovered, in display units: a menu opened by mistake, or whose
    /// contents just changed under the cursor, runs nothing.
    /// </summary>
    public const float ArmDistance = 4f;

    /// <summary>Key held for less than this, in seconds: a slip, nothing runs.</summary>
    public const float MinHoldSeconds = 0.15f;

    private Vector2 _origin; // Where the travel to ArmDistance starts.
    private bool _armed;
    private bool _sweeping;
    private int _latched = None; // Run by the mouse, cursor still on it.
    private ulong _ran; // Items run by the press under way, one bit each.

    public bool IsOpen { get; private set; }

    /// <summary>Seconds since the menu opened.</summary>
    public float HeldSeconds { get; private set; }

    public Vector2 Cursor { get; private set; }

    /// <summary>Item shown as hovered, or <see cref="None"/>.</summary>
    public int Hovered { get; private set; } = None;

    /// <summary>True while a press that started on the slider is held.</summary>
    public bool Sliding { get; private set; }

    public void Open(Vector2 cursor)
    {
        IsOpen = true;
        HeldSeconds = 0f;
        Cursor = cursor;
        Sliding = false;
        _sweeping = false;
        _latched = None;
        _ran = 0;
        Disarm();
    }

    /// <summary>Time passes; call once per frame.</summary>
    public void Advance(float dt)
    {
        if (IsOpen)
        {
            HeldSeconds += dt;
        }
    }

    /// <summary>The key is let go: closes and returns the item to run, or <see cref="None"/>.</summary>
    public int Close()
    {
        var run = IsOpen && !Sliding && Hovered != _latched && HeldSeconds >= MinHoldSeconds ? Hovered : None;
        Cancel();
        return run;
    }

    /// <summary>Closes without running anything.</summary>
    public void Cancel()
    {
        IsOpen = false;
        Sliding = false;
        _sweeping = false;
        Hovered = None;
    }

    /// <summary>Nothing is hovered until the cursor travels again. Call when the contents change under it.</summary>
    public void Disarm()
    {
        _armed = false;
        _origin = Cursor;
        Hovered = None;
    }

    /// <summary>The cursor is now at <paramref name="cursor"/>, over <paramref name="hit"/>. Returns the item a drag runs, or <see cref="None"/>.</summary>
    public int Move(Vector2 cursor, MenuHit hit)
    {
        if (!IsOpen)
        {
            return None;
        }

        Cursor = cursor;
        if (Sliding)
        {
            return None;
        }

        _armed |= Vector2.DistanceSquared(cursor, _origin) >= ArmDistance * ArmDistance;
        if (!_armed)
        {
            return None;
        }

        if (!_sweeping)
        {
            Hover(hit.Item);
            return None;
        }

        // Dragging: one-shot actions on the way are neither run nor hovered.
        if (hit.Item == None || !hit.Sweeps)
        {
            Hover(None);
            return None;
        }

        Hovered = _latched = hit.Item;
        return MarkRan(hit.Item) ? hit.Item : None;
    }

    /// <summary>Left button down over <paramref name="hit"/>. Returns the item to run now, or <see cref="None"/>.</summary>
    public int Press(MenuHit hit)
    {
        if (!IsOpen)
        {
            return None;
        }

        _ran = 0;
        Sliding = hit.Slider;
        _sweeping = !hit.Slider && (hit.Item == None || hit.Sweeps);
        _armed = true; // A press is deliberate: no travel needed.
        Hover(hit.Item);
        if (hit.Item == None)
        {
            return None;
        }

        _latched = hit.Item;
        MarkRan(hit.Item);
        return hit.Item;
    }

    /// <summary>Left button up.</summary>
    public void Release()
    {
        Sliding = false;
        _sweeping = false;
    }

    private void Hover(int item)
    {
        Hovered = item;
        if (item != _latched)
        {
            _latched = None;
        }
    }

    /// <summary>False when this press already ran the item.</summary>
    private bool MarkRan(int item)
    {
        var bit = 1UL << item;
        var first = (_ran & bit) == 0;
        _ran |= bit;
        return first;
    }
}

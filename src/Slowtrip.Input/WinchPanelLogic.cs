using System.Numerics;

namespace Slowtrip.Input;

/// <summary>What pressing the winch key asks the game to do.</summary>
public enum WinchPanelAction
{
    None,

    /// <summary>The panel opened.</summary>
    Opened,

    /// <summary>Unhook the winches of <see cref="WinchPanelLogic.ToDetach"/>; the panel stays open.</summary>
    Detach,

    /// <summary>Unhook the winches of <see cref="WinchPanelLogic.ToDetach"/>, if any; the panel closed.</summary>
    Closed,
}

/// <summary>
/// State of the winch panel: open or not, and which winches the commands act on: any one, or several hooked ones
/// together. Winches are bits, in the vehicle's order. Allocation-free.
/// </summary>
public sealed class WinchPanelLogic
{
    private int _count;
    private uint _attached;

    public bool IsOpen { get; private set; }

    /// <summary>Winches the commands act on, one bit each.</summary>
    public uint Selected { get; private set; }

    /// <summary>Winches to unhook after <see cref="Toggle"/>.</summary>
    public uint ToDetach { get; private set; }

    /// <summary>The winch to choose an anchor for: the first one selected and not hooked; -1 for none.</summary>
    public int Aiming => IsOpen && (Selected & ~_attached) is not 0 and var free ? BitOperations.TrailingZeroCount(free) : -1;

    public bool IsSelected(int winch) => (Selected & (1u << winch)) != 0;

    /// <summary>
    /// Every frame, with the state of the driven vehicle's winches. One is always selected, a hooked one at first.
    /// </summary>
    public void Update(int count, uint attached)
    {
        _count = count;
        _attached = attached;
        if (count == 0)
        {
            Close();
            return;
        }

        Selected &= (1u << count) - 1;
        if (BitOperations.PopCount(Selected) > 1)
        {
            Selected = (Selected & attached) != 0 ? Selected & attached : LowestBit(Selected); // Some were unhooked.
        }

        if (Selected == 0)
        {
            Selected = attached != 0 ? LowestBit(attached) : 1u;
        }
    }

    /// <summary>Opens, if there are winches, as they are: the driver takes a vehicle whose cables are out.</summary>
    public void Show() => IsOpen = _count > 0;

    /// <summary>
    /// T. Closed: opens. Open: unhooks the selected winches, or another hooked one when they are not; closes when
    /// nothing is left to unhook, or at once on a vehicle with a single winch.
    /// </summary>
    public WinchPanelAction Toggle()
    {
        ToDetach = 0;
        if (_count == 0)
        {
            return WinchPanelAction.None;
        }

        if (!IsOpen)
        {
            IsOpen = true;
            return WinchPanelAction.Opened;
        }

        ToDetach = (Selected & _attached) != 0 ? Selected & _attached : _attached;
        if (ToDetach != 0 && _count > 1)
        {
            return WinchPanelAction.Detach;
        }

        IsOpen = false;
        return WinchPanelAction.Closed;
    }

    /// <summary>Closes without unhooking anything (the driver leaves, another vehicle).</summary>
    public void Close()
    {
        IsOpen = false;
        Selected = 0;
    }

    /// <summary>
    /// Clicks a winch. Hooked: in and out of the selection, among the hooked ones; the last one stays. Not hooked:
    /// alone, to choose its anchor.
    /// </summary>
    public void Pick(int winch)
    {
        var bit = 1u << winch;
        if ((_attached & bit) == 0 || (Selected & ~_attached) != 0)
        {
            Selected = bit;
            return;
        }

        Selected = (Selected ^ bit) != 0 ? Selected ^ bit : bit;
    }

    /// <summary>Shift+T: each winch alone in turn, then all the hooked ones if there are several, then the first again.</summary>
    public void Cycle()
    {
        if (!IsOpen || _count < 2)
        {
            return;
        }

        var all = (1u << _count) - 1;
        var next = Selected << 1;
        var together = BitOperations.PopCount(_attached) > 1 ? _attached : 1u;
        Selected = BitOperations.PopCount(Selected) > 1 ? 1u : next > all ? together : next;
    }

    private static uint LowestBit(uint bits) => bits & (~bits + 1u);
}

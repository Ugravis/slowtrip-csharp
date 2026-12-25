using System.Numerics;

namespace Slowtrip.Gameplay.Interaction;

/// <summary>
/// Which of the actions possible now the use key runs, when there are several. Actions are bits, the lowest having the
/// highest priority: it is the one selected, until the player picks another (<see cref="Next"/>), which they keep for as
/// long as it stays possible. Allocation-free.
/// </summary>
public sealed class ActionSelector
{
    private bool _picked; // By the player.

    /// <summary>Bits of the actions possible at the last <see cref="Update"/>.</summary>
    public uint Available { get; private set; }

    /// <summary>Bit index of the action selected, or -1.</summary>
    public int Current { get; private set; } = -1;

    /// <summary>There is another action to pick.</summary>
    public bool HasOthers => BitOperations.PopCount(Available) > 1;

    /// <summary>The action <see cref="Next"/> would select; -1 without any.</summary>
    public int Following
    {
        get
        {
            if (Available == 0u)
            {
                return -1;
            }

            var after = Current >= 31 ? 0u : Available & (uint.MaxValue << (Current + 1));
            return BitOperations.TrailingZeroCount(after != 0u ? after : Available);
        }
    }

    /// <param name="available">Bits of the actions possible now.</param>
    /// <param name="using">The use key is held: the action under way stays selected, and when it ends no other starts before the key is released.</param>
    public void Update(uint available, bool @using)
    {
        Available = available;
        if (Current >= 0 && (available & (1u << Current)) == 0u)
        {
            Current = -1;
            _picked = false;
        }

        if (!@using && !_picked)
        {
            Current = available == 0u ? -1 : BitOperations.TrailingZeroCount(available);
        }
    }

    /// <summary>Selects the next possible action, by priority, then back to the first.</summary>
    public void Next()
    {
        if (HasOthers)
        {
            Current = Following;
            _picked = true;
        }
    }

    public void Clear()
    {
        Available = 0u;
        Current = -1;
        _picked = false;
    }
}

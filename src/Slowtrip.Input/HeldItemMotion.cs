using System.Numerics;
using Slowtrip.Render.Props;

namespace Slowtrip.Input;

/// <summary>
/// Takes items in hand and puts them away: the old one goes down out of sight, then the new one comes up. In hand, they follow the
/// steps a little late and breathe. Frame-rate independent, allocation-free.
/// </summary>
public struct HeldItemMotion
{
    private const float RaiseSeconds = 0.25f;
    private const float LowerSeconds = 0.15f;
    private const float LoweredBy = 0.35f; // m.
    private const float LoweredPitch = -50f * (MathF.PI / 180f); // Pointing down: the long ones leave the view too.

    private const float SidePerPace = 0.0010f; // m per m/s.
    private const float RisePerPace = 0.0008f;
    private const float Late = 0.6f; // Radians of stride behind the eyes.
    private const float DipShare = 0.3f; // Of the eyes' dip on landing.

    private const float BreathSeconds = 4f;
    private const float BreathHeight = 0.002f; // m.

    private float _raised; // 0 out of sight, 1 in hand.
    private float _breath; // Radians.

    /// <summary>The item to draw: still the old one while it goes down.</summary>
    public HeldItem Item { get; private set; }

    /// <summary>All the way up: it can be used.</summary>
    public readonly bool Ready => Item != HeldItem.None && _raised >= 1f;

    /// <summary>Where the item is from its place in hand, view space, m.</summary>
    public Vector3 Offset { get; private set; }

    /// <summary>Radians, positive points up.</summary>
    public float Pitch { get; private set; }

    /// <summary>In hand at once, and still.</summary>
    public void Snap(HeldItem item)
    {
        this = default;
        Item = item;
        _raised = item == HeldItem.None ? 0f : 1f;
    }

    /// <summary>Once per frame. <paramref name="strength"/> of the motion in hand: 0 none, 1 full; items always come and go.</summary>
    public void Update(HeldItem wanted, in FootCameraMotion walk, float strength, float dt)
    {
        if (Item != wanted)
        {
            _raised = MathF.Max(_raised - (dt / LowerSeconds), 0f);
            if (_raised == 0f)
            {
                Item = wanted;
            }
        }
        else if (Item != HeldItem.None)
        {
            _raised = MathF.Min(_raised + (dt / RaiseSeconds), 1f);
        }

        _breath = (_breath + (MathF.Tau * dt / BreathSeconds)) % MathF.Tau;
        var stride = walk.Stride - Late;
        var still = 1f - MathF.Min(walk.Pace, 1f);
        var side = MathF.Sin(stride) * SidePerPace * walk.Pace;
        var rise = (-MathF.Cos(2f * stride) * RisePerPace * walk.Pace) + (MathF.Sin(_breath) * BreathHeight * still) - (walk.Dip * DipShare);
        var lowered = 1f - (_raised * _raised * (3f - (2f * _raised)));
        Offset = new Vector3(side * strength, (rise * strength) - (lowered * LoweredBy), 0f);
        Pitch = lowered * LoweredPitch;
    }
}

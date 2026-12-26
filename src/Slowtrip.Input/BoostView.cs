using Slowtrip.Render;

namespace Slowtrip.Input;

/// <summary>
/// A wider view while the driver asks for all there is: sprinting on a bicycle, as much as running on foot (<see cref="FootCameraMotion"/>), or
/// boosting any vehicle that can; and, where asked for, a little more with the speed. Frame-rate independent, allocation-free.
/// </summary>
public struct BoostView
{
    private const float Seconds = 0.25f; // Time constant.
    private const float Boosted = 7f * (MathF.PI / 180f); // Added to the vertical field of view at full boost...
    private const float Fast = 8f * (MathF.PI / 180f); // ...and at speed...
    private const float FastFrom = 20f; // m/s, from here...
    private const float FastAt = 80f; // ...to here.

    private float _widened; // rad.

    /// <summary>How much wider the view should be, rad.</summary>
    /// <param name="boost">0 none, 1 full.</param>
    /// <param name="speed">m/s; 0 for a view that does not follow it.</param>
    public static float Widening(bool sprinting, float boost, float speed) =>
        (sprinting ? FootCameraMotion.WidestView : 0f) + (Boosted * boost) + (Fast * Math.Clamp((speed - FastFrom) / (FastAt - FastFrom), 0f, 1f));

    /// <param name="widening">See <see cref="Widening"/>.</param>
    public void Update(float widening, float dt) => _widened += (widening - _widened) * (1f - MathF.Exp(-dt / Seconds));

    /// <param name="strength">0 none, 1 full.</param>
    public readonly Camera Apply(in Camera steady, float strength)
    {
        var view = steady;
        view.FovY += _widened * strength;
        return view;
    }
}

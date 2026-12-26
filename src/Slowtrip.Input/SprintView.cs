using Slowtrip.Render;

namespace Slowtrip.Input;

/// <summary>A wider view while sprinting on a bicycle, as much as running on foot (<see cref="FootCameraMotion"/>). Frame-rate independent, allocation-free.</summary>
public struct SprintView
{
    private const float Seconds = 0.25f; // Time constant.

    private float _widened; // 0 to 1.

    public void Update(bool sprinting, float dt) => _widened += ((sprinting ? 1f : 0f) - _widened) * (1f - MathF.Exp(-dt / Seconds));

    /// <param name="strength">0 none, 1 full.</param>
    public readonly Camera Apply(in Camera steady, float strength)
    {
        var view = steady;
        view.FovY += FootCameraMotion.WidestView * _widened * strength;
        return view;
    }
}

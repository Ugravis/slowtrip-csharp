using System.Numerics;

namespace Slowtrip.Render.Lighting;

/// <summary>The beam of a flashlight held by whoever sees through a camera: one spot of <see cref="SceneLights"/>, nothing while off. Allocation-free.</summary>
public static class Flashlight
{
    private const float Range = 30f; // m.
    private const float InnerAngle = 4f * (MathF.PI / 180f);
    private const float OuterAngle = 24f * (MathF.PI / 180f);
    private const float Intensity = 0.7f; // Less than a headlamp's: held close to walls, it must not wash them out.

    private static readonly Vector3 Color = new Vector3(1f, 0.98f, 0.94f) * Intensity;

    /// <summary>
    /// From the eye and along the view, not from the hand: only so is it centred on the crosshair at any distance.
    /// False when the budget of <paramref name="lights"/> is full: add it first.
    /// </summary>
    public static bool AddTo(ref SceneLights lights, in Camera holder) =>
        lights.TryAddSpot(holder.Position, holder.Forward, Range, InnerAngle, OuterAngle, Color);
}

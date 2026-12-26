using System.Numerics;
using Slowtrip.Render;

namespace Slowtrip.Input;

/// <summary>
/// Thrown off a two-wheeler, seen by the rider: the eyes go on the way they went, down to the ground, the head tilting over, then back up on their
/// feet. The harder the fall, the lower, further and longer. Allocation-free.
/// </summary>
public struct FallView
{
    private const float Gentlest = 0.45f; // s, of the softest fall...
    private const float Hardest = 1.15f; // ...and of the hardest.
    private const float HardAt = 16f; // m/s: as hard as it gets.
    private const float DownBy = 0.4f; // Share of the time by which the eyes are at their lowest...
    private const float UpFrom = 0.58f; // ...and from which they come back up.
    private const float CutIn = 0.12f; // s from the view shown before to the rider's eyes.
    private const float LowestSoft = 0.95f; // m over the ground, the eyes in a soft fall...
    private const float LowestHard = 0.28f; // ...and in a hard one.
    private const float TiltSoft = 0.15f; // rad
    private const float TiltHard = 1.05f;
    private const float NoseDown = 0.55f; // rad, on the way down.
    private const float SlideShare = 0.45f; // s of the speed they had: how far they go...
    private const float FurthestSlide = 6f; // ...at most, m.

    private Vector3 _from;
    private Camera _before;
    private float _force;
    private float _yaw;
    private float _side;
    private float _time;
    private float _duration;

    /// <summary>Until they are back on their feet.</summary>
    public readonly bool Active => _time < _duration;

    /// <summary>s, from the blow to being on their feet.</summary>
    public readonly float Duration => _duration;

    /// <summary>How far a fall takes the rider, m, before anything stops them.</summary>
    public static float Slide(float speed) => MathF.Min(speed * SlideShare, FurthestSlide);

    /// <param name="eyes">Of the rider at the blow, world space.</param>
    /// <param name="yaw">Of the way they go, as that of a <see cref="Camera"/>.</param>
    /// <param name="speed">They had, m/s: how hard they fall.</param>
    /// <param name="side">The head goes over to the left, -1, or to the right, 1.</param>
    /// <param name="shown">The view until now: it is left at once, but not in one frame.</param>
    public void Start(Vector3 eyes, float yaw, float speed, float side, in Camera shown)
    {
        _from = eyes;
        _yaw = yaw;
        _side = side;
        _before = shown;
        _force = Math.Clamp(speed / HardAt, 0f, 1f);
        _duration = float.Lerp(Gentlest, Hardest, _force);
        _time = 0f;
    }

    public void Cancel() => _time = _duration;

    public void Update(float dt) => _time = MathF.Min(_time + dt, _duration);

    /// <summary>The view now.</summary>
    /// <param name="standing">That of the rider on their feet, where they end up: this one ends there.</param>
    /// <param name="ground">Height of the ground there.</param>
    public readonly Camera View(in Camera standing, float ground)
    {
        var t = _duration > 0f ? _time / _duration : 1f;
        var down = Ease(t / DownBy);
        var up = Ease((t - UpFrom) / (1f - UpFrom));
        var low = ground + float.Lerp(LowestSoft, LowestHard, _force);
        var view = standing;
        var slide = Math.Clamp(t / UpFrom, 0f, 1f);
        var at = Vector3.Lerp(_from, standing.Position, 1f - ((1f - slide) * (1f - slide)));
        at.Y = float.Lerp(float.Lerp(_from.Y, low, down), standing.Position.Y, up);
        view.Position = at;
        view.Yaw = _yaw + (MathF.IEEERemainder(standing.Yaw - _yaw, MathF.Tau) * up);
        view.Pitch = float.Lerp(-NoseDown * _force * MathF.Sin(MathF.PI * MathF.Min(t / UpFrom, 1f)), standing.Pitch, up);
        view.Roll = _side * float.Lerp(TiltSoft, TiltHard, _force) * down * (1f - up);

        var cut = Ease(_time / CutIn);
        if (cut < 1f)
        {
            view.Position = Vector3.Lerp(_before.Position, view.Position, cut);
            view.Yaw = _before.Yaw + (MathF.IEEERemainder(view.Yaw - _before.Yaw, MathF.Tau) * cut);
            view.Pitch = float.Lerp(_before.Pitch, view.Pitch, cut);
            view.Roll *= cut;
            view.FovY = float.Lerp(_before.FovY, view.FovY, cut);
        }

        return view;
    }

    private static float Ease(float t)
    {
        t = Math.Clamp(t, 0f, 1f);
        return t * t * (3f - (2f * t));
    }
}

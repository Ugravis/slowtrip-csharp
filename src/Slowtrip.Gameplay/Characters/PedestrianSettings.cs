namespace Slowtrip.Gameplay.Characters;

/// <summary>Body and movement of a <see cref="Pedestrian"/>. SI units; defaults are an adult on foot, a little brisk for play.</summary>
public sealed record PedestrianSettings
{
    /// <summary>Standing height, feet to top of the head.</summary>
    public float Height { get; init; } = 1.80f;

    /// <summary>Crouched height.</summary>
    public float CrouchHeight { get; init; } = 1.20f;

    /// <summary>Eyes below the top of the head.</summary>
    public float EyeBelowTop { get; init; } = 0.15f; // Eyes at 1.65 m standing, 1.05 m crouched.

    /// <summary>Radius of the body's footprint, against obstacles.</summary>
    public float Radius { get; init; } = 0.28f;

    public float WalkSpeed { get; init; } = 3.4f; // About 12 km/h.

    public float RunSpeed { get; init; } = 8f; // About 29 km/h.

    public float CrouchSpeed { get; init; } = 1.6f; // About 5.8 km/h; no running crouched.

    /// <summary>
    /// No key held (on the ground or in the air), speed decays by this rate, 1/s: the body glides
    /// speed / rate meters (0.6 m from a run, 0.25 m from a walk) and has nearly stopped in 0.25 s.
    /// </summary>
    public float StopDamping { get; init; } = 13.5f;

    /// <summary>Speed below which a glide ends, m/s.</summary>
    public float StopSpeed { get; init; } = 0.05f;

    /// <summary>Height change rate when crouching or standing up, m/s.</summary>
    public float CrouchRate { get; init; } = 3f;

    /// <summary>Apex of a jump from flat ground: 0.9 m is a 4.2 m/s take-off under 9.81 m/s².</summary>
    public float JumpHeight { get; init; } = 0.9f;

    public float Gravity { get; init; } = 9.81f;

    /// <summary>Terminal fall speed, m/s (skydiver, belly down).</summary>
    public float MaxFallSpeed { get; init; } = 55f;

    /// <summary>
    /// Ledge height taken in one stride without jumping, and how far the feet stay glued to the
    /// ground when it drops away (walking downhill).
    /// </summary>
    public float StepHeight { get; init; } = 0.35f;

    /// <summary>Steepest ground walked up, radians (45°).</summary>
    public float MaxSlope { get; init; } = MathF.PI / 4f;
}

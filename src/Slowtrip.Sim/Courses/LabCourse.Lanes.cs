using System.Numerics;

namespace Slowtrip.Sim.Courses;

/// <summary>Built obstacle lanes: ramps, slopes, bumps, steps, ditches, cones, washboard, humps, jumps.</summary>
public sealed partial class LabCourse
{
    private const float ObstacleHalfWidth = 4f; // Obstacles span the lane but its painted edges.
    private const float LaneRunIn = 10f; // Flat ground between the start line and the first obstacle.

    private const float RampLanding = 10f; // Flat landings and summits of both ramps.
    private const float RampDescent = 20f; // Way down from both summits, in degrees.

    /// <summary>
    /// Five climbs of 8 m (horizontal) at 10°, 20°, 30°, 40° and 45°, each followed by a 10 m
    /// landing (the last one is the summit, 23.65 m up), then a 20° descent to the ground.
    /// </summary>
    private float SteppedRamp(in CourseFrame f, CourseMesh solid)
    {
        const float Run = 8f;
        ReadOnlySpan<float> climbs = [10f, 20f, 30f, 40f, 45f];
        var profile = new List<Vector2> { new(LaneRunIn, 0f) };
        var v = LaneRunIn;
        var h = 0f;
        foreach (var angle in climbs)
        {
            var rise = Run * MathF.Tan(Radians(angle));
            SlopeValue(f, v + (Run * 0.5f), h + (rise * 0.5f), angle);
            v += Run;
            h += rise;
            profile.Add(new Vector2(v, h));
            v += RampLanding;
            profile.Add(new Vector2(v, h));
        }

        return Descend(f, solid, profile, v, h);
    }

    /// <summary>
    /// 60 m climb (horizontal) whose angle grows linearly to 45°: h(s) = -ln(cos(k s)) / k,
    /// k = (π/4) / 60, but held at 2° until it gets there (2.67 m), so that the ramp clears the ground
    /// right at its foot (4 cm higher all along, 26.52 m up); a 10 m summit, then a 20° descent.
    /// </summary>
    private float ContinuousRamp(in CourseFrame f, CourseMesh solid)
    {
        const float Climb = 60f;
        const float K = MathF.PI / 4f / Climb; // Slope angle, in radians, per meter.
        const float Foot = 2f * MathF.PI / 180f; // Least slope, in radians.
        const float FootRun = Foot / K;
        static float Height(float s) => s <= FootRun
            ? s * MathF.Tan(Foot)
            : (FootRun * MathF.Tan(Foot)) + ((MathF.Log(MathF.Cos(Foot)) - MathF.Log(MathF.Cos(K * s))) / K);
        var profile = new List<Vector2>();
        for (var s = 0f; s <= Climb + 1e-3f; s += 0.5f)
        {
            profile.Add(new Vector2(LaneRunIn + s, Height(s)));
        }

        foreach (var angle in (ReadOnlySpan<float>)[10f, 20f, 30f, 40f, 45f])
        {
            var s = Radians(angle) / K;
            s -= angle >= 45f ? 0.8f : 0f; // 45°: just below the top edge, clear of the 40° value.
            SlopeValue(f, LaneRunIn + s, Height(s), K * s * 180f / MathF.PI, Slope(angle));
        }

        var top = Height(Climb);
        var v = LaneRunIn + Climb + RampLanding;
        profile.Add(new Vector2(v, top));
        return Descend(f, solid, profile, v, top);
    }

    /// <summary>Closes a ramp profile with a <see cref="RampDescent"/> slope from (v, h) to the ground, builds it, and returns the lane length.</summary>
    private float Descend(in CourseFrame f, CourseMesh solid, List<Vector2> profile, float v, float h)
    {
        var down = h / MathF.Tan(Radians(RampDescent));
        SlopeValue(f, v + (down * 0.5f), h * 0.5f, -RampDescent);
        v += down;
        profile.Add(new Vector2(v, 0f));
        solid.AddProfile(f, [.. profile], -ObstacleHalfWidth, ObstacleHalfWidth, Concrete, smooth: false);
        return v + LaneRunIn;
    }

    /// <summary>Track tilted down to the left: 10° to 45°, each held 20 m, eased in between, then flat again.</summary>
    private float SideSlope(in CourseFrame f, CourseMesh solid)
    {
        const float Hold = 20f;
        const float Ease = 8f;
        const float HalfWidth = 3f;
        float[] tilts = [10f, 20f, 30f, 40f, 45f];
        var length = (tilts.Length * (Hold + Ease)) + 12f;
        float Tilt(float v)
        {
            var s = v - LaneRunIn;
            var previous = 0f;
            for (var i = 0; i < tilts.Length; i++)
            {
                var start = i * (Hold + Ease);
                if (s < start + Ease)
                {
                    return previous + ((tilts[i] - previous) * SmoothStep((s - start) / Ease));
                }

                if (s < start + Ease + Hold)
                {
                    return tilts[i];
                }

                previous = tilts[i];
            }

            return previous * (1f - SmoothStep((s - (tilts.Length * (Hold + Ease))) / 12f));
        }

        for (var i = 0; i < tilts.Length; i++)
        {
            Value(f, LaneRunIn + (i * (Hold + Ease)) + Ease + (Hold * 0.5f), Slope(tilts[i]));
        }

        // On a raised rim, so that both ends are cut square across the lane, not where the tilt clears the ground.
        var cells = (int)(length / 0.3f);
        solid.AddHeightGrid(f, -HalfWidth, HalfWidth, LaneRunIn, LaneRunIn + length, 1, cells,
            (u, v) => Rimmed((HalfWidth - u) * MathF.Tan(Radians(Tilt(v))), MathF.Min(v - LaneRunIn, LaneRunIn + length - v), 0f), Blue);
        return LaneRunIn + length + LaneRunIn;
    }

    /// <summary>
    /// Arched humps under one wheel track at a time, left and right in turn a wheelbase apart, in
    /// three heights; then arched crests across the lane at 45°.
    /// </summary>
    private float CrossAxle(in CourseFrame f, CourseMesh solid)
    {
        const float Wheelbase = 3.4f;
        const float HumpLength = 1.6f; // Along the lane.
        const float TrackCentre = 1.1f; // Hump centre, from the lane axis: under the wheels of every vehicle.
        const float HumpWidth = 2f;
        const int Humps = 12;
        const float SeriesGap = 14f;
        ReadOnlySpan<float> heights = [0.25f, 0.35f, 0.45f];
        var v = LaneRunIn;
        foreach (var height in heights)
        {
            Value(f, v + 2f, $"{height * 100f:0} cm");
            for (var k = 0; k < Humps; k++)
            {
                var side = (k & 1) == 0 ? 1f : -1f; // Left, right, left...
                var u = side * TrackCentre;
                ArchedHump(solid, f.Offset(0f, v + (k * Wheelbase)), u - (HumpWidth * 0.5f), u + (HumpWidth * 0.5f), HumpLength, height, Orange);
            }

            v += ((Humps - 1) * Wheelbase) + HumpLength + SeriesGap;
        }

        // Crests at 45° across the lane, cut square at its edges so they stay inside it.
        const float CrestWidth = HumpLength * 1.5f;
        const float Span = 2f * ObstacleHalfWidth;
        foreach (var height in heights)
        {
            Value(f, v + (Span * 0.5f), $"{height * 100f:0} cm · 45°");
            var v0 = v + CrestWidth;
            solid.AddHeightGrid(f, -ObstacleHalfWidth, ObstacleHalfWidth, v, v0 + Span + CrestWidth, (int)(Span / 0.2f), (int)((Span + (2f * CrestWidth)) / 0.2f),
                (u, vv) =>
                {
                    var across = (vv - v0 - (u + ObstacleHalfWidth)) * MathF.Sqrt(0.5f) / CrestWidth; // Crest line: v = v0 + (u + half).
                    return MathF.Abs(across) < 0.5f ? height * MathF.Cos(MathF.PI * across) : 0f;
                },
                Orange);
            v += Span + (2f * CrestWidth) + 14f;
        }

        return v + LaneRunIn;
    }

    /// <summary>Hump from u0 to u1 of <paramref name="f"/>, <paramref name="length"/> along v from its origin, arched (half sine), with flat sides.</summary>
    private static void ArchedHump(CourseMesh solid, in CourseFrame f, float u0, float u1, float length, float height, Vector3 color)
    {
        Span<Vector2> profile = stackalloc Vector2[13];
        for (var i = 0; i < profile.Length; i++)
        {
            var t = i / (profile.Length - 1f);
            profile[i] = new Vector2(length * t, height * MathF.Sin(MathF.PI * t));
        }

        solid.AddProfile(f, profile, u0, u1, color, smooth: true);
    }

    /// <summary>Isolated steps of 10 to 60 cm, then eight 20 cm stairs up, a platform, and down again.</summary>
    private float StepsAndStairs(in CourseFrame f, CourseMesh solid)
    {
        const float Block = 3f;
        const float Gap = 10f;
        const float Tread = 0.8f;
        const float Riser = 0.2f;
        const int Stairs = 8;
        var v = LaneRunIn;
        for (var i = 1; i <= 6; i++)
        {
            var h = i * 0.1f;
            Value(f, v + (Block * 0.5f), $"{i * 10} cm");
            solid.AddProfile(f, [new(v, 0f), new(v, h), new(v + Block, h), new(v + Block, 0f)], -ObstacleHalfWidth, ObstacleHalfWidth, Yellow, smooth: false);
            v += Block + Gap;
        }

        v += 5f;
        Value(f, v + 2f, $"{Stairs} × {Riser * 100f:0} cm");
        var stairs = new List<Vector2> { new(v, 0f) };
        for (var i = 1; i <= Stairs; i++)
        {
            stairs.Add(new Vector2(v, i * Riser));
            v += Tread;
            stairs.Add(new Vector2(v, i * Riser));
        }

        v += 6f - Tread; // Platform: the last tread plus the rest.
        stairs[^1] = new Vector2(v, Stairs * Riser);
        for (var i = Stairs - 1; i >= 0; i--)
        {
            stairs.Add(new Vector2(v, i * Riser));
            if (i > 0)
            {
                v += Tread;
                stairs.Add(new Vector2(v, i * Riser));
            }
        }

        solid.AddProfile(f, [.. stairs], -ObstacleHalfWidth, ObstacleHalfWidth, Yellow, smooth: false);
        return v + LaneRunIn;
    }

    /// <summary>Raised causeway with rounded dips: six sizes, three of each, from 30 cm by 4 m to 1.6 m by 12 m.</summary>
    private float Ditches(in CourseFrame f, CourseMesh solid)
    {
        const float Causeway = 1.6f;
        const float RampAngle = 12f;
        const float Between = 5f; // Flat between dips of one size.
        const float BetweenSizes = 9f;
        ReadOnlySpan<float> depths = [0.3f, 0.55f, 0.8f, 1.05f, 1.3f, 1.6f];
        ReadOnlySpan<float> lengths = [4f, 5.6f, 7.2f, 8.8f, 10.4f, 12f];
        var ramp = Causeway / MathF.Tan(Radians(RampAngle));
        var v = LaneRunIn + ramp;
        var profile = new List<Vector2> { new(LaneRunIn, 0f), new(v, Causeway) };
        v += BetweenSizes;
        for (var size = 0; size < depths.Length; size++)
        {
            Value(f, v + (lengths[size] * 0.5f), $"{depths[size] * 100f:0} cm");
            for (var k = 0; k < 3; k++)
            {
                profile.Add(new Vector2(v, Causeway));
                var steps = (int)MathF.Ceiling(lengths[size] / 0.25f);
                for (var i = 1; i <= steps; i++)
                {
                    var t = (float)i / steps;
                    profile.Add(new Vector2(v + (lengths[size] * t), Causeway - (depths[size] * 0.5f * (1f - MathF.Cos(MathF.Tau * t)))));
                }

                v += lengths[size] + (k < 2 ? Between : BetweenSizes);
            }
        }

        profile.Add(new Vector2(v, Causeway));
        v += ramp;
        profile.Add(new Vector2(v, 0f));
        solid.AddProfile(f, [.. profile], -ObstacleHalfWidth, ObstacleHalfWidth, Clay, smooth: true);
        return v + LaneRunIn;
    }

    /// <summary>Three cone gates (in axis, offset left, back in axis), then a ten-cone slalom every 18 m.</summary>
    private float LaneChange(in CourseFrame f)
    {
        const float Gate = 12f;
        const float ConeStep = 4f;
        const float SlalomStep = 18f;
        // Entry and exit in axis -2 m, the offset gate 3.5 m to the left: every cone inside the painted lane.
        ReadOnlySpan<(float V, float U, float Width)> gates = [(LaneRunIn, -2f, 3.0f), (LaneRunIn + 37f, 1.5f, 3.2f), (LaneRunIn + 74f, -2f, 3.4f)];
        foreach (var (v0, u, width) in gates)
        {
            for (var v = v0; v <= v0 + Gate + 1e-3f; v += ConeStep)
            {
                _cones.Add(f.Point(u + (width * 0.5f), v, 0f));
                _cones.Add(f.Point(u - (width * 0.5f), v, 0f));
            }
        }

        var slalom = LaneRunIn + 74f + Gate + 30f;
        Value(f, slalom, $"{SlalomStep:0} m");
        for (var i = 0; i < 10; i++)
        {
            var v = slalom + (i * SlalomStep);
            _cones.Add(f.Point(0f, v, 0f));
            Circle(f.PointXZ(0f, v), 0.35f, 0.08f, White);
        }

        return slalom + (9 * SlalomStep) + 20f;
    }

    /// <summary>Four corrugated sections, ridges higher and further apart: 4 cm every 0.5 m to 12 cm every 1.4 m.</summary>
    private float Washboard(in CourseFrame f, CourseMesh solid)
    {
        const float Section = 30f;
        const float Gap = 12f;
        ReadOnlySpan<(float Height, float Pitch)> sections = [(0.04f, 0.5f), (0.06f, 0.8f), (0.09f, 1.1f), (0.12f, 1.4f)];
        var v = LaneRunIn;
        foreach (var (height, pitch) in sections)
        {
            Value(f, v + 2f, $"{height * 100f:0} cm · {pitch:0.0} m");
            var waves = (int)MathF.Round(Section / pitch);
            var samples = waves * 8;
            var profile = new Vector2[samples + 1];
            for (var i = 0; i <= samples; i++)
            {
                var t = (float)i / samples;
                profile[i] = new Vector2(v + (waves * pitch * t), height * 0.5f * (1f - MathF.Cos(MathF.Tau * waves * t)));
            }

            solid.AddProfile(f, profile, -ObstacleHalfWidth, ObstacleHalfWidth, Steel, smooth: true);
            v += (waves * pitch) + Gap;
        }

        return v + LaneRunIn - Gap;
    }

    /// <summary>Six rounded humps of 8 to 30 cm, 45 m apart.</summary>
    private float SpeedHumps(in CourseFrame f, CourseMesh solid)
    {
        const float Length = 4f;
        const float Spacing = 45f;
        ReadOnlySpan<float> heights = [0.08f, 0.12f, 0.16f, 0.20f, 0.25f, 0.30f];
        var v = LaneRunIn + 20f;
        foreach (var height in heights)
        {
            Value(f, v + (Length * 0.5f), $"{height * 100f:0} cm");
            var profile = new Vector2[25];
            for (var i = 0; i < profile.Length; i++)
            {
                var t = i / (profile.Length - 1f);
                profile[i] = new Vector2(v + (Length * t), height * 0.5f * (1f - MathF.Cos(MathF.Tau * t)));
            }

            solid.AddProfile(f, profile, -ObstacleHalfWidth, ObstacleHalfWidth, Yellow, smooth: true);
            v += Spacing;
        }

        return v - Spacing + Length + LaneRunIn;
    }

    /// <summary>Three table-tops, 0.8 to 1.8 m: steep kicker, flat top, gentle landing, long run-ups between.</summary>
    private float Jumps(in CourseFrame f, CourseMesh solid)
    {
        const float LandingAngle = 10f;
        const float RunUp = 50f;
        ReadOnlySpan<(float Height, float Kicker, float Top)> jumps = [(0.8f, 22f, 6f), (1.2f, 25f, 8f), (1.8f, 28f, 10f)];
        var v = LaneRunIn + 30f;
        foreach (var (height, kicker, top) in jumps)
        {
            Value(f, v, $"{height:0.0} m");
            var up = height / MathF.Tan(Radians(kicker));
            var down = height / MathF.Tan(Radians(LandingAngle));
            solid.AddProfile(f, [new(v, 0f), new(v + up, height), new(v + up + top, height), new(v + up + top + down, 0f)],
                -ObstacleHalfWidth, ObstacleHalfWidth, Orange, smooth: false);
            v += up + top + down + RunUp;
        }

        return v - RunUp + 20f;
    }
}

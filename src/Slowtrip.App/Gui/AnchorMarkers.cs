using System.Numerics;
using Hexa.NET.ImGui;
using Slowtrip.Render;
using Slowtrip.Vehicles.Winching;

namespace Slowtrip.App.Gui;

/// <summary>
/// Anchors around a winch, as dots over the scene: those offered, to click on, with a ring pulsing around; in debug,
/// every one near, coloured by its verdict. Same size at any distance, seen through everything. Drawn behind the
/// panels. Allocation-free.
/// </summary>
public static class AnchorMarkers
{
    private const float Radius = 5.5f; // Unscaled, like the rest.
    private const float HoverRadius = 8f;
    private const float RingRadius = 15f; // The ring grows from the dot to this.
    private const float PickRadius = 18f;
    private const float PulsePeriod = 1.8f; // s
    private const uint DotAlpha = 0xC8;
    private const uint RingAlpha = 0x90;
    private const float LineWidth = 2.5f;
    private const uint LineAlpha = 0x90;
    private const uint White = 0x00FFFFFF; // ABGR, no alpha.

    /// <summary>The offered anchor under the cursor: the nearest mark on screen; index into <paramref name="candidates"/>, or -1.</summary>
    public static int Pick(in Camera camera, ReadOnlySpan<AnchorCandidate> candidates, Vector2 cursor)
    {
        var best = -1;
        var reach = UiTheme.Scaled(PickRadius);
        var nearest = reach * reach;
        for (var i = 0; i < candidates.Length; i++)
        {
            if (candidates[i].Verdict == AnchorVerdict.Offered && camera.Project(candidates[i].Position, ImGui.GetIO().DisplaySize, out var screen)
                && Vector2.DistanceSquared(screen, cursor) is var distance && distance < nearest)
            {
                nearest = distance;
                best = i;
            }
        }

        return best;
    }

    /// <param name="hovered">Index drawn larger, its ring still; -1 for none.</param>
    public static void Draw(in Camera camera, ReadOnlySpan<AnchorCandidate> candidates, int hovered)
    {
        var draw = ImGui.GetBackgroundDrawList();
        var pulse = (float)(ImGui.GetTime() % PulsePeriod / PulsePeriod);
        for (var i = 0; i < candidates.Length; i++)
        {
            if (candidates[i].Verdict != AnchorVerdict.Offered || !camera.Project(candidates[i].Position, ImGui.GetIO().DisplaySize, out var at))
            {
                continue;
            }

            var grown = i == hovered ? 1f : 1f - ((1f - pulse) * (1f - pulse)); // Fast, then slowing.
            var fade = i == hovered ? 1f : 1f - pulse;
            draw.AddCircle(at, UiTheme.Scaled(float.Lerp(Radius, RingRadius, grown)), White | ((uint)(RingAlpha * fade) << 24), 28, UiTheme.Scaled(2f));
            draw.AddCircleFilled(at, UiTheme.Scaled(i == hovered ? HoverRadius : Radius), White | (DotAlpha << 24), 20);
        }
    }

    /// <summary>Outline of a triangle in the scene, seen through everything, as thick as bars <paramref name="width"/> metres across.</summary>
    public static void DrawTriangle(in Camera camera, Vector3 a, Vector3 b, Vector3 c, float width)
    {
        var viewport = ImGui.GetIO().DisplaySize;
        var distance = MathF.Max(Vector3.Distance(camera.Position, (a + b + c) / 3f), camera.Near);
        var pixels = MathF.Max(width * viewport.Y / (2f * MathF.Tan(camera.FovY * 0.5f) * distance), UiTheme.Scaled(LineWidth));
        if (camera.Project(a, viewport, out var p) && camera.Project(b, viewport, out var q) && camera.Project(c, viewport, out var r))
        {
            ImGui.GetBackgroundDrawList().AddTriangle(p, q, r, White | (LineAlpha << 24), pixels);
        }
    }

    /// <summary>Straight line from the winch to an anchor on screen, through everything.</summary>
    public static void DrawLine(in Camera camera, Vector3 winch, Vector3 anchor)
    {
        var viewport = ImGui.GetIO().DisplaySize;
        if (!camera.Project(anchor, viewport, out var end))
        {
            return;
        }

        if (!camera.Project(winch, viewport, out var start))
        {
            // The winch is behind the camera: as far towards it as can be seen.
            var (seen, hidden) = (anchor, winch);
            start = end;
            for (var i = 0; i < 12; i++)
            {
                var middle = (seen + hidden) * 0.5f;
                if (camera.Project(middle, viewport, out var at))
                {
                    (seen, start) = (middle, at);
                }
                else
                {
                    hidden = middle;
                }
            }
        }

        ImGui.GetBackgroundDrawList().AddLine(start, end, White | (LineAlpha << 24), UiTheme.Scaled(LineWidth));
    }

    /// <summary>Every candidate, coloured by its verdict.</summary>
    public static void DrawVerdicts(in Camera camera, ReadOnlySpan<AnchorCandidate> candidates)
    {
        var draw = ImGui.GetBackgroundDrawList();
        foreach (ref readonly var candidate in candidates)
        {
            if (camera.Project(candidate.Position, ImGui.GetIO().DisplaySize, out var at))
            {
                draw.AddCircleFilled(at, UiTheme.Scaled(Radius), VerdictColor(candidate.Verdict), 16);
            }
        }
    }

    private static uint VerdictColor(AnchorVerdict verdict) => verdict switch
    {
        AnchorVerdict.Offered => Rgb(0x4A, 0xDE, 0x80),
        AnchorVerdict.Crowded => Rgb(0xF5, 0x9E, 0x0B),
        AnchorVerdict.OwnVehicle => Rgb(0x9C, 0xA3, 0xAF),
        _ => Rgb(0xF8, 0x71, 0x71),
    };

    private static uint Rgb(uint r, uint g, uint b) => 0xFF000000u | (b << 16) | (g << 8) | r;
}

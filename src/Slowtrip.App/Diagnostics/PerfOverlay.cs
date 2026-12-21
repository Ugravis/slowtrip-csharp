using System.Numerics;
using Hexa.NET.ImGui;
using Slowtrip.App.Localization;
using Slowtrip.App.Gui;
using Slowtrip.Render;
using Slowtrip.Render.Terrain;
using Slowtrip.Sim.Terrain;

namespace Slowtrip.App.Diagnostics;

/// <summary>How much the performance overlay shows; F1 cycles through them in declaration order.</summary>
public enum PerfOverlayMode
{
    /// <summary>FPS and a small live frame-time graph.</summary>
    Compact,

    /// <summary>Every timing, counter and the VSync toggle.</summary>
    Full,

    Hidden,
}

/// <summary>Live performance overlay (cycle with F1). Formats text into stack buffers: no allocation.</summary>
public sealed unsafe class PerfOverlay
{
    private const ImGuiWindowFlags PanelFlags = ImGuiWindowFlags.NoDecoration | ImGuiWindowFlags.AlwaysAutoResize
        | ImGuiWindowFlags.NoSavedSettings | ImGuiWindowFlags.NoFocusOnAppearing | ImGuiWindowFlags.NoNav;

    private float _perfHeight;

    public PerfOverlayMode Mode { get; set; }

    /// <summary>Compact, then Full, then Hidden, then Compact again.</summary>
    public void CycleMode() => Mode = (PerfOverlayMode)(((int)Mode + 1) % 3);

    public void Draw(FrameStats stats, GpuContext gpu, TerrainRenderer terrain, in Camera camera)
    {
        switch (Mode)
        {
            case PerfOverlayMode.Compact:
                DrawCompact(stats);
                break;
            case PerfOverlayMode.Full:
                DrawFull(stats, gpu, terrain, camera);
                break;
        }
    }

    /// <summary>
    /// Essentials only: FPS, average and worst frame time, frame-time graph with the 60 fps budget,
    /// CPU time and managed allocations of the last frame (highlighted when not zero).
    /// </summary>
    private void DrawCompact(FrameStats stats)
    {
        ImGui.SetNextWindowPos(new Vector2(10f, 10f), ImGuiCond.Always);
        ImGui.SetNextWindowBgAlpha(0.65f);
        ImGui.PushStyleVar(ImGuiStyleVar.WindowPadding, new Vector2(UiTheme.Scaled(8f), UiTheme.Scaled(6f)));
        ImGui.PushStyleVar(ImGuiStyleVar.WindowRounding, UiTheme.Scaled(6f));
        ImGui.PushStyleVar(ImGuiStyleVar.ItemSpacing, new Vector2(UiTheme.Scaled(6f), UiTheme.Scaled(3f)));
        if (ImGui.Begin("perf-compact"u8, PanelFlags))
        {
            Span<byte> buf = stackalloc byte[64];
            ImGuiText.Line(buf, $"{stats.Fps,3:F0} fps");
            ImGui.SameLine();
            ImGui.PushStyleColor(ImGuiCol.Text, UiTheme.TextDim);
            ImGuiText.Line(buf, $"{stats.AverageMs,5:F1} ms  max {stats.MaxMs,5:F1}");
            ImGui.PopStyleColor();

            FrameGraph(stats, new Vector2(UiTheme.Scaled(200f), UiTheme.Scaled(32f)));

            ImGui.PushStyleColor(ImGuiCol.Text, UiTheme.TextDim);
            ImGuiText.Line(buf, $"CPU {stats.UpdateMs + stats.RecordMs + stats.SubmitMs,5:F2} ms");
            ImGui.PopStyleColor();
            ImGui.SameLine();
            ImGui.PushStyleColor(ImGuiCol.Text, stats.AllocatedBytesLastFrame > 0 ? UiTheme.Warning : UiTheme.TextDim);
            ImGuiText.Line(buf, $"  alloc {stats.AllocatedBytesLastFrame} B");
            ImGui.PopStyleColor();
        }

        _perfHeight = ImGui.GetWindowHeight();
        ImGui.End();
        ImGui.PopStyleVar(3);
    }

    /// <summary>Frame times over 0-33 ms on the frame background, like the full panel's, with a guide line at the 60 fps budget.</summary>
    private static void FrameGraph(FrameStats stats, Vector2 size)
    {
        const float maxMs = 33.3f;
        const float budgetMs = 1000f / 60f;
        ImGui.PushStyleVar(ImGuiStyleVar.FramePadding, new Vector2(UiTheme.Scaled(2f), UiTheme.Scaled(2f)));
        fixed (float* history = stats.History)
        {
            ImGui.PlotLines("##frametime"u8, history, FrameStats.HistoryLength, stats.HistoryOffset, (byte*)null, 0f, maxMs, size);
        }

        ImGui.PopStyleVar();

        var min = ImGui.GetItemRectMin();
        var max = ImGui.GetItemRectMax();
        var pad = UiTheme.Scaled(2f);
        var y = max.Y - pad - ((max.Y - min.Y - (2f * pad)) * (budgetMs / maxMs));
        ImGui.GetWindowDrawList().AddLine(new Vector2(min.X + pad, y), new Vector2(max.X - pad, y), UiTheme.GuideU32);
    }

    private void DrawFull(FrameStats stats, GpuContext gpu, TerrainRenderer terrain, in Camera camera)
    {
        ImGui.SetNextWindowPos(new Vector2(10f, 10f), ImGuiCond.Always);
        ImGui.SetNextWindowBgAlpha(0.65f);
        if (ImGui.Begin("perf"u8, PanelFlags))
        {
            Span<byte> buf = stackalloc byte[160];

            ImGuiText.Line(buf, $"{stats.Fps,6:F1} fps   {stats.AverageMs:F2} ms  (min {stats.MinMs:F2} / max {stats.MaxMs:F2})");
            fixed (float* history = stats.History)
            {
                ImGui.PlotLines("##frametime"u8, history, FrameStats.HistoryLength, stats.HistoryOffset, "0-33 ms"u8, 0f, 33.3f, new Vector2(320f, 60f));
            }

            ImGui.Separator();
            ImGuiText.Line(buf, $"CPU update   {stats.UpdateMs,6:F2} ms");
            ImGuiText.Line(buf, $"CPU record   {stats.RecordMs,6:F2} ms");
            ImGuiText.Line(buf, $"CPU submit   {stats.SubmitMs,6:F2} ms");
            ImGuiText.Line(buf, $"Swap wait    {stats.SwapchainWaitMs,6:F2} ms");

            ImGui.Separator();
            ImGuiText.Line(buf, $"Draws {terrain.DrawCalls}   Tris {terrain.Triangles / 1000}k   Pending chunks {terrain.PendingUploads}");
            ImGuiText.Line(buf, $"Alloc/frame {stats.AllocatedBytesLastFrame} B   GC {FrameStats.Gen0Collections}/{FrameStats.Gen1Collections}/{FrameStats.Gen2Collections}");

            ImGui.Separator();
            var p = camera.Position;
            ImGuiText.Line(buf, $"Cam {p.X:F0} {p.Y:F0} {p.Z:F0}   GPU {gpu.DriverName}");

            var vsync = gpu.VSync;
            if (UiWidgets.Checkbox("VSync"u8, ref vsync))
            {
                gpu.SetVSync(vsync);
            }
        }

        _perfHeight = ImGui.GetWindowHeight();

        ImGui.End();
    }

    /// <summary>Chunk debug panel, shown only while chunk borders are visible (F3).</summary>
    public void DrawChunkInfo(ChunkDebugView view, TerrainMap map, in Camera camera)
    {
        if (!view.Visible)
        {
            return;
        }

        var top = Mode != PerfOverlayMode.Hidden ? 10f + _perfHeight + 6f : 10f;
        ImGui.SetNextWindowPos(new Vector2(10f, top), ImGuiCond.Always);
        ImGui.SetNextWindowBgAlpha(0.65f);
        if (ImGui.Begin("chunks"u8, PanelFlags))
        {
            Span<byte> buf = stackalloc byte[160];
            var s = map.Settings;
            ImGuiText.Line(buf, $"{UiText.Text(TextId.ChunksMap)} {s.ChunksX}x{s.ChunksZ} {UiText.Text(TextId.ChunksOf)} {s.ChunkCells} {UiText.Text(TextId.Cells)} ({s.WorldSizeX:F0} x {s.WorldSizeZ:F0} m)");

            var (cx, cz) = view.CameraChunk;
            if (cx < 0)
            {
                ImGui.TextUnformatted(UiText.Text(TextId.OutsideMap));
            }
            else
            {
                var p = camera.Position;
                var localX = (int)(p.X / s.CellSize) - (cx * s.ChunkCells);
                var localZ = (int)(p.Z / s.CellSize) - (cz * s.ChunkCells);
                var ground = map.SampleHeight(p.X, p.Z);
                ImGuiText.Line(buf, $"{UiText.Text(TextId.Chunk)} {cx}, {cz}   {UiText.Text(TextId.Cell)} {localX}, {localZ}   {UiText.Text(TextId.Version)} {map.GetChunk(cx, cz).Version}");
                ImGuiText.Line(buf, $"{UiText.Text(TextId.Ground)} {ground:F1} m   {UiText.Text(TextId.AboveGround)} {p.Y - ground:F1} m");
            }
        }

        ImGui.End();
    }
}

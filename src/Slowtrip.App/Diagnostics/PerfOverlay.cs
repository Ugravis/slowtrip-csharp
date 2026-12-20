using System.Numerics;
using System.Text.Unicode;
using Hexa.NET.ImGui;
using Slowtrip.Render;
using Slowtrip.Render.Terrain;
using Slowtrip.Sim.Terrain;

namespace Slowtrip.App.Diagnostics;

/// <summary>Live performance overlay (toggle with F1). Formats text into stack buffers: no allocation.</summary>
public sealed unsafe class PerfOverlay
{
    private const ImGuiWindowFlags PanelFlags = ImGuiWindowFlags.NoDecoration | ImGuiWindowFlags.AlwaysAutoResize
        | ImGuiWindowFlags.NoSavedSettings | ImGuiWindowFlags.NoFocusOnAppearing | ImGuiWindowFlags.NoNav;

    private float _perfHeight;

    public bool Visible { get; set; } = true;

    public void Draw(FrameStats stats, GpuContext gpu, TerrainRenderer terrain, in Camera camera)
    {
        if (!Visible)
        {
            return;
        }

        ImGui.SetNextWindowPos(new Vector2(10f, 10f), ImGuiCond.Always);
        ImGui.SetNextWindowBgAlpha(0.65f);
        if (ImGui.Begin("perf"u8, PanelFlags))
        {
            Span<byte> buf = stackalloc byte[160];

            Line(buf, $"{stats.Fps,6:F1} fps   {stats.AverageMs:F2} ms  (min {stats.MinMs:F2} / max {stats.MaxMs:F2})");
            fixed (float* history = stats.History)
            {
                ImGui.PlotLines("##frametime"u8, history, FrameStats.HistoryLength, stats.HistoryOffset, "0-33 ms"u8, 0f, 33.3f, new Vector2(320f, 60f));
            }

            ImGui.Separator();
            Line(buf, $"CPU update   {stats.UpdateMs,6:F2} ms");
            Line(buf, $"CPU record   {stats.RecordMs,6:F2} ms");
            Line(buf, $"CPU submit   {stats.SubmitMs,6:F2} ms");
            Line(buf, $"Swap wait    {stats.SwapchainWaitMs,6:F2} ms");

            ImGui.Separator();
            Line(buf, $"Draws {terrain.DrawCalls}   Tris {terrain.Triangles / 1000}k   Pending chunks {terrain.PendingUploads}");
            Line(buf, $"Alloc/frame {stats.AllocatedBytesLastFrame} B   GC {FrameStats.Gen0Collections}/{FrameStats.Gen1Collections}/{FrameStats.Gen2Collections}");

            ImGui.Separator();
            var p = camera.Position;
            Line(buf, $"Cam {p.X:F0} {p.Y:F0} {p.Z:F0}   GPU {gpu.DriverName}");

            var vsync = gpu.VSync;
            if (ImGui.Checkbox("VSync"u8, ref vsync))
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

        var top = Visible ? 10f + _perfHeight + 6f : 10f;
        ImGui.SetNextWindowPos(new Vector2(10f, top), ImGuiCond.Always);
        ImGui.SetNextWindowBgAlpha(0.65f);
        if (ImGui.Begin("chunks"u8, PanelFlags))
        {
            Span<byte> buf = stackalloc byte[160];
            var s = map.Settings;
            Line(buf, $"Map {s.ChunksX}x{s.ChunksZ} chunks of {s.ChunkCells} cells ({s.WorldSizeX:F0} x {s.WorldSizeZ:F0} m)");

            var (cx, cz) = view.CameraChunk;
            if (cx < 0)
            {
                Line(buf, $"Camera outside the map");
            }
            else
            {
                var p = camera.Position;
                var localX = (int)(p.X / s.CellSize) - (cx * s.ChunkCells);
                var localZ = (int)(p.Z / s.CellSize) - (cz * s.ChunkCells);
                var ground = map.SampleHeight(p.X, p.Z);
                Line(buf, $"Chunk {cx}, {cz}   cell {localX}, {localZ}   version {map.GetChunk(cx, cz).Version}");
                Line(buf, $"Ground {ground:F1} m   above ground {p.Y - ground:F1} m");
            }
        }

        ImGui.End();
    }

    private static void Line(Span<byte> buffer, [System.Runtime.CompilerServices.InterpolatedStringHandlerArgument(nameof(buffer))] ref Utf8.TryWriteInterpolatedStringHandler text)
    {
        Utf8.TryWrite(buffer, ref text, out var written);
        fixed (byte* p = buffer)
        {
            ImGui.TextUnformatted(p, p + written);
        }
    }
}

using System.Diagnostics;
using System.Numerics;
using Hexa.NET.ImGui;
using SDL;
using Slowtrip.App.Diagnostics;
using Slowtrip.App.Gui;
using Slowtrip.App.Input;
using Slowtrip.App.Platform;
using Slowtrip.Render;
using Slowtrip.Render.Debug;
using Slowtrip.Render.Gui;
using Slowtrip.Render.Terrain;
using Slowtrip.Sim;
using Slowtrip.Sim.Terrain;
using static SDL.SDL3;

namespace Slowtrip.App;

/// <summary>Owns the window and runs the main loop: input, fixed-step simulation, render.</summary>
public sealed unsafe class Game : IDisposable
{
    private const double SimStep = 1.0 / 60.0;
    private const double MaxFrameSeconds = 0.25; // Avoids the spiral of death after a stall.

    private readonly SDL_Window* _window;
    private readonly GpuContext _gpu;
    private readonly ImGuiPlatform _guiPlatform;
    private readonly UiScale _uiScale;
    private readonly ImGuiRenderer _guiRenderer;
    private readonly TerrainMap _terrain;
    private readonly TerrainRenderer _terrainRenderer;
    private readonly DebugLineRenderer _debugLines;
    private readonly ChunkDebugView _chunkDebug;
    private readonly FrameRenderer _frameRenderer;
    private readonly FreeCameraController _cameraController;
    private readonly FrameStats _stats = new();
    private readonly PerfOverlay _overlay = new();
    private readonly DevPanel _devPanel;
    private Camera _camera;
    private SimClock _clock = new(SimStep);
    private bool _running = true;
    private bool _menusWarmed;

    /// <param name="seed">Terrain seed.</param>
    public Game(bool gpuDebug, ulong seed)
    {
        if (!SDL_Init(SDL_InitFlags.SDL_INIT_VIDEO))
        {
            throw new InvalidOperationException($"SDL_Init failed: {SDL_GetError()}");
        }

        _window = SDL_CreateWindow("slowtrip", 1600, 900, SDL_WindowFlags.SDL_WINDOW_RESIZABLE | SDL_WindowFlags.SDL_WINDOW_HIGH_PIXEL_DENSITY);
        if (_window == null)
        {
            throw new InvalidOperationException($"SDL_CreateWindow failed: {SDL_GetError()}");
        }

        _gpu = new GpuContext(_window, gpuDebug);
        _guiPlatform = new ImGuiPlatform(_window);
        _uiScale = new UiScale();
        _guiRenderer = new ImGuiRenderer(_gpu);

        _terrain = TerrainGenerator.Generate(TerrainSettings.Default with { Seed = seed });
        _terrainRenderer = new TerrainRenderer(_gpu, _terrain);
        _debugLines = new DebugLineRenderer(_gpu);
        _chunkDebug = new ChunkDebugView(_terrain, _debugLines);
        _frameRenderer = new FrameRenderer(_gpu, _terrainRenderer, _debugLines, _guiRenderer);
        _cameraController = new FreeCameraController(_window);
        _devPanel = new DevPanel(_terrain.Settings);
        SyncViewWithMap();

        var center = new Vector3(_terrain.Settings.WorldSizeX * 0.5f, 0f, _terrain.Settings.WorldSizeZ * 0.5f);
        center.Y = _terrain.SampleHeight(center.X, center.Z) + 40f;
        _camera = Camera.Create(center, yaw: MathF.PI * 0.25f, pitch: -0.35f);
    }

    /// <summary>Runs until the window closes, or for <paramref name="maxSeconds"/> when positive.</summary>
    public void Run(double maxSeconds = 0)
    {
        var last = Stopwatch.GetTimestamp();
        var startedAt = last;
        while (_running)
        {
            var now = Stopwatch.GetTimestamp();
            var frameSeconds = Stopwatch.GetElapsedTime(last, now).TotalSeconds;
            last = now;
            if (maxSeconds > 0 && Stopwatch.GetElapsedTime(startedAt, now).TotalSeconds >= maxSeconds)
            {
                break;
            }

            PollEvents();

            var updateStart = Stopwatch.GetTimestamp();
            var dt = (float)Math.Min(frameSeconds, MaxFrameSeconds);
            var steps = _clock.Advance(dt);
            for (var i = 0; i < steps; i++)
            {
                // Simulation ticks go here (vehicles, terrain deformation, physics).
            }

            _cameraController.Update(ref _camera, dt);
            _chunkDebug.Update(_camera.Position);
            _guiPlatform.NewFrame(dt, _cameraController.OwnsMouse);
            if (_cameraController.Captured)
            {
                Crosshair.Draw();
            }

            _overlay.Draw(_stats, _gpu, _terrainRenderer, _camera);
            _overlay.DrawChunkInfo(_chunkDebug, _terrain, _camera);
            DrawDevPanel();
            ImGui.Render();
            var updateMs = Stopwatch.GetElapsedTime(updateStart).TotalMilliseconds;

            var timings = _frameRenderer.Render(_camera, ImGui.GetDrawData());
            _stats.Record(frameSeconds, updateMs, timings.RecordMs, timings.SwapchainWaitMs, timings.SubmitMs);
        }
    }

    public string Summary() =>
        $"avg {_stats.AverageMs:F2} ms ({_stats.Fps:F0} fps), min {_stats.MinMs:F2}, max {_stats.MaxMs:F2}, " +
        $"alloc/frame {_stats.AllocatedBytesLastFrame} B, GC {FrameStats.Gen0Collections}/{FrameStats.Gen1Collections}/{FrameStats.Gen2Collections}, " +
        $"driver {_gpu.DriverName}";

    public void SetVSync(bool enabled) => _gpu.SetVSync(enabled);

    public void ShowChunkBorders(bool visible) => _chunkDebug.Visible = visible;

    public void SetView(TerrainViewMode mode, bool contours) =>
        _terrainRenderer.View = _terrainRenderer.View with { Mode = mode, Contours = contours };

    public void Dispose()
    {
        _terrainRenderer.Dispose();
        _debugLines.Dispose();
        _guiRenderer.Dispose();
        _guiPlatform.Dispose();
        _gpu.Dispose();
        SDL_DestroyWindow(_window);
        SDL_Quit();
    }

    private void DrawDevPanel()
    {
        var speed = _cameraController.Speed;
        var view = _terrainRenderer.View;
        _devPanel.Draw(_terrain, _camera.Position, ref view, ref speed);
        _cameraController.Speed = speed;
        _terrainRenderer.View = view;
        ViewLegend.Draw(view);

        if (_devPanel.TryTakeRegenerateRequest(out var settings))
        {
            // In place: chunk versions bump and the renderer remeshes over the next frames,
            // keeping the old meshes on screen meanwhile.
            var start = Stopwatch.GetTimestamp();
            TerrainGenerator.Regenerate(_terrain, settings);
            _devPanel.LastGenerationMs = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
            SyncViewWithMap();
        }
    }

    /// <summary>Fits the views to the map: altitude ramp over its actual height range, its water level.</summary>
    private void SyncViewWithMap() => _terrainRenderer.View = _terrainRenderer.View with
    {
        AltitudeMin = MathF.Floor(_terrain.MinHeight),
        AltitudeMax = MathF.Ceiling(_terrain.MaxHeight),
        WaterLevel = _terrain.Settings.Biomes.WaterLevel,
    };

    private void PollEvents()
    {
        SDL_Event e;
        while (SDL_PollEvent(&e))
        {
            ImGuiPlatform.ProcessEvent(e, _cameraController.OwnsMouse);
            _cameraController.ProcessEvent(e, ImGuiPlatform.WantCaptureMouse);

            switch ((SDL_EventType)e.type)
            {
                case SDL_EventType.SDL_EVENT_WINDOW_FOCUS_GAINED when !_menusWarmed:
                    AppKitWarmup.PrewarmMenus(); // Moves AppKit's first-key-press cost (~100 ms) to activation.
                    _menusWarmed = true;
                    break;
                case SDL_EventType.SDL_EVENT_QUIT:
                    _running = false;
                    break;
                case SDL_EventType.SDL_EVENT_KEY_DOWN when UiZoomShortcuts.TryHandle(e.key, _uiScale):
                    break; // Repeats allowed: holding the shortcut keeps zooming.
                case SDL_EventType.SDL_EVENT_KEY_DOWN when !e.key.repeat:
                    if (e.key.scancode == SDL_Scancode.SDL_SCANCODE_F1)
                    {
                        _overlay.Visible = !_overlay.Visible;
                    }
                    else if (e.key.scancode == SDL_Scancode.SDL_SCANCODE_F2)
                    {
                        _devPanel.Visible = !_devPanel.Visible;
                    }
                    else if (e.key.scancode == SDL_Scancode.SDL_SCANCODE_F4)
                    {
                        var view = _terrainRenderer.View;
                        _terrainRenderer.View = view with { Mode = (TerrainViewMode)(((int)view.Mode + 1) % TerrainView.ModeCount) };
                    }
                    else if (e.key.scancode == SDL_Scancode.SDL_SCANCODE_F5)
                    {
                        _terrainRenderer.View = _terrainRenderer.View with { Contours = !_terrainRenderer.View.Contours };
                    }
                    else if (e.key.scancode == SDL_Scancode.SDL_SCANCODE_F3)
                    {
                        _chunkDebug.Visible = !_chunkDebug.Visible;
                    }

                    break;
            }
        }
    }
}

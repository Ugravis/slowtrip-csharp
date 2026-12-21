using System.Diagnostics;
using System.Numerics;
using Hexa.NET.ImGui;
using SDL;
using Slowtrip.App.Diagnostics;
using Slowtrip.App.Gui;
using Slowtrip.App.Input;
using Slowtrip.App.Localization;
using Slowtrip.App.Platform;
using Slowtrip.Input;
using Slowtrip.Render;
using Slowtrip.Render.Debug;
using Slowtrip.Render.Gui;
using Slowtrip.Render.Props;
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
    private readonly MapSession?[] _sessions = new MapSession?[2]; // Indexed by MapKind; created on first visit.
    private readonly DebugLineRenderer _debugLines;
    private readonly ChunkDebugView _chunkDebug;
    private readonly FrameRenderer _frameRenderer;
    private readonly FreeCameraController _cameraController;
    private readonly FrameStats _stats = new();
    private readonly PerfOverlay _overlay = new();
    private readonly DevPanel _devPanel;
    private readonly MapCameraController _mapCameraController;
    private MapSession _active;
    private Camera _flyCamera;
    private Camera _mapCamera;
    private CameraMode _cameraMode = CameraMode.Fly;
    private readonly ulong _seed; // Seed of maps generated on first visit.
    private SimClock _clock = new(SimStep);
    private bool _running = true;
    private bool _menusWarmed;

    /// <param name="map">Map to generate.</param>
    /// <param name="seed">Terrain seed.</param>
    public Game(bool gpuDebug, MapKind map, ulong seed)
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

        _seed = seed;
        _active = _sessions[(int)map] = new MapSession(_gpu, TerrainSettings.For(map) with { Seed = seed });
        _debugLines = new DebugLineRenderer(_gpu);
        _chunkDebug = new ChunkDebugView(Terrain, _debugLines);
        _frameRenderer = new FrameRenderer(_gpu, _active.TerrainRenderer, _active.PropRenderer, _debugLines, _guiRenderer);
        _cameraController = new FreeCameraController(_window);
        _mapCameraController = new MapCameraController(_window) { GroundHeight = Terrain.SampleHeight };
        UiText.Load();
        _devPanel = new DevPanel(Terrain.Settings);
        ResetCameras();
    }

    private TerrainMap Terrain => _active.Terrain;

    private Camera ActiveCamera => _cameraMode == CameraMode.Fly ? _flyCamera : _mapCamera;

    private bool CameraOwnsMouse => _cameraMode == CameraMode.Fly ? _cameraController.OwnsMouse : _mapCameraController.OwnsMouse;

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
                _active.Map.Tick((float)SimStep); // Only the shown map runs; others stay frozen.
            }

            if (_cameraMode == CameraMode.Fly)
            {
                _cameraController.Update(ref _flyCamera, dt);
            }
            else
            {
                _mapCameraController.Update(ref _mapCamera);
            }

            var camera = ActiveCamera;
            _chunkDebug.Update(camera.Position);
            _guiPlatform.NewFrame(dt, CameraOwnsMouse);
            if (_cameraMode == CameraMode.Fly && _cameraController.Captured)
            {
                Crosshair.Draw();
            }

            _overlay.Draw(_stats, _gpu, _active.TerrainRenderer, camera);
            _overlay.DrawChunkInfo(_chunkDebug, Terrain, camera);
            DrawPanels(camera.Position);
            ImGui.Render();
            var updateMs = Stopwatch.GetElapsedTime(updateStart).TotalMilliseconds;

            var timings = _frameRenderer.Render(camera, ImGui.GetDrawData());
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
        _active.TerrainRenderer.View = _active.TerrainRenderer.View with { Mode = mode, Contours = contours };

    public void Dispose()
    {
        foreach (var session in _sessions)
        {
            session?.Dispose();
        }

        _debugLines.Dispose();
        _guiRenderer.Dispose();
        _guiPlatform.Dispose();
        _gpu.Dispose();
        SDL_DestroyWindow(_window);
        SDL_Quit();
    }

    private void DrawPanels(Vector3 cameraPosition)
    {
        var mode = _cameraMode;
        var map = Terrain.Settings.Kind;
        var devPanelTop = QuickActionsPanel.Draw(ref mode, ref map, out var fitMap, _devPanel.Width) + 6f;
        SetCameraMode(mode);
        if (map != Terrain.Settings.Kind)
        {
            SwitchMap(map);
        }

        if (fitMap)
        {
            FrameMap();
        }

        var speed = _cameraController.Speed;
        var view = _active.TerrainRenderer.View;
        _devPanel.Draw(Terrain, cameraPosition, ref view, ref speed, devPanelTop);
        _cameraController.Speed = speed;
        _active.TerrainRenderer.View = view;
        ViewLegend.Draw(view);

        if (_devPanel.TryTakeRegenerateRequest(out var settings))
        {
            Regenerate(settings);
        }
    }

    /// <summary>
    /// Shows another map. The current one stays resident and frozen with its camera poses; the
    /// other is generated on its first visit (same seed), then found exactly as it was left.
    /// </summary>
    private void SwitchMap(MapKind map)
    {
        var previous = _active;
        previous.Views = new CameraViews(_flyCamera, _mapCamera, _mapCameraController.Pose);
        _mapCameraController.Cancel();

        var start = Stopwatch.GetTimestamp();
        _active = _sessions[(int)map] ??= new MapSession(_gpu, TerrainSettings.For(map) with { Seed = _seed });
        _devPanel.LastGenerationMs = Stopwatch.GetElapsedTime(start).TotalMilliseconds;

        // View mode and contours are a global preference; the rest of the view is per map.
        var view = previous.TerrainRenderer.View;
        _active.TerrainRenderer.View = _active.TerrainRenderer.View with { Mode = view.Mode, Contours = view.Contours };
        _frameRenderer.Bind(_active.TerrainRenderer, _active.PropRenderer);
        _chunkDebug.Bind(Terrain);
        _mapCameraController.GroundHeight = Terrain.SampleHeight;
        _devPanel.Reset(Terrain.Settings);

        if (_active.Views is { } views)
        {
            _flyCamera = views.Fly;
            _mapCamera = views.Map;
            _mapCameraController.Pose = views.MapOrbit;
        }
        else
        {
            ResetCameras();
        }
    }

    /// <summary>Default views: fly camera above the spawn, map camera framing the whole map.</summary>
    private void ResetCameras()
    {
        var center = new Vector3(Terrain.Settings.WorldSizeX * 0.5f, 0f, Terrain.Settings.WorldSizeZ * 0.5f);
        center.Y = Terrain.SampleHeight(center.X, center.Z) + 40f;
        _flyCamera = Camera.Create(center, yaw: MathF.PI * 0.25f, pitch: -0.35f);
        _mapCamera = Camera.Create(center, yaw: 0f, pitch: MapCameraLogic.MinPitch);
        FrameMap();
    }

    /// <summary>
    /// Regenerates the shown map in place: chunk versions bump and the renderer remeshes over the
    /// next frames, keeping the old meshes on screen meanwhile.
    /// </summary>
    private void Regenerate(in TerrainSettings settings)
    {
        var start = Stopwatch.GetTimestamp();
        _active.Regenerate(settings);
        _devPanel.LastGenerationMs = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
    }

    /// <summary>Switches controller: Fly keeps its last pose and starts with a free cursor; Map has no fog.</summary>
    private void SetCameraMode(CameraMode mode)
    {
        if (mode == _cameraMode)
        {
            return;
        }

        if (mode == CameraMode.Map)
        {
            _cameraController.ReleaseCursor();
        }
        else
        {
            _mapCameraController.Cancel();
        }

        _cameraMode = mode;
        _frameRenderer.FogDensity = mode == CameraMode.Map ? 0f : FrameRenderer.DefaultFogDensity;
    }

    /// <summary>Map camera: top-down view of the whole map.</summary>
    private void FrameMap()
    {
        var s = Terrain.Settings;
        var height = (Terrain.MinHeight + Terrain.MaxHeight) * 0.5f;
        _mapCameraController.Frame(Vector2.Zero, new Vector2(s.WorldSizeX, s.WorldSizeZ), height, _mapCamera.FovY);
    }

    private void PollEvents()
    {
        SDL_Event e;
        while (SDL_PollEvent(&e))
        {
            ImGuiPlatform.ProcessEvent(e, CameraOwnsMouse);
            if (_cameraMode == CameraMode.Fly)
            {
                _cameraController.ProcessEvent(e, ImGuiPlatform.WantCaptureMouse);
            }
            else
            {
                _mapCameraController.ProcessEvent(e, ImGuiPlatform.WantCaptureMouse);
            }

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
                        _overlay.CycleMode();
                    }
                    else if (e.key.scancode == SDL_Scancode.SDL_SCANCODE_F2)
                    {
                        _devPanel.Visible = !_devPanel.Visible;
                    }
                    else if (e.key.scancode == SDL_Scancode.SDL_SCANCODE_F4)
                    {
                        var view = _active.TerrainRenderer.View;
                        _active.TerrainRenderer.View = view with { Mode = (TerrainViewMode)(((int)view.Mode + 1) % TerrainView.ModeCount) };
                    }
                    else if (e.key.scancode == SDL_Scancode.SDL_SCANCODE_F5)
                    {
                        _active.TerrainRenderer.View = _active.TerrainRenderer.View with { Contours = !_active.TerrainRenderer.View.Contours };
                    }
                    else if (e.key.scancode == SDL_Scancode.SDL_SCANCODE_F6)
                    {
                        SetCameraMode(_cameraMode == CameraMode.Fly ? CameraMode.Map : CameraMode.Fly);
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

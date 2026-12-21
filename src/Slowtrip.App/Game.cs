using System.Diagnostics;
using System.Numerics;
using Hexa.NET.ImGui;
using SDL;
using Slowtrip.App.Diagnostics;
using Slowtrip.App.Gui;
using Slowtrip.App.Input;
using Slowtrip.App.Localization;
using Slowtrip.App.Platform;
using Slowtrip.App.Vehicles;
using Slowtrip.Input;
using Slowtrip.Render;
using Slowtrip.Render.Debug;
using Slowtrip.Render.Gui;
using Slowtrip.Render.Props;
using Slowtrip.Render.Terrain;
using Slowtrip.Render.Text;
using Slowtrip.Sim;
using Slowtrip.Sim.Terrain;
using Slowtrip.Vehicles.Simulation;
using static SDL.SDL3;

namespace Slowtrip.App;

/// <summary>Owns the window and runs the main loop: input, fixed-step simulation, render.</summary>
public sealed unsafe class Game : IDisposable
{
    private const double SimStep = 1.0 / 120.0; // Vehicle suspensions and tires need 120 Hz to stay stiff and stable.
    private const double MaxFrameSeconds = 0.25; // Avoids the spiral of death after a stall.

    private readonly SDL_Window* _window;
    private readonly GpuContext _gpu;
    private readonly ImGuiPlatform _guiPlatform;
    private readonly UiScale _uiScale;
    private readonly ImGuiRenderer _guiRenderer;
    private readonly MapSession?[] _sessions = new MapSession?[2]; // Indexed by MapKind; created on first visit.
    private readonly DebugLineRenderer _debugLines;
    private readonly LabelRenderer _labels;
    private readonly ChunkDebugView _chunkDebug;
    private readonly DebugLineRenderer _colliderLines;
    private readonly DebugLineRenderer _terrainColliderLines;
    private readonly ColliderDebugView _colliderDebug;
    private readonly FrameRenderer _frameRenderer;
    private readonly FreeCameraController _cameraController;
    private readonly FrameStats _stats = new();
    private readonly PerfOverlay _overlay = new();
    private readonly DevPanel _devPanel;
    private readonly MapCameraController _mapCameraController;
    private readonly PlayerController _player;
    private readonly VehicleCatalog _catalog;
    private MapSession _active;
    private Camera _flyCamera;
    private Camera _mapCamera;
    private CameraMode _cameraMode = CameraMode.Player;
    private readonly ulong _seed; // Seed of maps generated on first visit.
    private SimClock _clock = new(SimStep);
    private bool _running = true;
    private bool _menusWarmed;
    private bool _captureOnFocus = true; // macOS ignores relative mode before the window has focus.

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
        _catalog = VehicleCatalog.Load();
        _active = _sessions[(int)map] = new MapSession(_gpu, TerrainSettings.For(map) with { Seed = seed }, _catalog);
        _debugLines = new DebugLineRenderer(_gpu);
        _labels = new LabelRenderer(_gpu);
        _chunkDebug = new ChunkDebugView(Terrain, _debugLines);
        _colliderLines = new DebugLineRenderer(_gpu, 8_192, overlay: true);
        _terrainColliderLines = new DebugLineRenderer(_gpu, 8_192);
        _colliderDebug = new ColliderDebugView(_terrainColliderLines, _colliderLines);
        _frameRenderer = new FrameRenderer(_gpu, _active.TerrainRenderer, _active.PropRenderer, [_debugLines, _terrainColliderLines, _colliderLines], _labels, _guiRenderer);
        _frameRenderer.Bind(_active.TerrainRenderer, _active.PropRenderer, _active.VehicleRenderer);
        _cameraController = new FreeCameraController(_window);
        _player = new PlayerController(_window, _active);
        _cameraController.ReleaseCursor(); // Starts in the vehicle: its camera owns the cursor.
        _player.Capture(); // Again on first focus: see _captureOnFocus.
        _active.Fleet.Enter();
        _mapCameraController = new MapCameraController(_window) { GroundHeight = Terrain.SampleHeight };
        UiText.Load();
        _devPanel = new DevPanel(Terrain.Settings);
        ResetCameras();
    }

    private TerrainMap Terrain => _active.Terrain;

    private Camera ActiveCamera => _cameraMode switch
    {
        CameraMode.Player => _player.Camera,
        CameraMode.Fly => _flyCamera,
        _ => _mapCamera,
    };

    private bool CameraOwnsMouse => _cameraMode switch
    {
        CameraMode.Player => _player.OwnsMouse,
        CameraMode.Fly => _cameraController.OwnsMouse,
        _ => _mapCameraController.OwnsMouse,
    };

    private Vehicle ActiveVehicle => _active.Fleet.Active;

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
            if (_cameraMode == CameraMode.Player)
            {
                _player.ReadInput(!ImGui.GetIO().WantCaptureKeyboard);
            }
            else
            {
                _player.ClearInput();
            }

            var steps = _clock.Advance(dt);
            for (var i = 0; i < steps; i++)
            {
                _active.Tick((float)SimStep); // Only the shown map runs; others stay frozen.
            }

            var alpha = (float)_clock.Alpha;
            _player.UpdateCameras(alpha, dt, _cameraMode == CameraMode.Player);
            if (_cameraMode == CameraMode.Fly)
            {
                _cameraController.Update(ref _flyCamera, dt);
            }
            else if (_cameraMode == CameraMode.Map)
            {
                _mapCameraController.Update(ref _mapCamera);
            }

            _active.VehicleRenderer.ShowCenterOfMass = _devPanel.ShowCenterOfMass;
            _active.VehicleRenderer.Build(_active.Fleet.Vehicles, alpha, ref _frameRenderer.Lights);

            var camera = ActiveCamera;
            if (_chunkDebug.Visible != _devPanel.ShowChunks)
            {
                _chunkDebug.Visible = _devPanel.ShowChunks; // Setter forces a rebuild: only on change.
            }

            _chunkDebug.Update(camera.Position);
            _colliderDebug.ShowBodies = _devPanel.ShowColliders;
            _colliderDebug.ShowTerrain = _devPanel.ShowTerrainColliders;
            _colliderDebug.Update(_active, alpha, camera.Position);
            _guiPlatform.NewFrame(dt, CameraOwnsMouse);
            if ((_cameraMode == CameraMode.Fly && _cameraController.Captured) || (_cameraMode == CameraMode.Player && _player.OnFoot && _player.Captured))
            {
                Crosshair.Draw();
            }

            if (_cameraMode == CameraMode.Player)
            {
                DrawPlayerUi(camera);
            }

            _overlay.Draw(_stats, _gpu, _active.TerrainRenderer, camera);
            _overlay.DrawChunkInfo(_chunkDebug, Terrain, camera);
            DrawPanels(camera.Position);
            _labels.Begin(camera.Position, UiFonts.Bold); // Inside the ImGui frame: may bake glyphs.
            _active.AddParkingLabels(_labels);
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

    public void ShowChunkBorders(bool visible) => _devPanel.ShowChunks = visible;

    public void ShowColliders(bool visible) => _devPanel.ShowColliders = visible;

    public void SetView(TerrainViewMode mode, bool contours) =>
        _active.TerrainRenderer.View = _active.TerrainRenderer.View with { Mode = mode, Contours = contours };

    public void Dispose()
    {
        foreach (var session in _sessions)
        {
            session?.Dispose();
        }

        _debugLines.Dispose();
        _colliderLines.Dispose();
        _terrainColliderLines.Dispose();
        _labels.Dispose();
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
        previous.Fleet.Leave(); // Its vehicle freezes until the player comes back.
        _mapCameraController.Cancel();

        var start = Stopwatch.GetTimestamp();
        _active = _sessions[(int)map] ??= new MapSession(_gpu, TerrainSettings.For(map) with { Seed = _seed }, _catalog);
        _devPanel.LastGenerationMs = Stopwatch.GetElapsedTime(start).TotalMilliseconds;

        // View mode and contours are a global preference; the rest of the view is per map.
        var view = previous.TerrainRenderer.View;
        _active.TerrainRenderer.View = _active.TerrainRenderer.View with { Mode = view.Mode, Contours = view.Contours };
        _frameRenderer.Bind(_active.TerrainRenderer, _active.PropRenderer, _active.VehicleRenderer);
        _chunkDebug.Bind(Terrain);
        _mapCameraController.GroundHeight = Terrain.SampleHeight;
        _player.Bind(_active);
        _devPanel.Reset(Terrain.Settings);
        if (_cameraMode == CameraMode.Player && !_active.OnFoot)
        {
            _active.Fleet.Enter();
        }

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

    /// <summary>
    /// Cmd+R (Ctrl+R): the shown map back to its starting state, driving the start vehicle. The
    /// terrain is kept: nothing in the game changes it.
    /// </summary>
    private void ResetMap()
    {
        _active.Reset();
        SetCameraMode(CameraMode.Player);
        _player.OnVehicleChanged();
        _player.Capture();
        ResetCameras();
    }

    /// <summary>
    /// Switches controller. Fly starts from the player's view when leaving it, else keeps its last
    /// pose. Player and Fly start with the cursor captured (pointer mode); Map has a free cursor and
    /// no fog. Leaving the player camera at the wheel leaves the vehicle, which freezes
    /// (<see cref="Slowtrip.Vehicles.VehicleFleet.Leave"/>); coming back takes the wheel again, or
    /// finds the player on foot where they were.
    /// </summary>
    private void SetCameraMode(CameraMode mode)
    {
        if (mode == _cameraMode)
        {
            return;
        }

        if (_cameraMode == CameraMode.Fly)
        {
            _cameraController.ReleaseCursor();
        }
        else if (_cameraMode == CameraMode.Player)
        {
            _player.ReleaseCursor();
            _active.Fleet.Leave();
        }

        _mapCameraController.Cancel();
        if (mode == CameraMode.Fly && _cameraMode == CameraMode.Player)
        {
            _flyCamera = _player.Camera;
            _flyCamera.Roll = 0f;
        }

        _cameraMode = mode;
        if (mode == CameraMode.Player)
        {
            if (!_active.OnFoot)
            {
                _active.Fleet.Enter();
            }

            _player.Capture();
        }
        else if (mode == CameraMode.Fly)
        {
            _cameraController.Capture();
        }

        _frameRenderer.FogDensity = mode == CameraMode.Map ? 0f : FrameRenderer.DefaultFogDensity;
    }

    /// <summary>Map camera: top-down view of the whole map.</summary>
    private void FrameMap()
    {
        var s = Terrain.Settings;
        var height = (Terrain.MinHeight + Terrain.MaxHeight) * 0.5f;
        _mapCameraController.Frame(Vector2.Zero, new Vector2(s.WorldSizeX, s.WorldSizeZ), height, _mapCamera.FovY);
    }

    /// <summary>
    /// F: player/fly camera; leaving fly with F drops the player on foot right there (they fall).
    /// Shift+F or Cmd+F (Ctrl+F): back to the player where they were. Tab, shift+Tab: next/previous
    /// vehicle (not on foot). R: recover (upright, dropped from 1.5 m). At the wheel: I engine,
    /// P parking brake, L headlights, V chase/cockpit view, C get out. On foot: E get in, Space jump.
    /// </summary>
    private void HandleGameKey(SDL_Scancode key, SDL_Keymod mod)
    {
        var player = _cameraMode == CameraMode.Player;
        var driving = player && !_active.OnFoot;
        if (player && _player.HandleKey(key))
        {
            return;
        }

        switch (key)
        {
            case SDL_Scancode.SDL_SCANCODE_F when player:
                SetCameraMode(CameraMode.Fly);
                break;
            case SDL_Scancode.SDL_SCANCODE_F:
                var back = (mod & (SDL_Keymod.SDL_KMOD_SHIFT | SDL_Keymod.SDL_KMOD_GUI | SDL_Keymod.SDL_KMOD_CTRL)) != 0;
                if (_cameraMode == CameraMode.Fly && !back)
                {
                    _player.DropAt(_flyCamera);
                }

                SetCameraMode(CameraMode.Player);
                break;
            case SDL_Scancode.SDL_SCANCODE_TAB when !_active.OnFoot:
                _active.Fleet.SelectNext((mod & SDL_Keymod.SDL_KMOD_SHIFT) != 0 ? -1 : 1);
                _player.OnVehicleChanged();
                break;
            case SDL_Scancode.SDL_SCANCODE_I when driving:
                ActiveVehicle.ToggleEngine();
                break;
            case SDL_Scancode.SDL_SCANCODE_P when driving:
                ActiveVehicle.ToggleHandbrake();
                break;
            case SDL_Scancode.SDL_SCANCODE_L when driving:
                _active.Fleet.ToggleHeadlights(ActiveVehicle);
                break;
            case SDL_Scancode.SDL_SCANCODE_R:
                _active.Fleet.Recover(ActiveVehicle);
                break;
        }
    }

    /// <summary>At the wheel, the vehicle HUD; on foot, the prompt of what the player faces.</summary>
    private void DrawPlayerUi(in Camera camera)
    {
        if (!_player.OnFoot)
        {
            HandleHudClicks(VehicleHud.Draw(ActiveVehicle, UiText.Text(_catalog.NameOf(ActiveVehicle.Definition))));
        }
        else if (_player.TryGetPromptAnchor(out var anchor) && camera.Project(anchor, ImGui.GetIO().DisplaySize, out var screen))
        {
            InteractionPrompt.Draw(screen, "E"u8, UiText.Text(TextId.InteractDrive));
        }
    }

    /// <summary>HUD lights act like their keys: I, P, L.</summary>
    private void HandleHudClicks(VehicleHudActions clicked)
    {
        if ((clicked & VehicleHudActions.Engine) != 0)
        {
            ActiveVehicle.ToggleEngine();
        }

        if ((clicked & VehicleHudActions.Handbrake) != 0)
        {
            ActiveVehicle.ToggleHandbrake();
        }

        if ((clicked & VehicleHudActions.Headlights) != 0)
        {
            _active.Fleet.ToggleHeadlights(ActiveVehicle);
        }
    }

    private void PollEvents()
    {
        SDL_Event e;
        while (SDL_PollEvent(&e))
        {
            ImGuiPlatform.ProcessEvent(e, CameraOwnsMouse);
            switch (_cameraMode)
            {
                case CameraMode.Player:
                    _player.ProcessEvent(e, ImGuiPlatform.WantCaptureMouse);
                    break;
                case CameraMode.Fly:
                    _cameraController.ProcessEvent(e, ImGuiPlatform.WantCaptureMouse);
                    break;
                default:
                    _mapCameraController.ProcessEvent(e, ImGuiPlatform.WantCaptureMouse);
                    break;
            }

            switch ((SDL_EventType)e.type)
            {
                case SDL_EventType.SDL_EVENT_WINDOW_FOCUS_GAINED:
                    if (!_menusWarmed)
                    {
                        AppKitWarmup.PrewarmMenus(); // Moves AppKit's first-key-press cost (~100 ms) to activation.
                        _menusWarmed = true;
                    }

                    if (_captureOnFocus)
                    {
                        _captureOnFocus = false;
                        if (_cameraMode == CameraMode.Player)
                        {
                            _player.Capture();
                        }
                    }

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
                    else if (e.key.scancode == SDL_Scancode.SDL_SCANCODE_F3)
                    {
                        _devPanel.ShowChunks = !_devPanel.ShowChunks;
                    }
                    else if (e.key.scancode == SDL_Scancode.SDL_SCANCODE_F7)
                    {
                        _devPanel.ShowColliders = !_devPanel.ShowColliders;
                    }
                    else if (e.key.scancode == SDL_Scancode.SDL_SCANCODE_F6)
                    {
                        SetCameraMode(_cameraMode == CameraMode.Map ? CameraMode.Fly : CameraMode.Map);
                    }
                    else if (e.key.scancode == SDL_Scancode.SDL_SCANCODE_R && (e.key.mod & (SDL_Keymod.SDL_KMOD_GUI | SDL_Keymod.SDL_KMOD_CTRL)) != 0)
                    {
                        ResetMap();
                    }
                    else if (!ImGui.GetIO().WantCaptureKeyboard)
                    {
                        HandleGameKey(e.key.scancode, e.key.mod);
                    }

                    break;
            }
        }
    }
}

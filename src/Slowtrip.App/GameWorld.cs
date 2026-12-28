using System.Diagnostics;
using System.Numerics;
using Hexa.NET.ImGui;
using SDL;
using Slowtrip.App.Diagnostics;
using Slowtrip.App.Gui;
using Slowtrip.App.Input;
using Slowtrip.App.Localization;
using Slowtrip.App.Vehicles;
using Slowtrip.Gameplay.Stats;
using Slowtrip.Input;
using Slowtrip.Render;
using Slowtrip.Render.Debug;
using Slowtrip.Render.Props;
using Slowtrip.Render.Terrain;
using Slowtrip.Render.Text;
using Slowtrip.Render.Vehicles;
using Slowtrip.Sim;
using Slowtrip.Sim.Terrain;
using Slowtrip.Vehicles.Interiors;
using Slowtrip.Vehicles.Simulation;

namespace Slowtrip.App;

/// <summary>
/// A game in progress: maps, player, cameras, fixed-step simulation, statistics, in-game UI and dev
/// tools. Created when the player first presses Play; the shell (<see cref="Game"/>) freezes it by
/// no longer calling <see cref="Update"/>.
/// </summary>
public sealed unsafe partial class GameWorld : IDisposable
{
    private const double SimStep = 1.0 / 120.0; // Vehicle suspensions and tires need 120 Hz to stay stiff and stable.

    private readonly GpuContext _gpu;
    private readonly FrameRenderer _frameRenderer;
    private readonly MapSession?[] _sessions = new MapSession?[2]; // Indexed by MapKind; created on first visit.
    private readonly DebugLineRenderer _debugLines;
    private readonly LabelRenderer _labels;
    private readonly ChunkDebugView _chunkDebug;
    private readonly DebugLineRenderer _colliderLines;
    private readonly DebugLineRenderer _terrainColliderLines;
    private readonly ColliderDebugView _colliderDebug;
    private readonly FreeCameraController _cameraController;
    private readonly PerfOverlay _overlay = new();
    private Vehicle? _columnVehicle; // The left column is about this one: a few frames behind the driven one.
    private int _columnFrame; // ImGui's, when it was last drawn.
    private readonly ControlsHud _controlsHud = new();
    private readonly DevPanel _devPanel;
    private readonly MapCameraController _mapCameraController;
    private readonly PlayerController _player;
    private readonly VehicleCatalog _catalog;
    private readonly MapKind _startMap;
    private readonly ulong _seed; // Seed of maps generated on first visit.
    private MapSession _active;
    private Camera _flyCamera;
    private Camera _mapCamera;
    private CameraMode _cameraMode = CameraMode.Player;
    private SimClock _clock = new(SimStep);
    private PlayStats _stats;
    private bool _captureOnResume;
    private readonly bool _keepQuickMenuOpen;

    public GameWorld(SDL_Window* window, GpuContext gpu, FrameRenderer frameRenderer, UiScale uiScale, GameOptions options)
    {
        _gpu = gpu;
        _frameRenderer = frameRenderer;
        _seed = options.Seed;
        _startMap = options.Map;
        _keepQuickMenuOpen = options.ShowQuickMenu;
        _catalog = VehicleCatalog.Load();
        _active = _sessions[(int)_startMap] = new MapSession(_gpu, TerrainSettings.For(_startMap) with { Seed = _seed }, _catalog);
        _debugLines = new DebugLineRenderer(_gpu);
        _frameRenderer.Cables = _cables = new CableRenderer(_gpu);
        _frameRenderer.HeldItem = _heldItem = new HeldItemRenderer(_gpu);
        _labels = new LabelRenderer(_gpu);
        _chunkDebug = new ChunkDebugView(Terrain, _debugLines);
        _colliderLines = new DebugLineRenderer(_gpu, 8_192, overlay: true);
        _terrainColliderLines = new DebugLineRenderer(_gpu, 8_192);
        _colliderDebug = new ColliderDebugView(_terrainColliderLines, _colliderLines);
        _frameRenderer.BindOverlays([_debugLines, _terrainColliderLines, _colliderLines], _labels);
        _frameRenderer.Bind(_active.TerrainRenderer, _active.PropRenderer, _active.VehicleRenderer, _active.CourseRenderer, _active.GroundText, _active.ShellRenderer);
        _cameraController = new FreeCameraController(window);
        _player = new PlayerController(window, _active);
        _cameraController.ReleaseCursor(); // Starts in the vehicle: its camera owns the cursor.
        _active.Fleet.Enter();
        _mapCameraController = new MapCameraController(window) { GroundHeight = Terrain.SampleHeight };
        _devPanel = new DevPanel(Terrain.Settings, uiScale, frameRenderer.Sun)
        {
            ShowChunks = options.ShowChunks,
            ShowColliders = options.ShowColliders,
            ShowAnchors = options.ShowAnchors,
        };
        _active.TerrainRenderer.View = _active.TerrainRenderer.View with { Mode = options.View, Contours = options.Contours };
        ResetCameras();
        if (options.StartAtWinches)
        {
            StartAtWinches();
        }

        if (options.StartVehicle != null || options.StartWithTrailer != null)
        {
            StartWith(options.StartVehicle, options.StartWithTrailer);
        }

        if (options.StartWithTowBar != null)
        {
            StartWithTowBar(options.StartWithTowBar);
        }

        if (options.StartLoaded.Length > 0)
        {
            StartLoaded(options.StartLoaded);
        }

        if (options.StartWithRamps)
        {
            ToggleRamps();
        }

        if (options.StartTipped)
        {
            ActiveVehicle.Tipper?.Raise(1f);
        }

        if (options.StartFolded)
        {
            ActiveVehicle.Fold(1f);
        }

        if (options.StartOnTracks)
        {
            ActiveVehicle.FitTracks(false); // On already in the Lab.
            ActiveVehicle.ToggleBogieTracks();
        }

        if (options.StartAtCargo)
        {
            StartAtCargo();
        }

        if (options.StartInside)
        {
            StartInside();
        }

        if (options.StartHolding != HeldItem.None || options.StartFlying)
        {
            StartHolding(options.StartHolding, options.StartFlying);
        }

        if (options.StartEngine)
        {
            ActiveVehicle.ToggleIgnition();
        }
    }

    /// <summary>Statistics of the current game.</summary>
    public ref readonly PlayStats Stats => ref _stats;

    public Camera Camera => _cameraMode switch
    {
        CameraMode.Player => _player.Camera,
        CameraMode.Fly => _flyCamera,
        _ => _mapCamera,
    };

    /// <summary>True when the game takes the mouse (quick menu, camera captured or dragging): ImGui then ignores it.</summary>
    public bool OwnsMouse => _quickMenu.IsOpen || CameraOwnsMouse;

    private bool CameraOwnsMouse => _cameraMode switch
    {
        CameraMode.Player => _player.OwnsMouse,
        CameraMode.Fly => _cameraController.OwnsMouse,
        _ => _mapCameraController.OwnsMouse,
    };

    /// <summary>True while the cursor is captured: Escape then frees it instead of pausing.</summary>
    public bool CursorCaptured => _cameraMode switch
    {
        CameraMode.Player => _player.Captured,
        CameraMode.Fly => _cameraController.Captured,
        _ => false,
    };

    private TerrainMap Terrain => _active.Terrain;

    private bool _blueprintsAsked;

    /// <summary>True once after a click on one of the HUD's blueprint buttons: the shell opens them.</summary>
    public bool TakeBlueprintRequest()
    {
        var asked = _blueprintsAsked;
        _blueprintsAsked = false;
        return asked;
    }

    /// <summary>The vehicle driven, or the last one.</summary>
    public Vehicle PlayerVehicle => ActiveVehicle;

    private Vehicle ActiveVehicle => _active.Fleet.Active;

    /// <summary>Input, fixed-step simulation and cameras for one frame of <paramref name="dt"/> seconds.</summary>
    /// <param name="keyboardFree">False when the UI takes the keyboard: no driving or walking input.</param>
    public void Update(float dt, bool keyboardFree)
    {
        if (_cameraMode == CameraMode.Player)
        {
            _player.ReadInput(keyboardFree && !_exchange.IsOpen, clicksFree: !_quickMenu.IsOpen && !_exchange.IsOpen);
        }
        else
        {
            _player.ClearInput();
        }

        WatchStrappedPedals();
        _active.UpdateActions();
        UpdateWinches(keyboardFree);
        UpdateTowBar();
        _frameTime = dt;
        var steps = _clock.Advance(dt);
        for (var i = 0; i < steps; i++)
        {
            _active.Tick((float)SimStep); // Only the shown map runs; others stay frozen.
            RecordStats((float)SimStep);
        }

        if (_active.TakeFall())
        {
            _player.OnThrown();
            _fallToast.Show();
        }

        if (_rescueToast.Notice(_active.Fleet))
        {
            _player.OnVehicleChanged(); // Cameras jump with the vehicle.
        }

        _player.UpdateCameras((float)_clock.Alpha, dt, _cameraMode == CameraMode.Player);
        if (_cameraMode == CameraMode.Fly)
        {
            _cameraController.Update(ref _flyCamera, dt);
            _player.PickTarget(_flyCamera);
        }
        else if (_cameraMode == CameraMode.Map)
        {
            _mapCameraController.Update(ref _mapCamera);
        }
    }

    private readonly DamageNotice _damageNotice = new();
    private readonly IgnitionToast _ignitionToast = new();
    private readonly TrailerToast _trailerToast = new();
    private readonly StrappedToast _strappedToast = new();
    private readonly RescueToast _rescueToast = new();
    private readonly FallToast _fallToast = new();
    private float _frameTime; // s, last shown frame's.

    /// <summary>Scene buffers of the frame: vehicles, lights, debug lines. Also while paused.</summary>
    public void PrepareScene()
    {
        var alpha = (float)_clock.Alpha;
        var camera = Camera;
        var fleet = _active.Fleet;
        var driver = new DrivenVehicle(fleet.Driving ? fleet.ActiveIndex : -1, _cameraMode == CameraMode.Player && _player.InCockpit);
        ref var lights = ref _frameRenderer.Lights;
        lights.Clear();
        PrepareHeldItem(camera, ref lights);
        _active.VehicleRenderer.Build(fleet.All, driver, _active.Physics, camera.Position, alpha, _frameTime, ref lights);
        _frameTime = 0f; // Paused, no time passes for them.
        _active.UpdateProps();
        PrepareCables(alpha);

        if (_chunkDebug.Visible != _devPanel.ShowChunks)
        {
            _chunkDebug.Visible = _devPanel.ShowChunks; // Setter forces a rebuild: only on change.
        }

        _chunkDebug.Update(camera.Position);
        _colliderDebug.ShowBodies = _devPanel.ShowColliders;
        _colliderDebug.ShowTerrain = _devPanel.ShowTerrainColliders;
        if (_devPanel.ShowColliders && _colliderDebug.CourseLines == null && _active.Course is { } course)
        {
            var lines = _colliderDebug.CreateCourseBatch(_gpu, course); // First display only.
            _frameRenderer.BindOverlays([_debugLines, _terrainColliderLines, lines, _colliderLines], _labels);
        }

        _colliderDebug.Update(_active, alpha, camera.Position);
    }

    /// <summary>In-game UI, inside the ImGui frame. <paramref name="hud"/> false (paused): world labels only.</summary>
    public void DrawUi(FrameStats frameStats, bool hud)
    {
        var camera = Camera;
        if (_devPanel.ShowCenterOfMass)
        {
            CenterOfMassMarkers.Draw(camera, _active.Fleet.All, (float)_clock.Alpha);
        }

        if (hud)
        {
            if (!_quickMenu.IsOpen && ((_cameraMode == CameraMode.Fly && _cameraController.Captured) || (_cameraMode == CameraMode.Player && _player.Captured && !_player.Tumbling && !UsingInteractable)))
            {
                Crosshair.Draw();
            }

            // Overlay first: the vehicle panels stack under it, at this frame's height.
            _overlay.Draw(frameStats, _gpu, _active.TerrainRenderer, camera);
            _overlay.DrawChunkInfo(_chunkDebug, Terrain, camera);
            _fallToast.Draw(HudPanel.Margin);
            if (HandsFree)
            {
                DrawHotbar();
                DrawTowBarUi(camera);
            }
            else if (AtTheWheel)
            {
                DrawWheelUi(camera);
            }

            if (_cameraMode == CameraMode.Player)
            {
                DrawInteractablePrompt(camera);
                DrawDeckPrompt(camera);
            }

            if (_cameraMode == CameraMode.Fly || (_cameraMode == CameraMode.Player && _player.OnFoot))
            {
                DrawInteractionPrompt(camera);
            }

            DrawPanels(camera.Position);
            DrawCargoPanel();
            DrawQuickMenu();
        }

        _labels.Begin(camera.Position, UiFonts.Bold); // Inside the ImGui frame: may bake glyphs.
        _active.AddParkingLabels(_labels);
        _active.PaintGroundText(UiFonts.Bold);
    }

    /// <summary>
    /// The simulation freezes (the shell stops calling <see cref="Update"/>): the cursor is freed,
    /// and <see cref="Resume"/> gives it back as it was.
    /// </summary>
    public void Pause()
    {
        _quickMenu.Cancel();
        _captureOnResume = CursorCaptured;
        _player.ReleaseCursor();
        _cameraController.ReleaseCursor();
        _mapCameraController.Cancel();
        _player.ClearInput();
    }

    /// <summary>Back from the pause: the cursor is captured again only if it was when the game paused.</summary>
    public void Resume()
    {
        if (_captureOnResume)
        {
            CaptureCursor();
        }
    }

    /// <summary>The first-person cameras (player, fly) take the cursor; the map camera leaves it free.</summary>
    public void CaptureCursor()
    {
        if (_exchange.IsOpen)
        {
            return; // The cargo panel needs it free.
        }

        if (_cameraMode == CameraMode.Player)
        {
            _player.Capture();
        }
        else if (_cameraMode == CameraMode.Fly)
        {
            _cameraController.Capture();
        }
    }

    /// <summary>Cmd+R (Ctrl+R), or Restart: the shown map back to its starting state, statistics at zero.</summary>
    public void Restart()
    {
        ResetMap();
        _stats.Reset();
    }

    /// <summary>A new game: every visited map back to its starting state, on the start map, statistics at zero.</summary>
    public void NewGame()
    {
        foreach (var session in _sessions)
        {
            session?.Reset();
            session?.Fleet.Leave(); // Only the shown map's vehicle is driven.
        }

        if (Terrain.Settings.Kind != _startMap)
        {
            SwitchMap(_startMap);
        }

        foreach (var session in _sessions)
        {
            if (session != null)
            {
                session.Views = null; // Default camera poses on the next visit.
            }
        }

        Restart();
    }

    /// <summary>Game keys and controller input; the shell keeps window, menu and zoom events.</summary>
    public void ProcessEvent(in SDL_Event e)
    {
        if (HandleQuickMenuEvent(e))
        {
            return;
        }

        if (HandleAnchorClick(e) || HandleTowBarClick(e))
        {
            return;
        }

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

        if ((SDL_EventType)e.type != SDL_EventType.SDL_EVENT_KEY_DOWN || e.key.repeat)
        {
            return;
        }

        switch (e.key.scancode)
        {
            case SDL_Scancode.SDL_SCANCODE_F1:
                _overlay.CycleMode();
                break;
            case SDL_Scancode.SDL_SCANCODE_F2:
                _devPanel.Visible = !_devPanel.Visible;
                break;
            case SDL_Scancode.SDL_SCANCODE_F3:
                _devPanel.ShowChunks = !_devPanel.ShowChunks;
                break;
            case SDL_Scancode.SDL_SCANCODE_F4:
                var view = _active.TerrainRenderer.View;
                _active.TerrainRenderer.View = view with { Mode = (TerrainViewMode)(((int)view.Mode + 1) % TerrainView.ModeCount) };
                break;
            case SDL_Scancode.SDL_SCANCODE_F5:
                _active.TerrainRenderer.View = _active.TerrainRenderer.View with { Contours = !_active.TerrainRenderer.View.Contours };
                break;
            case SDL_Scancode.SDL_SCANCODE_F6:
                SetCameraMode(_cameraMode == CameraMode.Map ? CameraMode.Fly : CameraMode.Map);
                break;
            case SDL_Scancode.SDL_SCANCODE_F7:
                CycleColliders();
                break;
            case SDL_Scancode.SDL_SCANCODE_F8:
                _devPanel.ShowAnchors = !_devPanel.ShowAnchors;
                break;
            case SDL_Scancode.SDL_SCANCODE_R when (e.key.mod & (SDL_Keymod.SDL_KMOD_GUI | SDL_Keymod.SDL_KMOD_CTRL)) != 0:
                Restart();
                break;
            default:
                if (!ImGui.GetIO().WantCaptureKeyboard)
                {
                    HandleGameKey(e.key.scancode, e.key.mod);
                }

                break;
        }
    }

    public void Dispose()
    {
        foreach (var session in _sessions)
        {
            session?.Dispose();
        }

        _cables.Dispose();
        _heldItem.Dispose();
        _debugLines.Dispose();
        _colliderLines.Dispose();
        _colliderDebug.CourseLines?.Dispose();
        _terrainColliderLines.Dispose();
        _labels.Dispose();
    }

    /// <summary>F7: colliders, then colliders and terrain, then nothing.</summary>
    private void CycleColliders()
    {
        var terrain = _devPanel.ShowColliders && !_devPanel.ShowTerrainColliders;
        _devPanel.ShowColliders = terrain || !_devPanel.ShowColliders;
        _devPanel.ShowTerrainColliders = terrain;
    }

    /// <summary>One simulation step of the player's statistics: driving, or walking (horizontal speed).</summary>
    private void RecordStats(float dt)
    {
        var fleet = _active.Fleet;
        if (fleet.Driving)
        {
            _stats.Step(dt, fleet.Active.Body.LinearVelocity.Length(), driving: true, fleet.Active.EngineRunning);
        }
        else if (_active.OnFoot)
        {
            var v = _active.Pedestrian.Velocity;
            _stats.Step(dt, new Vector2(v.X, v.Z).Length(), driving: false, engineRunning: false);
        }
        else
        {
            _stats.Step(dt, 0f, driving: false, engineRunning: false);
        }
    }

    private void DrawPanels(Vector3 cameraPosition)
    {
        var mode = _cameraMode;
        var map = Terrain.Settings.Kind;
        var devPanelTop = QuickActionsPanel.Draw(ref mode, ref map, out var fitMap, out var blueprints, _devPanel.Width) + 6f;
        _blueprintsAsked |= blueprints;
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
        var context = _cameraMode switch
        {
            CameraMode.Player => _player.OnFoot ? ControlsContext.OnFoot : ControlsContext.Driving,
            CameraMode.Fly => ControlsContext.Fly,
            _ => ControlsContext.Map,
        };
        var captured = _cameraMode switch
        {
            CameraMode.Player => _player.Captured,
            CameraMode.Fly => _cameraController.Captured,
            _ => false,
        };
        // Right column under the quick actions: the dev panel keeps what it needs, up to half.
        var column = ImGui.GetIO().DisplaySize.Y - devPanelTop - 10f;
        var devShare = _devPanel.Visible ? MathF.Min(_devPanel.WantedHeight, column * 0.5f) : 0f;
        var devPanelBottom = _controlsHud.Draw(context, captured, column - devShare - 6f) - 6f;
        _devPanel.Draw(Terrain, ActiveVehicle, cameraPosition, ref view, ref speed, devPanelTop, devPanelBottom);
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
        _frameRenderer.Bind(_active.TerrainRenderer, _active.PropRenderer, _active.VehicleRenderer, _active.CourseRenderer, _active.GroundText, _active.ShellRenderer);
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
    /// The shown map back to its starting state, driving the start vehicle. The
    /// terrain is kept: nothing in the game changes it.
    /// </summary>
    private void ResetMap()
    {
        CloseWinchPanel();
        StopTowBarAiming();
        CloseCargo();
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
            _flyCamera = _player.Camera with { Roll = 0f, FovY = _flyCamera.FovY }; // Not widened by a run.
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
    /// vehicle (on foot too: straight to its wheel). R: recover (upright, dropped from 1.5 m; the driving keys shift it as it falls). At the wheel: I engine (W or S start it too),
    /// P parking brake (at speed, brakes every wheel), Shift+P that of the vehicles on a cable or a tow bar (on foot too, beside a bar), L headlights, T winches (Shift+T: which ones), U tow bar (on foot too), 1 four-wheel drive, 2 diff locks, 3 low range, 5 the tracks of its bogies, standing (top-row digit
    /// keys, by position), V chase/cockpit view (and rear, long vehicles), C get out, Shift+C to the back of a van. On foot: E get in, or use the door or fitting faced, Space jump, L flashlight, digits the items of the <see cref="Hotbar"/>. E held uses what is near (<see cref="MapSession.SelectedAction"/>); pressed at a cargo site, it opens its panel; near a trailer, it attaches it. Q: the next thing E could do; without any, work mode, where the steering keys turn the body, and out of it, or locks the turret. G: attach or detach a trailer. K, J: ramps and straps of a trailer that carries vehicles, at the wheel of what tows it or on foot beside it. Flying: E gets in the vehicle faced; L, U, Shift+P and digits as on foot.
    /// </summary>
    private void HandleGameKey(SDL_Scancode key, SDL_Keymod mod)
    {
        var player = _cameraMode == CameraMode.Player;
        var driving = player && !_active.OnFoot;
        if (player && _player.Tumbling)
        {
            return; // Nothing to do until they are up.
        }

        if (player && _player.HandleKey(key, mod))
        {
            return;
        }

        switch (key)
        {
            case SDL_Scancode.SDL_SCANCODE_E when _cameraMode == CameraMode.Fly:
                if (_player.TryEnterTarget())
                {
                    SetCameraMode(CameraMode.Player);
                }

                break;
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
            case SDL_Scancode.SDL_SCANCODE_TAB when player:
                _player.SwitchVehicle(VehicleStep(mod));
                break;
            case SDL_Scancode.SDL_SCANCODE_TAB when !_active.OnFoot:
                _active.Fleet.SelectNext(VehicleStep(mod));
                _player.OnVehicleChanged();
                break;
            case SDL_Scancode.SDL_SCANCODE_E when driving:
                RunSelectedAction();
                break;
            case SDL_Scancode.SDL_SCANCODE_Q when driving && !_exchange.IsOpen:
                if (_active.Actions.HasOthers && ActiveVehicle.Turret is not { Working: true }) // Always a way out of work mode.
                {
                    _active.Actions.Next();
                }
                else
                {
                    ActiveVehicle.Turret?.Toggle();
                }

                break;
            case SDL_Scancode.SDL_SCANCODE_G when driving:
                ToggleTrailer();
                break;
            case SDL_Scancode.SDL_SCANCODE_K when player:
                ToggleRamps();
                break;
            case SDL_Scancode.SDL_SCANCODE_J when player:
                ToggleStraps();
                break;
            case SDL_Scancode.SDL_SCANCODE_I when driving:
                ToggleIgnition();
                break;
            case SDL_Scancode.SDL_SCANCODE_P when player || HandsFree:
                if (((mod & SDL_Keymod.SDL_KMOD_SHIFT) == 0 || !ToggleOtherHandbrakes()) && driving)
                {
                    ToggleHandbrake();
                }

                break;
            case SDL_Scancode.SDL_SCANCODE_L when driving:
                _active.Fleet.ToggleHeadlights(ActiveVehicle);
                break;
            case SDL_Scancode.SDL_SCANCODE_L when HandsFree:
                ToggleFlashlight();
                break;
            case SDL_Scancode.SDL_SCANCODE_T when driving:
                HandleWinchKey((mod & SDL_Keymod.SDL_KMOD_SHIFT) != 0);
                break;
            case SDL_Scancode.SDL_SCANCODE_U when player || HandsFree:
                ToggleTowBar();
                break;
            case SDL_Scancode.SDL_SCANCODE_1 when driving:
                ActiveVehicle.ToggleFourWheelDrive();
                break;
            case SDL_Scancode.SDL_SCANCODE_2 when driving:
                ActiveVehicle.ToggleDiffLock();
                break;
            case SDL_Scancode.SDL_SCANCODE_3 when driving:
                ActiveVehicle.ToggleLowRange();
                break;
            case SDL_Scancode.SDL_SCANCODE_4 when driving:
                ActiveVehicle.ToggleRearSteer();
                break;
            case SDL_Scancode.SDL_SCANCODE_5 when driving:
                ActiveVehicle.ToggleBogieTracks();
                break;
            case >= SDL_Scancode.SDL_SCANCODE_1 and <= SDL_Scancode.SDL_SCANCODE_9 when HandsFree:
                if (Hotbar.ItemOn(key) is { } item)
                {
                    TakeItem(item);
                }

                break;
            case SDL_Scancode.SDL_SCANCODE_R:
                _active.Fleet.Recover(ActiveVehicle);
                break;
        }
    }

    private static int VehicleStep(SDL_Keymod mod) => (mod & SDL_Keymod.SDL_KMOD_SHIFT) != 0 ? -1 : 1;

    /// <summary>Where the next toast goes: under the last one, or in its place when there was none.</summary>
    private static float Under(float bottom, float top) => bottom > top ? bottom + UiTheme.Scaled(DamageNotice.Gap) : top;

    /// <summary>At the wheel, the vehicle HUD.</summary>
    private void DrawWheelUi(in Camera camera)
    {
        HandleHudClicks(VehicleHud.Draw(ActiveVehicle, UiText.Text(_catalog.NameOf(ActiveVehicle.Definition))));
        DrawLeftColumns();
        var top = DrawStationHud();
        top += HudPanel.Margin;
        var bottom = _ignitionToast.Draw(ActiveVehicle, top);
        top = Under(bottom, top);
        bottom = _trailerToast.Draw(_active.Fleet, top);
        top = Under(bottom, top);
        bottom = _strappedToast.Draw(ActiveVehicle, top);
        top = Under(bottom, top);
        bottom = _rescueToast.Draw(top);
        _damageNotice.Draw(ActiveVehicle, _active.Repairs, Under(bottom, top));
        DrawWinchUi(camera, DrawTowBarUi(camera));
    }

    /// <summary>
    /// The left column, about the driven vehicle. When it changes, the next one's column gets ready behind the one seen, which
    /// stays about the vehicle left for these few frames: the panels differ in height, and would jump about.
    /// </summary>
    private void DrawLeftColumns()
    {
        var seen = _columnVehicle != null && _columnFrame == ImGui.GetFrameCount() - 1; // Not after a while on foot.
        _columnFrame = ImGui.GetFrameCount();
        if (_columnVehicle != ActiveVehicle)
        {
            if (HudPanel.TakeOver(ActiveVehicle))
            {
                _columnVehicle = ActiveVehicle;
            }
            else
            {
                DrawLeftColumn(ActiveVehicle, hidden: true);
            }
        }

        if (_columnVehicle == ActiveVehicle || (seen && _active.Fleet.All.Contains(_columnVehicle)))
        {
            DrawLeftColumn(_columnVehicle!, hidden: false);
        }
    }

    private void DrawLeftColumn(Vehicle vehicle, bool hidden)
    {
        HudPanel.BeginColumn(_overlay.LeftColumnBottom, hidden);
        VehicleTelemetryHud.Draw(vehicle);
        var cycle = vehicle.IsCycle; // Of the panels below, only the tires, and the condition of a motorcycle.
        var driveline = cycle ? default : DrivelineHud.Draw(vehicle);
        var pressure = 0f;
        var pressurePicked = !vehicle.IsTracked && TirePressureHud.Draw(vehicle, out pressure);
        if (vehicle.Definition.HasEngine)
        {
            ConditionHud.Draw(vehicle);
        }

        if (vehicle.Definition.HasCargo)
        {
            CargoHud.Draw(vehicle.Cargo, vehicle.BedTaken);
        }

        var trailerClicked = cycle ? default : TrailerHud.Draw(_active.Fleet, vehicle, _catalog);
        HudPanel.EndColumn();
        if (vehicle != ActiveVehicle || hidden)
        {
            return;
        }

        if ((trailerClicked & TrailerHudActions.Trailer) != 0)
        {
            ToggleTrailer();
        }

        if ((trailerClicked & TrailerHudActions.Ramps) != 0)
        {
            ToggleRamps();
        }

        if ((trailerClicked & TrailerHudActions.NeckRamps) != 0)
        {
            ToggleNeckRamps();
        }

        if ((trailerClicked & TrailerHudActions.Straps) != 0)
        {
            ToggleStraps();
        }

        HandleDrivelineClicks(driveline);
        if (pressurePicked)
        {
            ActiveVehicle.TirePressureTarget = pressure;
        }
    }

    /// <summary>On foot or flying, the prompt of what the view faces.</summary>
    private void DrawInteractionPrompt(in Camera camera)
    {
        if (_cameraMode == CameraMode.Player && _player.Use is { Kind: not InteriorUseKind.None } use)
        {
            DrawUsePrompt(camera, _player.UseVehicle!, use);
            return;
        }

        if (_player.TryGetPromptAnchor(out var anchor) && camera.Project(anchor, ImGui.GetIO().DisplaySize, out var screen))
        {
            InteractionPrompt.Draw(screen, "E"u8, UiText.Text(TextId.InteractDrive));
        }
    }

    /// <summary>Station menu and Restart, on maps with stations: both put the vehicle at a station's start.</summary>
    /// <returns>Bottom of the bar, screen pixels; 0 without one.</returns>
    private float DrawStationHud()
    {
        if (_active.Course == null)
        {
            return 0f;
        }

        var current = _active.StationAt(ActiveVehicle.Body.Position);
        var picked = StationHud.Draw(_active.Course.Stations, current, out var restart, out var bottom);
        var target = picked >= 0 ? picked : restart ? current : -1;
        if (target >= 0)
        {
            _active.SendToStation(target);
            _player.OnVehicleChanged(); // Cameras jump with the vehicle.
        }

        return bottom;
    }

    /// <summary>HUD lights act like their keys: I, P, L, B.</summary>
    private void HandleHudClicks(VehicleHudActions clicked)
    {
        if ((clicked & VehicleHudActions.Engine) != 0)
        {
            ToggleIgnition();
        }

        if ((clicked & VehicleHudActions.Handbrake) != 0)
        {
            ToggleHandbrake();
        }

        if ((clicked & VehicleHudActions.Headlights) != 0)
        {
            _active.Fleet.ToggleHeadlights(ActiveVehicle);
        }

        _blueprintsAsked |= (clicked & VehicleHudActions.Blueprints) != 0;
    }

    /// <summary>Driveline boxes act like their keys: 1, 2, 3, 4, 5, Q.</summary>
    private void HandleDrivelineClicks(DrivelineHudActions clicked)
    {
        if ((clicked & DrivelineHudActions.FourWheelDrive) != 0)
        {
            ActiveVehicle.ToggleFourWheelDrive();
        }

        if ((clicked & DrivelineHudActions.DiffLock) != 0)
        {
            ActiveVehicle.ToggleDiffLock();
        }

        if ((clicked & DrivelineHudActions.LowRange) != 0)
        {
            ActiveVehicle.ToggleLowRange();
        }

        if ((clicked & DrivelineHudActions.RearSteer) != 0)
        {
            ActiveVehicle.ToggleRearSteer();
        }

        if ((clicked & DrivelineHudActions.Turret) != 0)
        {
            ActiveVehicle.Turret?.Toggle();
        }

        if ((clicked & DrivelineHudActions.BogieTracks) != 0)
        {
            ActiveVehicle.ToggleBogieTracks();
        }
    }
}

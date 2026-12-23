using System.Diagnostics;
using Hexa.NET.ImGui;
using SDL;
using Slowtrip.App.Diagnostics;
using Slowtrip.App.Gui;
using Slowtrip.App.Input;
using Slowtrip.App.Localization;
using Slowtrip.App.Platform;
using Slowtrip.Render;
using Slowtrip.Render.Gui;
using static SDL.SDL3;

namespace Slowtrip.App;

/// <summary>
/// Owns the window and runs the main loop: input, then the start menu, the game
/// (<see cref="GameWorld"/>) or the pause menu over it, then render.
/// </summary>
public sealed unsafe class Game : IDisposable
{
    private const double MaxFrameSeconds = 0.25; // Avoids the spiral of death after a stall.
    private const int BackgroundFrameMs = 100; // Unfocused or hidden: about 10 frames a second at most.

    private enum Screen
    {
        StartMenu,
        Playing,
        Paused,
    }

    private readonly SDL_Window* _window;
    private readonly GpuContext _gpu;
    private readonly ImGuiPlatform _guiPlatform;
    private readonly UiScale _uiScale;
    private readonly ImGuiRenderer _guiRenderer;
    private readonly FrameRenderer _frameRenderer;
    private readonly FrameStats _stats = new();
    private readonly GameOptions _options;
    private readonly StartMenu _startMenu = new();
    private readonly PauseMenu _pauseMenu = new();
    private GameWorld? _world; // Created on the first Play, then kept: Play again starts a new game in it.
    private Screen _screen = Screen.StartMenu;
    private bool _running = true;
    private bool _menusWarmed;
    private bool _captureOnFocus; // macOS ignores relative mode before the window has focus.
    private bool _autoPause = true; // Off for timed runs: measured in full whatever has the focus.
    private bool _frozen; // Playing, but the window lost the focus: nothing moves until it is back.

    public Game(bool gpuDebug, GameOptions options)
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

        WindowIcon.Apply(_window);
        _gpu = new GpuContext(_window, gpuDebug);
        _guiPlatform = new ImGuiPlatform(_window);
        _uiScale = new UiScale();
        _guiRenderer = new ImGuiRenderer(_gpu);
        _frameRenderer = new FrameRenderer(_gpu, _guiRenderer);
        _options = options;
        UiText.Load();
        if (options.SkipStartMenu)
        {
            Play();
            _captureOnFocus = true;
        }
    }

    /// <summary>Runs until the window closes or Quit, or for <paramref name="maxSeconds"/> when positive.</summary>
    public void Run(double maxSeconds = 0)
    {
        var last = Stopwatch.GetTimestamp();
        var startedAt = last;
        var wasIdle = false;
        _autoPause = maxSeconds <= 0;
        while (_running)
        {
            var flags = SDL_GetWindowFlags(_window);
            var hidden = (flags & (SDL_WindowFlags.SDL_WINDOW_MINIMIZED | SDL_WindowFlags.SDL_WINDOW_HIDDEN | SDL_WindowFlags.SDL_WINDOW_OCCLUDED)) != 0;
            var idle = _autoPause && (hidden || (flags & SDL_WindowFlags.SDL_WINDOW_INPUT_FOCUS) == 0);
            if (idle)
            {
                SDL_WaitEventTimeout(null, BackgroundFrameMs); // Sleeps; any event wakes it.
            }

            var now = Stopwatch.GetTimestamp();
            var frameSeconds = Stopwatch.GetElapsedTime(last, now).TotalSeconds;
            last = now;
            if (maxSeconds > 0 && Stopwatch.GetElapsedTime(startedAt, now).TotalSeconds >= maxSeconds)
            {
                break;
            }

            PollEvents();
            if (idle && hidden)
            {
                wasIdle = true;
                continue; // Nothing to show: no UI, no GPU work.
            }

            _uiScale.ApplyRequest();
            var updateStart = Stopwatch.GetTimestamp();
            var dt = (float)Math.Min(frameSeconds, MaxFrameSeconds);
            var world = _screen == Screen.StartMenu ? null : _world;
            // Not after a background wait either: that time was not played.
            if (_screen == Screen.Playing && !_frozen && !wasIdle)
            {
                world!.Update(dt, !ImGui.GetIO().WantCaptureKeyboard);
            }

            world?.PrepareScene();
            _guiPlatform.NewFrame(dt, _screen == Screen.Playing && world!.OwnsMouse);
            world?.DrawUi(_stats, hud: _screen == Screen.Playing);
            DrawMenus();
            ImGui.Render();
            var updateMs = Stopwatch.GetElapsedTime(updateStart).TotalMilliseconds;

            _frameRenderer.DrawScene = world != null;
            var timings = _frameRenderer.Render(world?.Camera ?? default, ImGui.GetDrawData());
            // Performance statistics describe play: paused, background and resuming frames stay out.
            if (!idle && !wasIdle && !_frozen && _screen != Screen.Paused)
            {
                _stats.Record(frameSeconds, updateMs, timings.RecordMs, timings.SwapchainWaitMs, timings.SubmitMs);
            }

            wasIdle = idle;
        }
    }

    public string Summary() =>
        $"avg {_stats.AverageMs:F2} ms ({_stats.Fps:F0} fps), min {_stats.MinMs:F2}, max {_stats.MaxMs:F2}, " +
        $"alloc/frame {_stats.AllocatedBytesLastFrame} B, GC {FrameStats.Gen0Collections}/{FrameStats.Gen1Collections}/{FrameStats.Gen2Collections}, " +
        $"driver {_gpu.DriverName}";

    public void SetVSync(bool enabled) => _gpu.SetVSync(enabled);

    public void Dispose()
    {
        _world?.Dispose();
        _frameRenderer.Dispose();
        _guiRenderer.Dispose();
        _guiPlatform.Dispose();
        _gpu.Dispose();
        SDL_DestroyWindow(_window);
        SDL_Quit();
    }

    private void DrawMenus()
    {
        switch (_screen)
        {
            case Screen.StartMenu:
                switch (_startMenu.Draw())
                {
                    case StartMenuAction.Play:
                        Play();
                        break;
                    case StartMenuAction.Quit:
                        _running = false;
                        break;
                }

                break;
            case Screen.Paused:
                switch (_pauseMenu.Draw(_world!.Stats))
                {
                    case PauseMenuAction.Resume:
                        Resume();
                        break;
                    case PauseMenuAction.Restart:
                        _world.Restart(); // Captures the cursor: a new start, at the wheel.
                        _screen = Screen.Playing;
                        break;
                    case PauseMenuAction.QuitToStartMenu:
                        _screen = Screen.StartMenu;
                        break;
                }

                break;
        }
    }

    /// <summary>A new game: the world is created on the first Play (map generation), then reset.</summary>
    private void Play()
    {
        if (_world == null)
        {
            _world = new GameWorld(_window, _gpu, _frameRenderer, _uiScale, _options);
        }
        else
        {
            _world.NewGame();
        }

        _screen = Screen.Playing;
        _world.CaptureCursor();
    }

    /// <summary>Freezes the game under the pause menu.</summary>
    private void Pause()
    {
        _world!.Pause();
        _pauseMenu.Open();
        _screen = Screen.Paused;
    }

    private void Resume()
    {
        _screen = Screen.Playing;
        _world!.Resume();
    }

    /// <summary>The window lost the focus in game: everything holds still, without a menu.</summary>
    private void Freeze()
    {
        if (!_frozen)
        {
            _world!.Pause();
            _frozen = true;
        }
    }

    private void Unfreeze()
    {
        if (_frozen)
        {
            _frozen = false;
            _world!.Resume();
        }
    }

    /// <summary>
    /// Escape: in game, the first press frees a captured cursor (the camera handles it), the next one
    /// closes the cargo panel, or pauses; in a menu, back one step, and from the pause menu's main page, resume.
    /// </summary>
    private bool HandleEscape()
    {
        switch (_screen)
        {
            case Screen.Playing:
                if (_world!.QuickMenuOpen || _world.CursorCaptured || ImGui.GetIO().WantTextInput)
                {
                    return false; // The quick menu closes; the camera frees the cursor; a text field cancels its edit.
                }

                if (_world.CloseCargo())
                {
                    return true;
                }

                Pause();
                return true;
            case Screen.Paused:
                if (!_pauseMenu.Back())
                {
                    Resume();
                }

                return true;
            default:
                _startMenu.Back();
                return true;
        }
    }

    private void PollEvents()
    {
        SDL_Event e;
        while (SDL_PollEvent(&e))
        {
            var playing = _screen == Screen.Playing;
            ImGuiPlatform.ProcessEvent(e, playing && _world!.OwnsMouse);
            var type = (SDL_EventType)e.type;
            if (type == SDL_EventType.SDL_EVENT_KEY_DOWN && e.key.scancode == SDL_Scancode.SDL_SCANCODE_ESCAPE && !e.key.repeat
                && HandleEscape())
            {
                continue;
            }

            switch (type)
            {
                case SDL_EventType.SDL_EVENT_WINDOW_FOCUS_GAINED:
                    Unfreeze();
                    if (!_menusWarmed)
                    {
                        AppKitWarmup.PrewarmMenus(); // Moves AppKit's first-key-press cost (~100 ms) to activation.
                        _menusWarmed = true;
                    }

                    if (_captureOnFocus)
                    {
                        _captureOnFocus = false;
                        if (playing)
                        {
                            _world!.CaptureCursor(); // Again, now that it works.
                        }
                    }

                    break;
                case SDL_EventType.SDL_EVENT_WINDOW_FOCUS_LOST or SDL_EventType.SDL_EVENT_WINDOW_MINIMIZED
                    when playing && _autoPause:
                    Freeze();
                    continue;
                case SDL_EventType.SDL_EVENT_QUIT:
                    _running = false;
                    continue;
                case SDL_EventType.SDL_EVENT_KEY_DOWN when UiZoomShortcuts.TryHandle(e.key, _uiScale):
                    continue; // Repeats allowed: holding the shortcut keeps zooming.
            }

            if (playing)
            {
                _world!.ProcessEvent(e);
            }
        }
    }
}

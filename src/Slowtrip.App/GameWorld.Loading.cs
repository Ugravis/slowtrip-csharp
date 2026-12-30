using System.Diagnostics;
using Slowtrip.App.Input;
using Slowtrip.Render.Props;
using Slowtrip.Sim.Terrain;

namespace Slowtrip.App;

/// <summary>Loading maps, one at a time. The shell runs it behind its loading screen, a slice per frame.</summary>
public sealed partial class GameWorld
{
    private const float MostSettling = 6f; // s of simulation: something that never sleeps does not hold the game back.

    private readonly GameOptions _options;
    private MapKind? _askedMap;
    private bool _started; // The launch options were applied.
    private float _settledFor; // s of simulation since the map was loaded.

    /// <summary>The map to load next, once per request; null for none. <see cref="LoadMap"/> does it.</summary>
    public MapKind? TakeMapRequest()
    {
        var map = _askedMap;
        _askedMap = null;
        return map;
    }

    /// <summary>
    /// Leaves the shown map, which is unloaded with its vehicles, and loads another in its starting state, the player at the wheel at the
    /// spawn, statistics at zero. Follow with <see cref="Settle"/>, then <see cref="FinishLoading"/>. Blocks and allocates.
    /// </summary>
    public void LoadMap(MapKind map)
    {
        CloseWinchPanel();
        StopTowBarAiming();
        CloseCargo();
        _quickMenu.Cancel();
        var view = _active.TerrainRenderer.View;
        _active.Dispose();

        var start = Stopwatch.GetTimestamp();
        _active = CreateSession(map);
        _devPanel.LastGenerationMs = Stopwatch.GetElapsedTime(start).TotalMilliseconds;

        // View mode and contours are a global preference; the rest of the view is per map.
        _active.TerrainRenderer.View = _active.TerrainRenderer.View with { Mode = view.Mode, Contours = view.Contours };
        BindScene();
        _chunkDebug.Bind(Terrain);
        _mapCameraController.GroundHeight = Terrain.SampleHeight;
        _player.Bind(_active);
        _devPanel.Reset(Terrain.Settings);
        ForgetVehicles();
        _active.Fleet.Enter();
        SetCameraMode(CameraMode.Player);
        _player.ReleaseCursor(); // Until the game starts.
        ResetCameras();
        _stats.Reset();
        _settledFor = 0f;
    }

    /// <summary>Lets the vehicles settle on their wheels for about <paramref name="budgetMs"/>, at least a step. True once they all sleep.</summary>
    public bool Settle(double budgetMs)
    {
        var start = Stopwatch.GetTimestamp();
        do
        {
            _settledFor += (float)SimStep;
            if (_active.Settle((float)SimStep) || _settledFor >= MostSettling)
            {
                return true;
            }
        }
        while (Stopwatch.GetElapsedTime(start).TotalMilliseconds < budgetMs);

        return false;
    }

    /// <summary>True once the whole ground is on the GPU.</summary>
    public bool SceneUploaded => _active.TerrainRenderer.PendingUploads == 0;

    /// <summary>The last step, before the game shows. The first time, applies the launch options.</summary>
    public void FinishLoading()
    {
        if (!_started)
        {
            _started = true;
            ApplyStartOptions();
        }

        GC.Collect(); // The previous map and what loading left: now, rather than in play.
    }

    private MapSession CreateSession(MapKind map) => new(_gpu, TerrainSettings.For(map) with { Seed = _seed }, _catalog);

    private void BindScene() =>
        _frameRenderer.Bind(_active.TerrainRenderer, _active.PropRenderer, _active.VehicleRenderer, _active.CourseRenderer, _active.GroundText, _active.ShellRenderer);

    /// <summary>Nothing may use a vehicle of an unloaded map, nor keep it in memory.</summary>
    private void ForgetVehicles()
    {
        _columnVehicle = _winchVehicle = _towBarVehicle = null;
        Array.Clear(_hooked);
        Array.Clear(_ownWinches);
        _hookedCount = 0;
    }

    private void ApplyStartOptions()
    {
        if (_options.StartAtWinches)
        {
            StartAtWinches();
        }

        if (_options.StartVehicle != null || _options.StartWithTrailer != null)
        {
            StartWith(_options.StartVehicle, _options.StartWithTrailer);
        }

        if (_options.StartWithTowBar != null)
        {
            StartWithTowBar(_options.StartWithTowBar);
        }

        if (_options.StartLoaded.Length > 0)
        {
            StartLoaded(_options.StartLoaded);
        }

        if (_options.StartWithRamps)
        {
            ToggleRamps();
        }

        if (_options.StartTipped)
        {
            ActiveVehicle.Tipper?.Raise(1f);
        }

        if (_options.StartFolded)
        {
            ActiveVehicle.Fold(1f);
        }

        if (_options.StartOnTracks)
        {
            ActiveVehicle.FitTracks(false); // On already in the Lab.
            ActiveVehicle.ToggleBogieTracks();
        }

        if (_options.StartAtCargo)
        {
            StartAtCargo();
        }

        if (_options.StartInside)
        {
            StartInside();
        }

        if (_options.StartHolding != HeldItem.None || _options.StartFlying)
        {
            StartHolding(_options.StartHolding, _options.StartFlying);
        }

        if (_options.StartEngine)
        {
            ActiveVehicle.ToggleIgnition();
        }
    }
}

namespace Slowtrip.App.Input;

/// <summary>Which controller drives the view.</summary>
public enum CameraMode
{
    /// <summary>The player's own view, at the wheel (chase or cockpit) or on foot: <see cref="PlayerController"/>.</summary>
    Player,

    /// <summary>First-person free flight with fog: <see cref="FreeCameraController"/>.</summary>
    Fly,

    /// <summary>Orbit view of the whole map, no fog: <see cref="MapCameraController"/>.</summary>
    Map,
}

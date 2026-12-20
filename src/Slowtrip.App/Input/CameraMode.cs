namespace Slowtrip.App.Input;

/// <summary>Which controller drives the view.</summary>
public enum CameraMode
{
    /// <summary>First-person free flight with fog: <see cref="FreeCameraController"/>.</summary>
    Fly,

    /// <summary>Orbit view of the whole map, no fog: <see cref="MapCameraController"/>.</summary>
    Map,
}

namespace Slowtrip.App.Input;

/// <summary>Which controller drives the view.</summary>
public enum CameraMode
{
    /// <summary>Third person behind the driven vehicle: <see cref="ChaseCameraController"/>.</summary>
    Vehicle,

    /// <summary>First-person free flight with fog: <see cref="FreeCameraController"/>.</summary>
    Fly,

    /// <summary>Orbit view of the whole map, no fog: <see cref="MapCameraController"/>.</summary>
    Map,
}

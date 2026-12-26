namespace Slowtrip.App;

/// <summary>What the player chose about the view, in the settings page. Until the game is closed, like the language.</summary>
public static class ViewSettings
{
    /// <summary>How much the view and what is in hand move with the steps on foot: 0 none, 1 full.</summary>
    public static float CameraMotion { get; set; } = 1f;
}

using Hexa.NET.ImGui;
using Slowtrip.App.Localization;

namespace Slowtrip.App.Gui;

public enum StartMenuAction
{
    None,
    Play,
    Quit,
}

/// <summary>Start menu: game name, Play, Settings, Quit (no confirmation) and the version. Allocation-free.</summary>
public sealed class StartMenu
{
    private bool _settings;

    /// <summary>Escape: back from the settings page. False when already on the main page.</summary>
    public bool Back()
    {
        var wasOpen = _settings;
        _settings = false;
        return wasOpen;
    }

    public StartMenuAction Draw()
    {
        StartBackdrop.Draw();
        var action = StartMenuAction.None;
        if (MenuWidgets.Begin("###start-menu"u8))
        {
            if (_settings)
            {
                _settings = !SettingsPage.Draw();
            }
            else
            {
                action = DrawMain();
            }
        }

        MenuWidgets.End();
        return action;
    }

    private StartMenuAction DrawMain()
    {
        var action = StartMenuAction.None;
        MenuWidgets.Gap(6f);
        MenuWidgets.Title(AppInfo.Name, 2.6f);
        MenuWidgets.Gap(26f);
        if (MenuWidgets.Button(LucideIcons.Play, UiText.Label(TextId.MenuPlay), MenuButtonStyle.Primary))
        {
            action = StartMenuAction.Play;
        }

        if (MenuWidgets.Button(LucideIcons.Settings, UiText.Label(TextId.MenuSettings)))
        {
            _settings = true;
        }

        if (MenuWidgets.Button(LucideIcons.Power, UiText.Label(TextId.MenuQuit)))
        {
            action = StartMenuAction.Quit;
        }

        MenuWidgets.Gap(16f);
        MenuWidgets.Centered(AppInfo.Version, UiTheme.TextDimU32);
        return action;
    }
}

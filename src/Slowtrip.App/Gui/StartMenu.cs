using Hexa.NET.ImGui;
using Slowtrip.App.Localization;

namespace Slowtrip.App.Gui;

public enum StartMenuAction
{
    None,
    Play,
    Blueprints,
    Quit,
}

/// <summary>Start menu: game name, Play, Blueprints, Settings, Controls, Quit (no confirmation) and the credits. Allocation-free.</summary>
public sealed class StartMenu
{
    private enum Page
    {
        Main,
        Settings,
        Controls,
    }

    private readonly ControlsPage _controls = new();
    private Page _page;

    /// <summary>Escape: back from a sub-page. False when already on the main page.</summary>
    public bool Back()
    {
        var wasOpen = _page != Page.Main;
        _page = Page.Main;
        return wasOpen;
    }

    public StartMenuAction Draw()
    {
        StartBackdrop.Draw();
        var action = StartMenuAction.None;
        if (MenuWidgets.Begin("###start-menu"u8, _page == Page.Controls ? ControlsPage.PanelWidth : MenuWidgets.PanelWidth))
        {
            switch (_page)
            {
                case Page.Settings:
                    _page = SettingsPage.Draw() ? Page.Main : Page.Settings;
                    break;
                case Page.Controls:
                    _page = _controls.Draw() ? Page.Main : Page.Controls;
                    break;
                default:
                    action = DrawMain();
                    break;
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

        if (MenuWidgets.Button(LucideIcons.DraftingCompass, UiText.Label(TextId.BlueprintTitle)))
        {
            action = StartMenuAction.Blueprints;
        }

        if (MenuWidgets.Button(LucideIcons.Settings, UiText.Label(TextId.MenuSettings)))
        {
            _page = Page.Settings;
        }

        if (MenuWidgets.Button(LucideIcons.Keyboard, UiText.Label(TextId.ControlsTitle)))
        {
            _page = Page.Controls;
        }

        if (MenuWidgets.Button(LucideIcons.Power, UiText.Label(TextId.MenuQuit)))
        {
            action = StartMenuAction.Quit;
        }

        Credits.Draw();
        return action;
    }
}

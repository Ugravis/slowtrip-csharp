using System.Text.Unicode;
using Hexa.NET.ImGui;
using Slowtrip.App.Localization;
using Slowtrip.Gameplay.Stats;

namespace Slowtrip.App.Gui;

public enum PauseMenuAction
{
    None,
    Resume,
    Blueprints,
    Restart,
    QuitToStartMenu,
}

/// <summary>
/// Pause menu over the frozen game: Resume, Blueprints, Settings, Controls, Statistics, Restart and Quit, the last
/// two behind a confirmation. Allocation-free.
/// </summary>
public sealed class PauseMenu
{
    private const float DimAlpha = 0.55f;

    private enum Page
    {
        Main,
        Settings,
        Controls,
        Stats,
    }

    private readonly ControlsPage _controls = new();
    private Page _page;
    private PauseMenuAction _confirming; // Restart or QuitToStartMenu while its confirmation is shown.

    /// <summary>Shows the main page, without confirmation: call when the game pauses.</summary>
    public void Open()
    {
        _page = Page.Main;
        _confirming = PauseMenuAction.None;
    }

    /// <summary>Escape: closes the confirmation, else the sub-page. False when already on the main page.</summary>
    public bool Back()
    {
        if (_confirming != PauseMenuAction.None)
        {
            _confirming = PauseMenuAction.None;
            return true;
        }

        if (_page != Page.Main)
        {
            _page = Page.Main;
            return true;
        }

        return false;
    }

    public PauseMenuAction Draw(in PlayStats stats)
    {
        MenuWidgets.Dim(DimAlpha);
        var action = PauseMenuAction.None;
        var confirming = _confirming != PauseMenuAction.None;
        if (confirming)
        {
            ImGui.BeginDisabled();
        }

        if (MenuWidgets.Begin("###pause-menu"u8, _page == Page.Controls ? ControlsPage.PanelWidth : MenuWidgets.PanelWidth))
        {
            switch (_page)
            {
                case Page.Settings:
                    _page = SettingsPage.Draw() ? Page.Main : Page.Settings;
                    break;
                case Page.Controls:
                    _page = _controls.Draw() ? Page.Main : Page.Controls;
                    break;
                case Page.Stats:
                    DrawStats(stats);
                    break;
                default:
                    action = DrawMain();
                    break;
            }
        }

        MenuWidgets.End();
        if (confirming)
        {
            ImGui.EndDisabled();
            action = DrawConfirmation();
        }

        return action;
    }

    private PauseMenuAction DrawMain()
    {
        MenuWidgets.Title(UiText.Text(TextId.MenuPaused), 1.8f);
        MenuWidgets.Gap(18f);
        if (MenuWidgets.Button(LucideIcons.Play, UiText.Label(TextId.MenuResume), MenuButtonStyle.Primary))
        {
            return PauseMenuAction.Resume;
        }

        if (MenuWidgets.Button(LucideIcons.DraftingCompass, UiText.Label(TextId.BlueprintTitle)))
        {
            return PauseMenuAction.Blueprints;
        }

        if (MenuWidgets.Button(LucideIcons.Settings, UiText.Label(TextId.MenuSettings)))
        {
            _page = Page.Settings;
        }

        if (MenuWidgets.Button(LucideIcons.Keyboard, UiText.Label(TextId.ControlsTitle)))
        {
            _page = Page.Controls;
        }

        if (MenuWidgets.Button(LucideIcons.BarChart, UiText.Label(TextId.MenuStats)))
        {
            _page = Page.Stats;
        }

        if (MenuWidgets.Button(LucideIcons.RotateCcw, UiText.Label(TextId.MenuRestart)))
        {
            _confirming = PauseMenuAction.Restart;
        }

        if (MenuWidgets.Button(LucideIcons.LogOut, UiText.Label(TextId.MenuQuit)))
        {
            _confirming = PauseMenuAction.QuitToStartMenu;
        }

        Credits.Draw();

        return PauseMenuAction.None;
    }

    private void DrawStats(in PlayStats stats)
    {
        MenuWidgets.Title(UiText.Text(TextId.MenuStats), 1.5f);
        MenuWidgets.Gap(14f);
        Span<byte> buf = stackalloc byte[32];
        MenuWidgets.ValueRow(UiText.Text(TextId.StatPlayTime), Duration(buf, stats.PlayTime));
        MenuWidgets.Separator();
        MenuWidgets.ValueRow(UiText.Text(TextId.StatEngineTime), Duration(buf, stats.EngineTime));
        MenuWidgets.Separator();
        MenuWidgets.ValueRow(UiText.Text(TextId.StatDistance), Distance(buf, stats.Distance));
        MenuWidgets.Separator();
        Utf8.TryWrite(buf, $"{stats.MaxSpeed * 3.6f:F0} km/h", out var written);
        MenuWidgets.ValueRow(UiText.Text(TextId.StatMaxSpeed), buf[..written]);
        MenuWidgets.Gap(18f);
        if (MenuWidgets.Button(LucideIcons.ArrowLeft, UiText.Label(TextId.MenuBack)))
        {
            _page = Page.Main;
        }
    }

    private PauseMenuAction DrawConfirmation()
    {
        var restart = _confirming == PauseMenuAction.Restart;
        var pressed = 0;
        if (MenuWidgets.Begin("###pause-confirm"u8, MenuWidgets.PanelWidth + 40f, focus: true))
        {
            MenuWidgets.Paragraph(UiText.Text(restart ? TextId.ConfirmRestart : TextId.ConfirmQuit));
            MenuWidgets.Gap(14f);
            pressed = MenuWidgets.ButtonPair(LucideIcons.X, UiText.Label(TextId.MenuCancel),
                restart ? LucideIcons.RotateCcw : LucideIcons.LogOut, UiText.Label(restart ? TextId.MenuRestart : TextId.MenuQuit), MenuButtonStyle.Danger);
        }

        MenuWidgets.End();
        if (pressed == 0)
        {
            return PauseMenuAction.None;
        }

        var action = pressed == 2 ? _confirming : PauseMenuAction.None;
        _confirming = PauseMenuAction.None;
        return action;
    }

    /// <summary>"h:mm:ss" into <paramref name="buf"/>.</summary>
    private static ReadOnlySpan<byte> Duration(Span<byte> buf, double seconds)
    {
        var total = (long)seconds;
        Utf8.TryWrite(buf, $"{total / 3600}:{total / 60 % 60:00}:{total % 60:00}", out var written);
        return buf[..written];
    }

    /// <summary>Meters below one kilometer, else kilometers.</summary>
    private static ReadOnlySpan<byte> Distance(Span<byte> buf, double meters)
    {
        var ok = meters < 1000.0
            ? Utf8.TryWrite(buf, $"{meters:F0} m", out var written)
            : Utf8.TryWrite(buf, $"{meters / 1000.0:F2} km", out written);
        return ok ? buf[..written] : default;
    }
}

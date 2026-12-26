using Slowtrip.App.Localization;

namespace Slowtrip.App.Gui;

/// <summary>Settings page of the start and pause menus: the language, and how much the view moves on foot.</summary>
public static class SettingsPage
{
    /// <summary>Draws the page inside an open menu panel. Returns true when Back is pressed.</summary>
    public static bool Draw()
    {
        MenuWidgets.Title(UiText.Text(TextId.MenuSettings), 1.5f);
        MenuWidgets.Gap(14f);
        LanguagePicker.Draw();
        var motion = ViewSettings.CameraMotion * 100f; // %.
        if ((UiWidgets.Slider(UiText.Label(TextId.CameraMotion), ref motion, 0f, 100f, "F0") & SliderResult.Changed) != 0)
        {
            ViewSettings.CameraMotion = motion / 100f;
        }

        MenuWidgets.Gap(18f);
        return MenuWidgets.Button(LucideIcons.ArrowLeft, UiText.Label(TextId.MenuBack));
    }
}

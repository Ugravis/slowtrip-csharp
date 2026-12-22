using System.Numerics;
using Hexa.NET.ImGui;
using Slowtrip.App.Localization;

namespace Slowtrip.App.Gui;

/// <summary>
/// Controls page of the start and pause menus: one tab per way to play, plus the dev commands.
/// Every tab has the same height, so the panel holds still; longer lists scroll. Allocation-free.
/// </summary>
public sealed class ControlsPage
{
    /// <summary>Menu panel width while this page shows, at 100% zoom: four tabs must fit.</summary>
    public const float PanelWidth = 420f;

    private const float ListHeight = 490f; // The longest tab, driving, without scrolling.
    private const float MinListHeight = 80f;
    private const float Surroundings = 210f; // Title, tabs, Back button, padding and screen margins.

    private enum Tab
    {
        Driving,
        OnFoot,
        Fly,
        Dev,
    }

    private const int TabCount = 4;

    private Tab _tab;

    /// <summary>Draws the page inside an open menu panel. Returns true when Back is pressed.</summary>
    public bool Draw()
    {
        MenuWidgets.Title(UiText.Text(TextId.ControlsTitle), 1.5f);
        MenuWidgets.Gap(14f);
        TabButton(UiText.Label(TextId.GroupDriving), Tab.Driving);
        TabButton(UiText.Label(TextId.ControlsOnFoot), Tab.OnFoot);
        TabButton(UiText.Label(TextId.CameraFly), Tab.Fly);
        TabButton("Dev###controls-tab-dev"u8, Tab.Dev);
        MenuWidgets.Gap(4f);

        var room = ImGui.GetIO().DisplaySize.Y - UiTheme.Scaled(Surroundings);
        var height = MathF.Max(UiTheme.Scaled(MinListHeight), MathF.Min(UiTheme.Scaled(ListHeight), room));
        ImGui.PushID((int)_tab); // Each tab keeps its own scroll.
        if (ImGui.BeginChild("##controls-list"u8, new Vector2(0f, height), ImGuiChildFlags.None, ImGuiWindowFlags.NoNav))
        {
            switch (_tab)
            {
                case Tab.Dev:
                    ControlsList.Dev();
                    break;
                case Tab.OnFoot:
                    ControlsList.Player(ControlsContext.OnFoot);
                    break;
                case Tab.Fly:
                    ControlsList.Player(ControlsContext.Fly);
                    break;
                default:
                    ControlsList.Player(ControlsContext.Driving);
                    break;
            }
        }

        ImGui.EndChild();
        ImGui.PopID();
        MenuWidgets.Gap(10f);
        return MenuWidgets.Button(LucideIcons.ArrowLeft, UiText.Label(TextId.MenuBack));
    }

    private void TabButton(ReadOnlySpan<byte> label, Tab tab)
    {
        if (UiWidgets.Segment(label, _tab == tab, (int)tab, TabCount))
        {
            _tab = tab;
        }
    }
}

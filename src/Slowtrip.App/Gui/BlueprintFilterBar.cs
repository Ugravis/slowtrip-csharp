using System.Numerics;
using Hexa.NET.ImGui;
using Slowtrip.App.Localization;

namespace Slowtrip.App.Gui;

/// <summary>Over the list of the vehicles: the search, the filters used most, and two buttons that open every filter and the sort. Allocation-free.</summary>
internal static unsafe class BlueprintFilterBar
{
    private const float FiltersWidth = 340f; // Unscaled, as the one below.
    private const float SortWidth = 250f;

    private static readonly (TextId Title, BlueprintTraits[] Traits)[] Groups =
    [
        (TextId.BlueprintCategory, [BlueprintTraits.Car, BlueprintTraits.OffRoad, BlueprintTraits.Van, BlueprintTraits.Truck, BlueprintTraits.Tractor, BlueprintTraits.Trailer]),
        (TextId.BlueprintMass, [BlueprintTraits.Light, BlueprintTraits.Heavy]),
        (TextId.BlueprintLayerDrivetrain, [BlueprintTraits.TwoWheel, BlueprintTraits.FourWheel, BlueprintTraits.DiffLock, BlueprintTraits.LowRange]),
        (TextId.BlueprintPartSuspension, [BlueprintTraits.Independent, BlueprintTraits.SolidAxle, BlueprintTraits.Bogie]),
        (TextId.BlueprintLayerEngine, [BlueprintTraits.Longitudinal, BlueprintTraits.Transverse, BlueprintTraits.Mid]),
        (TextId.BlueprintStructure, [BlueprintTraits.Unibody, BlueprintTraits.Ladder]),
        (TextId.BlueprintAxles, [BlueprintTraits.TwoAxles, BlueprintTraits.ThreeAxles, BlueprintTraits.ManyAxles]),
        (TextId.BlueprintLayerEquipment, [BlueprintTraits.Winch, BlueprintTraits.Hitch, BlueprintTraits.RearSteer, BlueprintTraits.Furnished, BlueprintTraits.Carrier]),
    ];

    private static readonly (TextId Name, BlueprintSort Sort)[] Sorts =
    [
        (TextId.BlueprintMass, BlueprintSort.Mass),
        (TextId.BlueprintName, BlueprintSort.Name),
        (TextId.BlueprintLength, BlueprintSort.Length),
        (TextId.BlueprintTorque, BlueprintSort.Torque),
        (TextId.BlueprintClearance, BlueprintSort.Clearance),
        (TextId.HudCargo, BlueprintSort.Cargo),
    ];

    private enum Panel
    {
        None,
        Filters,
        Sort,
    }

    private static Panel _panel; // Open. A window, not a popup: a click beside it closes it and still reaches what is under.
    private static bool _appearing;

    /// <summary>Closes the panel that is open; false if none is.</summary>
    public static bool Close()
    {
        var open = _panel != Panel.None;
        _panel = Panel.None;
        return open;
    }

    /// <summary>Draws it in the current window.</summary>
    public static void Draw(BlueprintFilter filter)
    {
        var side = ImGui.GetFrameHeight();
        var gap = MathF.Round(ImGui.GetStyle().ItemSpacing.X * 0.5f);
        var buttons = filter.Active ? 3 : 2;
        ImGui.SetNextItemWidth(ImGui.GetContentRegionAvail().X - (buttons * (side + gap)));
        fixed (byte* text = filter.Text)
        {
            ImGui.InputTextWithHint("##search"u8, UiText.Text(TextId.BlueprintSearch), text, (nuint)filter.Text.Length);
        }

        if (buttons == 3) // Before the others: they never move.
        {
            ImGui.SameLine(0f, gap);
            if (Icon("clear"u8, LucideIcons.Trash, UiTheme.Danger with { W = 0.22f }, UiTheme.DangerHovered, TextId.BlueprintClear))
            {
                filter.Clear();
            }
        }

        ImGui.SameLine(0f, gap);
        if (Icon("filters"u8, LucideIcons.Funnel, filter.Picked != 0 ? UiTheme.Accent : null, null, TextId.BlueprintFilters))
        {
            Toggle(Panel.Filters);
        }

        var underFilters = Under(gap);
        var onButtons = ImGui.IsItemHovered(ImGuiHoveredFlags.AllowWhenBlockedByActiveItem);

        ImGui.SameLine(0f, gap);
        if (Icon("sort"u8, LucideIcons.ArrowUpDown, filter.Sorted ? UiTheme.Accent : null, null, TextId.BlueprintSortBy))
        {
            Toggle(Panel.Sort);
        }

        var underSort = Under(gap);
        onButtons |= ImGui.IsItemHovered(ImGuiHoveredFlags.AllowWhenBlockedByActiveItem); // They open and close it themselves.

        Quick(filter, BlueprintTraits.FourWheel, 0);
        Quick(filter, BlueprintTraits.Winch, 1);
        Quick(filter, BlueprintTraits.OffRoad, 0);
        Quick(filter, BlueprintTraits.Truck, 1);
        Quick(filter, BlueprintTraits.Hitch, 0);
        Quick(filter, BlueprintTraits.Trailer, 1);

        if (BeginPanel(Panel.Filters, "###blueprint-filters"u8, underFilters, FiltersWidth))
        {
            DrawFilters(filter);
            EndPanel(onButtons);
        }

        if (BeginPanel(Panel.Sort, "###blueprint-sort"u8, underSort, SortWidth))
        {
            DrawSort(filter);
            EndPanel(onButtons);
        }
    }

    private static void DrawFilters(BlueprintFilter filter)
    {
        foreach (var (title, traits) in Groups)
        {
            var offered = 0;
            foreach (var trait in traits)
            {
                offered += (filter.Present & trait) != 0 ? 1 : 0;
            }

            if (offered == 0)
            {
                continue;
            }

            ImGui.PushStyleColor(ImGuiCol.Text, UiTheme.TextDimU32);
            ImGui.TextUnformatted(UiText.Text(title));
            ImGui.PopStyleColor();
            var end = 0f; // Of the pill before, screen x.
            foreach (var trait in traits)
            {
                if ((filter.Present & trait) != 0 && Pill(trait, (filter.Picked & trait) != 0, ref end))
                {
                    filter.Toggle(trait);
                }
            }

            MenuWidgets.Gap(3f);
        }
    }

    private static void DrawSort(BlueprintFilter filter)
    {
        for (var i = 0; i < Sorts.Length; i++)
        {
            if (UiWidgets.Segment(UiText.Label(Sorts[i].Name), filter.Sort == Sorts[i].Sort, i % 2, 2))
            {
                filter.Sort = Sorts[i].Sort;
            }
        }

        MenuWidgets.Gap(3f);
        if (UiWidgets.Segment(UiText.Label(TextId.BlueprintAscending), !filter.Descending, 0, 2))
        {
            filter.Descending = false;
        }

        if (UiWidgets.Segment(UiText.Label(TextId.BlueprintDescending), filter.Descending, 1, 2))
        {
            filter.Descending = true;
        }
    }

    /// <summary>Middle of the bottom of the last button, a little lower.</summary>
    private static Vector2 Under(float gap) =>
        new((ImGui.GetItemRectMin().X + ImGui.GetItemRectMax().X) * 0.5f, ImGui.GetItemRectMax().Y + gap);

    private static void Toggle(Panel panel)
    {
        _panel = _panel == panel ? Panel.None : panel;
        _appearing = true;
    }

    /// <param name="at">Middle of its top; it stays in the window.</param>
    private static bool BeginPanel(Panel panel, ReadOnlySpan<byte> id, Vector2 at, float width)
    {
        if (_panel != panel)
        {
            return false;
        }

        width = UiTheme.Scaled(width);
        at.X = MathF.Max(MathF.Round(at.X - (width * 0.5f)), UiTheme.Scaled(8f));
        ImGui.SetNextWindowPos(at);
        ImGui.SetNextWindowSize(new Vector2(width, 0f));
        if (_appearing)
        {
            ImGui.SetNextWindowFocus(); // Over the list.
            _appearing = false;
        }

        ImGui.PushStyleColor(ImGuiCol.WindowBg, BlueprintColors.Panel with { W = 0.97f });
        ImGui.PushStyleColor(ImGuiCol.Border, BlueprintColors.Line with { W = 0.45f }); // Told apart from the list under it.
        ImGui.PushStyleVar(ImGuiStyleVar.WindowPadding, new Vector2(UiTheme.Scaled(12f)));
        ImGui.PushStyleVar(ImGuiStyleVar.WindowBorderSize, 1f);
        ImGui.Begin(id, BlueprintList.PanelFlags | ImGuiWindowFlags.AlwaysAutoResize);
        return true;
    }

    /// <param name="onButtons">The mouse is on the buttons that open the panels.</param>
    private static void EndPanel(bool onButtons)
    {
        var min = ImGui.GetWindowPos();
        if (ImGui.IsMouseClicked(ImGuiMouseButton.Left) && !onButtons && !ImGui.IsMouseHoveringRect(min, min + ImGui.GetWindowSize(), false))
        {
            _panel = Panel.None;
        }

        ImGui.End();
        ImGui.PopStyleVar(2);
        ImGui.PopStyleColor(2);
    }

    private static void Quick(BlueprintFilter filter, BlueprintTraits trait, int index)
    {
        if (UiWidgets.Segment(trait == BlueprintTraits.FourWheel ? "4x4"u8 : UiText.Label(UiNames.BlueprintTrait(trait)), (filter.Picked & trait) != 0, index, 2))
        {
            filter.Toggle(trait);
        }
    }

    /// <summary>A button as wide as its name, after the one before or on a new line when there is no room left.</summary>
    private static bool Pill(BlueprintTraits trait, bool on, ref float end)
    {
        var name = trait switch
        {
            BlueprintTraits.Light => "< 3.5 t"u8,
            BlueprintTraits.Heavy => "> 3.5 t"u8,
            BlueprintTraits.TwoAxles => "2"u8,
            BlueprintTraits.ThreeAxles => "3"u8,
            BlueprintTraits.ManyAxles => "4+"u8,
            _ => UiText.Text(UiNames.BlueprintTrait(trait)),
        };
        fixed (byte* p = name)
        {
            var width = ImGui.CalcTextSize(p, p + name.Length).X + (2f * UiTheme.Scaled(10f));
            var limit = ImGui.GetWindowPos().X + ImGui.GetWindowWidth() - ImGui.GetStyle().WindowPadding.X;
            if (end > 0f && end + ImGui.GetStyle().ItemSpacing.X + width <= limit)
            {
                ImGui.SameLine();
            }

            ImGui.PushID((int)trait);
            if (on)
            {
                ImGui.PushStyleColor(ImGuiCol.Button, UiTheme.Accent);
                ImGui.PushStyleColor(ImGuiCol.ButtonHovered, UiTheme.AccentHovered);
                ImGui.PushStyleColor(ImGuiCol.ButtonActive, UiTheme.AccentActive);
            }

            var pressed = ImGui.Button(name, new Vector2(width, 0f));
            if (on)
            {
                ImGui.PopStyleColor(3);
            }

            ImGui.PopID();
            end = ImGui.GetItemRectMax().X;
            return pressed;
        }
    }

    private static bool Icon(ReadOnlySpan<byte> id, ReadOnlySpan<byte> icon, Vector4? fill, Vector4? color, TextId hint)
    {
        ImGui.PushID(id);
        if (fill is { } own)
        {
            ImGui.PushStyleColor(ImGuiCol.Button, own);
        }

        if (color is { } text)
        {
            ImGui.PushStyleColor(ImGuiCol.Text, text);
        }

        var side = ImGui.GetFrameHeight();
        ImGui.PushStyleVar(ImGuiStyleVar.FramePadding, Vector2.Zero); // The icon is centred in a square.
        var pressed = ImGui.Button(icon, new Vector2(side));
        ImGui.PopStyleVar();
        ImGui.PopStyleColor((fill != null ? 1 : 0) + (color != null ? 1 : 0));
        ImGui.PopID();
        UiWidgets.Tooltip(UiText.Text(hint));
        return pressed;
    }
}

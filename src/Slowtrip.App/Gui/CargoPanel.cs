using System.Numerics;
using System.Text.Unicode;
using Hexa.NET.ImGui;
using Slowtrip.App.Localization;
using Slowtrip.Sim.Cargo;

namespace Slowtrip.App.Gui;

public enum CargoTab
{
    Vehicle,
    Site,
}

public enum CargoPanelResult
{
    None,

    /// <summary>Close; the goods stay as they are.</summary>
    Confirmed,

    /// <summary>Close, and put the goods back.</summary>
    Cancelled,
}

/// <summary>
/// Middle of the screen at a cargo site: with a trailer, which of the two to load or unload first; then a tab with the goods of the vehicle, to unload, and one with those of the site, to
/// load. The same in both: a quantity, and a button that moves so many at once. Under them, how full the vehicle is, then OK or cancel.
/// Allocation-free.
/// </summary>
public static class CargoPanel
{
    // Unscaled.
    private const float Width = 560f;
    private const float FontScale = 0.9f;
    private const float UnitX = 202f; // Columns, from the left edge of the list.
    private const float StockX = 298f;
    private const float StockWidth = 56f;
    private const float QuantityWidth = 44f;
    private const float MaxWidth = 36f;
    private const float ActionWidth = 74f;
    private const float IconSize = 15f;
    private const float Gap = 4f;
    private const float RowSpacing = 7f; // A line in the middle.
    private const float FooterGap = 12f; // At least, between the last row and what is under the list.
    private const float TabHeight = 28f;
    private const float TabLine = 2f;

    private const int All = -1;

    private static readonly int[] _toUnload = new int[CargoCatalog.Count]; // Per kind: what a click unloads, or All on board.
    private static readonly int[] _toLoad = new int[CargoCatalog.Count]; // Per kind: what a click loads.

    /// <summary>To call when an exchange opens: forgets the quantities typed in the last one.</summary>
    public static void Reset()
    {
        Array.Fill(_toUnload, All);
        Array.Fill(_toLoad, 1);
    }

    /// <param name="site">Name of the place.</param>
    /// <param name="tab">The one shown, changed by a click.</param>
    public static CargoPanelResult Draw(CargoExchange exchange, TextId site, ref CargoTab tab)
    {
        var result = CargoPanelResult.None;
        if (MenuWidgets.Begin("cargo-panel"u8, Width))
        {
            MenuWidgets.Title(UiText.Text(site), 1.15f);
            ImGui.PushFont(UiFonts.Regular, UiFonts.Size * FontScale);
            if (exchange.HasChoice)
            {
                DrawContainers(exchange);
                MenuWidgets.Gap(Gap);
            }

            var trailer = exchange.Selected == 1;
            DrawTab(trailer ? LucideIcons.Container : LucideIcons.Truck, exchange.HasChoice ? TextId.CargoTabOnBoard : TextId.CargoTabVehicle, CargoTab.Vehicle, ref tab, exchange.Hold.Contents.Units);
            ImGui.SameLine(0f, 0f);
            DrawTab(LucideIcons.Warehouse, TextId.CargoTabSite, CargoTab.Site, ref tab);
            MenuWidgets.Gap(Gap);
            DrawColumnNames(tab);
            MenuWidgets.Separator();

            // Room for the longer of the two lists: the panel does not jump from tab to tab, nor as goods leave the vehicle.
            var rows = CountRows(exchange) + 1;
            ImGui.PushStyleVar(ImGuiStyleVar.ItemSpacing, new Vector2(ImGui.GetStyle().ItemSpacing.X, UiTheme.Scaled(RowSpacing)));
            if (ImGui.BeginChild("goods"u8, new Vector2(0f, (rows * ImGui.GetFrameHeightWithSpacing()) + UiTheme.Scaled(FooterGap)), ImGuiChildFlags.None, ImGuiWindowFlags.NoNav))
            {
                DrawGoods(exchange, tab);
                ImGui.SetCursorPosY(ImGui.GetWindowHeight() - ImGui.GetFrameHeight());
                if (tab == CargoTab.Site)
                {
                    DrawDelivered(exchange.Site);
                }
                else
                {
                    DrawDropAll(exchange);
                }
            }

            ImGui.EndChild();
            ImGui.PopStyleVar();
            MenuWidgets.Separator();
            MenuWidgets.Gap(Gap);
            CargoGauge.Draw(exchange.Hold, ImGui.GetContentRegionAvail().X);
            MenuWidgets.Gap(Gap);
            result = DrawButtons();
            ImGui.PopFont();
        }

        MenuWidgets.End();
        return result;
    }

    /// <summary>The vehicle or its trailer: two containers, the goods go to and from the one lit.</summary>
    private static void DrawContainers(CargoExchange exchange)
    {
        Span<byte> buf = stackalloc byte[64];
        ImGui.PushStyleColor(ImGuiCol.Text, UiTheme.TextDim);
        ImGui.TextUnformatted(UiText.Text(TextId.CargoContainer));
        ImGui.PopStyleColor();
        Utf8.TryWrite(buf, $"{LucideIcons.Truck} {UiText.Text(TextId.CargoTabVehicle)}###vehicle\0", out var n);
        var vehicle = UiWidgets.Segment(buf[..n], exchange.Selected == 0, 0, 2);
        Utf8.TryWrite(buf, $"{LucideIcons.Container} {UiText.Text(TextId.CargoTabTrailer)}###trailer\0", out n);
        var trailer = UiWidgets.Segment(buf[..n], exchange.Selected == 1, 1, 2);
        if (vehicle || trailer)
        {
            exchange.Select(trailer ? 1 : 0);
        }
    }

    /// <summary>Half the width, an icon, a name and, unless 0, a badge with a number; underlined when shown.</summary>
    private static void DrawTab(ReadOnlySpan<byte> icon, TextId name, CargoTab self, ref CargoTab tab, int badge = 0)
    {
        var width = ImGui.GetContentRegionAvail().X * (self == CargoTab.Vehicle ? 0.5f : 1f);
        var size = new Vector2(width, UiTheme.Scaled(TabHeight));
        if (ImGui.InvisibleButton(UiText.Label(name), size))
        {
            tab = self;
        }

        var active = tab == self;
        var color = active || ImGui.IsItemHovered() ? UiTheme.TextU32 : UiTheme.TextDimU32;
        var min = ImGui.GetItemRectMin();
        var max = ImGui.GetItemRectMax();
        var draw = ImGui.GetWindowDrawList();
        var line = MathF.Round(UiTheme.Scaled(active ? TabLine : 1f));
        draw.AddRectFilled(new Vector2(min.X, max.Y - line), max, active ? UiTheme.AccentU32 : UiTheme.BorderU32);
        var text = UiText.Text(name);
        var iconSize = InteractionPrompt.TextSize(icon);
        var gap = UiTheme.Scaled(6f);
        ImGui.PushFont(UiFonts.Bold, 0f);
        var textSize = InteractionPrompt.TextSize(text);
        var at = InteractionPrompt.Round(min + ((size - new Vector2(iconSize.X + gap + textSize.X, textSize.Y)) * 0.5f));
        InteractionPrompt.AddText(draw, at + new Vector2(iconSize.X + gap, 0f), color, text);
        ImGui.PopFont();
        InteractionPrompt.AddText(draw, at, active ? UiTheme.AccentHoveredU32 : color, icon);
        if (badge > 0)
        {
            DrawBadge(at + new Vector2(iconSize.X + gap + textSize.X + gap, 0f), badge, active ? UiTheme.AccentU32 : UiTheme.TrackU32);
        }
    }

    /// <summary>A number in a pill one line high, its top left corner at <paramref name="at"/> on the screen.</summary>
    private static void DrawBadge(Vector2 at, int number, uint color)
    {
        Span<byte> buf = stackalloc byte[12];
        Utf8.TryWrite(buf, $"{number}", out var n);
        var size = InteractionPrompt.TextSize(buf[..n]);
        var pill = new Vector2(MathF.Max(size.X + UiTheme.Scaled(10f), size.Y), size.Y);
        var min = InteractionPrompt.Round(at);
        var draw = ImGui.GetWindowDrawList();
        draw.AddRectFilled(min, min + pill, color, pill.Y * 0.5f);
        InteractionPrompt.AddText(draw, InteractionPrompt.Round(min + ((pill - size) * 0.5f)), UiTheme.TextU32, buf[..n]);
    }

    /// <summary>Each centred on its column.</summary>
    private static void DrawColumnNames(CargoTab tab)
    {
        var left = ImGui.GetCursorPosX();
        var width = ImGui.GetContentRegionAvail().X;
        ImGui.PushStyleColor(ImGuiCol.Text, UiTheme.TextDim);
        CenteredText(UiText.Text(TextId.CargoItem), left, UiTheme.Scaled(UnitX));
        ImGui.SameLine();
        if (tab == CargoTab.Site)
        {
            CenteredText(UiText.Text(TextId.CargoAtSite), left + UiTheme.Scaled(StockX), UiTheme.Scaled(StockWidth));
            ImGui.SameLine();
        }

        var controls = ControlsWidth(tab);
        CenteredText(UiText.Text(tab == CargoTab.Vehicle ? TextId.CargoToUnload : TextId.CargoToLoad), left + width - controls, controls);
        ImGui.PopStyleColor();
    }

    /// <summary>Text on the current line, in the middle of a column at <paramref name="x"/> in the window.</summary>
    private static unsafe void CenteredText(ReadOnlySpan<byte> text, float x, float width)
    {
        ImGui.SetCursorPosX(MathF.Round(x + ((width - InteractionPrompt.TextSize(text).X) * 0.5f)));
        fixed (byte* p = text)
        {
            ImGui.TextUnformatted(p, p + text.Length); // Not null-terminated.
        }
    }

    /// <summary>Of the quantity and the button; with Max between them at the site. Pixels.</summary>
    private static float ControlsWidth(CargoTab tab)
    {
        var spacing = ImGui.GetStyle().ItemInnerSpacing.X;
        var width = UiTheme.Scaled(QuantityWidth + ActionWidth) + spacing;
        return tab == CargoTab.Site ? width + UiTheme.Scaled(MaxWidth) + spacing : width;
    }

    private static bool IsListed(CargoExchange exchange, CargoTab tab, CargoKind kind) =>
        (tab == CargoTab.Vehicle ? exchange.Hold.Contents[kind] : exchange.Site.Available(kind)) > 0;

    /// <summary>Most rows either tab has had since the exchange opened.</summary>
    private static int CountRows(CargoExchange exchange)
    {
        var onBoard = 0;
        var atSite = 0;
        for (var i = 0; i < CargoCatalog.Count; i++)
        {
            onBoard += exchange.WasOnBoard((CargoKind)i) ? 1 : 0;
            atSite += exchange.WasAtSite((CargoKind)i) ? 1 : 0;
        }

        return Math.Max(onBoard, atSite);
    }

    private static void DrawGoods(CargoExchange exchange, CargoTab tab)
    {
        var first = true;
        for (var i = 0; i < CargoCatalog.Count; i++)
        {
            var kind = (CargoKind)i;
            if (IsListed(exchange, tab, kind))
            {
                if (!first)
                {
                    DrawRowLine();
                }

                first = false;
                ImGui.PushID(i);
                DrawRow(exchange, tab, kind);
                ImGui.PopID();
            }
        }

        if (first)
        {
            ImGui.AlignTextToFramePadding();
            MenuWidgets.Centered(UiText.Text(tab == CargoTab.Site ? TextId.CargoNothingHere : TextId.CargoEmpty), UiTheme.TextDimU32);
        }
    }

    /// <summary>At the bottom of the vehicle's list.</summary>
    private static void DrawDropAll(CargoExchange exchange)
    {
        var droppable = false;
        for (var i = 0; i < CargoCatalog.Count; i++)
        {
            droppable |= exchange.Hold.Contents[(CargoKind)i] > exchange.Least((CargoKind)i);
        }

        ImGui.BeginDisabled(!droppable);
        if (UiWidgets.DangerOutlineButton(UiText.Label(TextId.CargoDropAll)))
        {
            exchange.DropAll();
        }

        ImGui.EndDisabled();
    }

    /// <summary>At the bottom of the site's list: what was delivered there since the game started.</summary>
    private static void DrawDelivered(CargoSite site)
    {
        Span<byte> buf = stackalloc byte[48];
        var (volume, weight) = site.Delivered;
        Utf8.TryWrite(buf, $"{volume} L · {weight} kg", out var n);
        ImGui.AlignTextToFramePadding();
        MenuWidgets.ValueRow(UiText.Text(TextId.CargoDelivered), buf[..n]);
    }

    /// <summary>Thin line halfway between the last row and the next.</summary>
    private static void DrawRowLine()
    {
        var at = ImGui.GetCursorScreenPos();
        var y = MathF.Round(at.Y - (ImGui.GetStyle().ItemSpacing.Y * 0.5f));
        ImGui.GetWindowDrawList().AddRectFilled(new Vector2(at.X, y), new Vector2(at.X + ImGui.GetContentRegionAvail().X, y + 1f), UiTheme.TrackU32);
    }

    /// <summary>
    /// Picture and name, how many there are on board, volume and weight of one, how many the site has, then what moves them; or
    /// why none can.
    /// </summary>
    private static void DrawRow(CargoExchange exchange, CargoTab tab, CargoKind kind)
    {
        Span<byte> buf = stackalloc byte[48];
        var left = ImGui.GetCursorPosX();
        var width = ImGui.GetContentRegionAvail().X;
        var spec = CargoCatalog.Of(kind);
        ImGui.AlignTextToFramePadding();
        CargoIcon.Draw(kind, UiTheme.Scaled(IconSize), ImGui.GetFrameHeight());
        ImGui.TextUnformatted(UiText.Text(UiNames.Cargo(kind)));
        var onBoard = exchange.Hold.Contents[kind];
        if (onBoard > 0)
        {
            var end = new Vector2(ImGui.GetItemRectMax().X + UiTheme.Scaled(6f), ImGui.GetItemRectMin().Y);
            DrawBadge(end, onBoard, UiTheme.TrackU32);
        }

        ImGui.PushStyleColor(ImGuiCol.Text, UiTheme.TextDim);
        ImGui.SameLine(left + UiTheme.Scaled(UnitX));
        ImGuiText.Line(buf, $"{spec.Volume} L · {spec.Weight} kg");
        ImGui.PopStyleColor();
        ImGui.SameLine();
        if (tab == CargoTab.Site)
        {
            scoped ReadOnlySpan<byte> stock = LucideIcons.Infinity;
            if (!exchange.Site.IsUnlimited(kind))
            {
                Utf8.TryWrite(buf, $"{exchange.Site.Stock[kind]}", out var n);
                stock = buf[..n];
            }

            CenteredText(stock, left + UiTheme.Scaled(StockX), UiTheme.Scaled(StockWidth));
            ImGui.SameLine();
        }

        var controls = ControlsWidth(tab);
        ImGui.SetCursorPosX(left + width - controls);
        if (tab == CargoTab.Vehicle)
        {
            if (!exchange.Site.Accepts(kind))
            {
                DrawNotice(UiText.Text(TextId.CargoRefused), controls);
                return;
            }

            ref var chosen = ref _toUnload[(int)kind];
            var units = DrawTransfer(ref chosen, onBoard, tab);
            if (units > 0)
            {
                exchange.SetOnBoard(kind, onBoard - units);
            }

            return;
        }

        var room = exchange.Most(kind) - onBoard;
        if (room == 0)
        {
            DrawNotice(UiText.Text(TextId.CargoNoRoom), controls);
            return;
        }

        exchange.SetOnBoard(kind, onBoard + DrawTransfer(ref _toLoad[(int)kind], room, tab));
    }

    /// <summary>Why a row has no quantity to set, in a box the size and look of the buttons it replaces.</summary>
    private static void DrawNotice(ReadOnlySpan<byte> text, float width)
    {
        var size = new Vector2(width, ImGui.GetFrameHeight());
        var min = ImGui.GetCursorScreenPos();
        var draw = ImGui.GetWindowDrawList();
        draw.AddRectFilled(min, min + size, UiTheme.FrameU32, ImGui.GetStyle().FrameRounding);
        InteractionPrompt.AddText(draw, InteractionPrompt.Round(min + ((size - InteractionPrompt.TextSize(text)) * 0.5f)), ImGui.GetColorU32(UiTheme.Warning), text);
        ImGui.Dummy(size);
    }

    /// <summary>
    /// The quantity to move, at the site a button for the most of it, and the button that moves it. Returns the units to move now, else 0.
    /// </summary>
    /// <param name="chosen">What the player chose, or <see cref="All"/>. Kept from click to click; less moves when there is less.</param>
    private static int DrawTransfer(ref int chosen, int most, CargoTab tab)
    {
        var spacing = ImGui.GetStyle().ItemInnerSpacing.X;
        var shown = chosen == All ? most : Math.Min(chosen, most);
        var units = Math.Clamp(DrawField(shown), 0, most);
        ImGui.SameLine(0f, spacing);
        if (tab == CargoTab.Site)
        {
            ImGui.BeginDisabled(units == most);
            units = ImGui.Button("Max"u8, new Vector2(UiTheme.Scaled(MaxWidth), 0f)) ? most : units;
            ImGui.EndDisabled();
            ImGui.SameLine(0f, spacing);
        }

        if (units != shown)
        {
            chosen = tab == CargoTab.Vehicle && units == most ? All : units;
        }

        ImGui.BeginDisabled(units == 0);
        var clicked = ImGui.Button(UiText.Label(tab == CargoTab.Site ? TextId.CargoLoad : TextId.CargoUnload), new Vector2(UiTheme.Scaled(ActionWidth), 0f));
        ImGui.EndDisabled();
        return clicked ? units : 0;
    }

    /// <summary>A number to type over, centred: ImGui has no such field, the padding does it. Returns the number in it.</summary>
    private static int DrawField(int number)
    {
        Span<byte> buf = stackalloc byte[12];
        Utf8.TryWrite(buf, $"{number}", out var n);
        var width = UiTheme.Scaled(QuantityWidth);
        var padding = MathF.Max(MathF.Round((width - InteractionPrompt.TextSize(buf[..n]).X) * 0.5f), 0f);
        ImGui.PushStyleVar(ImGuiStyleVar.FramePadding, new Vector2(padding, ImGui.GetStyle().FramePadding.Y));
        ImGui.SetNextItemWidth(width);
        ImGui.InputInt("##quantity"u8, ref number, 0, 0, ImGuiInputTextFlags.AutoSelectAll);
        ImGui.PopStyleVar();
        return number;
    }

    private static CargoPanelResult DrawButtons()
    {
        Span<byte> buf = stackalloc byte[64];
        Utf8.TryWrite(buf, $"{LucideIcons.X} {UiText.Text(TextId.CargoCancel)}###cancel\0", out var n);
        var result = UiWidgets.Segment(buf[..n], false, 0, 2) ? CargoPanelResult.Cancelled : CargoPanelResult.None;
        Utf8.TryWrite(buf, $"{LucideIcons.Check} {UiText.Text(TextId.CargoConfirm)}###confirm\0", out n);
        return UiWidgets.Segment(buf[..n], true, 1, 2) ? CargoPanelResult.Confirmed : result;
    }
}

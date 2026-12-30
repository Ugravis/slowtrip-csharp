using System.Numerics;
using Hexa.NET.ImGui;

namespace Slowtrip.App.Gui;

/// <summary>
/// Lucide icons (https://lucide.dev), merged into the regular UI font: an icon is a single
/// glyph, usable in any label. Codepoints come from lucide-static's font/lucide.css.
/// </summary>
public static unsafe class LucideIcons
{
    /// <summary>Crosshair in a circle.</summary>
    public static ReadOnlySpan<byte> Locate => "\uE1DA"u8;

    /// <summary>Joystick: vehicle (chase) camera.</summary>
    public static ReadOnlySpan<byte> Joystick => "\uE355"u8;

    /// <summary>Feather: fly camera.</summary>
    public static ReadOnlySpan<byte> Feather => "\uE0BE"u8;

    /// <summary>Polygon with vertex handles (vector-polygon): map camera.</summary>
    public static ReadOnlySpan<byte> VectorPolygon => "\uE74C"u8;

    /// <summary>Engine block: engine on/off.</summary>
    public static ReadOnlySpan<byte> Engine => "\uE758"u8;

    /// <summary>Play triangle: start or resume a game.</summary>
    public static ReadOnlySpan<byte> Play => "\uE13C"u8;

    /// <summary>Two bars: pause.</summary>
    public static ReadOnlySpan<byte> Pause => "\uE12E"u8;

    /// <summary>Clapperboard: the film of the blueprints.</summary>
    public static ReadOnlySpan<byte> Clapperboard => "\uE29B"u8;

    /// <summary>Cog: settings.</summary>
    public static ReadOnlySpan<byte> Settings => "\uE154"u8;

    /// <summary>Keyboard: controls.</summary>
    public static ReadOnlySpan<byte> Keyboard => "\uE284"u8;

    /// <summary>Bar chart (bar-chart-3): statistics.</summary>
    public static ReadOnlySpan<byte> BarChart => "\uE2A3"u8;

    /// <summary>Counter-clockwise arrow: restart.</summary>
    public static ReadOnlySpan<byte> RotateCcw => "\uE148"u8;

    /// <summary>Arrow out of a door (log-out): quit to the start menu.</summary>
    public static ReadOnlySpan<byte> LogOut => "\uE10E"u8;

    /// <summary>Power symbol: quit the game.</summary>
    public static ReadOnlySpan<byte> Power => "\uE140"u8;

    /// <summary>Left arrow: back.</summary>
    public static ReadOnlySpan<byte> ArrowLeft => "\uE048"u8;

    /// <summary>Funnel ("filter" in this release): filters.</summary>
    public static ReadOnlySpan<byte> Funnel => "\uE0DC"u8;

    /// <summary>Arrows up and down: sort.</summary>
    public static ReadOnlySpan<byte> ArrowUpDown => "\uE37D"u8;

    /// <summary>Bin (trash-2): clear.</summary>
    public static ReadOnlySpan<byte> Trash => "\uE18E"u8;

    /// <summary>Cross: cancel.</summary>
    public static ReadOnlySpan<byte> X => "\uE1B2"u8;

    /// <summary>Code brackets (code-xml, "code-2" in this release): dev commands.</summary>
    public static ReadOnlySpan<byte> CodeXml => "\uE206"u8;

    /// <summary>Gear.</summary>
    public static ReadOnlySpan<byte> Cog => "\uE30B"u8;

    /// <summary>Road works barrier: work mode.</summary>
    public static ReadOnlySpan<byte> Construction => "\uE3B4"u8;

    /// <summary>Padlock.</summary>
    public static ReadOnlySpan<byte> Lock => "\uE10B"u8;

    /// <summary>Turtle: low range.</summary>
    public static ReadOnlySpan<byte> Turtle => "\uE4F9"u8;

    /// <summary>Boat anchor: winch.</summary>
    public static ReadOnlySpan<byte> Anchor => "\uE03F"u8;

    /// <summary>Ship's wheel: rear steering.</summary>
    public static ReadOnlySpan<byte> ShipWheel => "\uE502"u8;

    /// <summary>Arrow into a door (log-in): get in.</summary>
    public static ReadOnlySpan<byte> LogIn => "\uE10D"u8;

    /// <summary>P in a square (parking-square): parking brake.</summary>
    public static ReadOnlySpan<byte> ParkingSquare => "\uE3CB"u8;

    /// <summary>Light bulb: headlights.</summary>
    public static ReadOnlySpan<byte> Lightbulb => "\uE1C2"u8;

    /// <summary>Hand torch: flashlight.</summary>
    public static ReadOnlySpan<byte> Flashlight => "\uE0D3"u8;

    /// <summary>Camera with turning arrows: change view.</summary>
    public static ReadOnlySpan<byte> SwitchCamera => "\uE17C"u8;

    /// <summary>Plane: fly.</summary>
    public static ReadOnlySpan<byte> Plane => "\uE1DE"u8;

    /// <summary>Plane landing.</summary>
    public static ReadOnlySpan<byte> PlaneLanding => "\uE3CD"u8;

    /// <summary>Arrow turning back (undo-2).</summary>
    public static ReadOnlySpan<byte> Undo => "\uE2A1"u8;

    /// <summary>Opposite arrows: next vehicle.</summary>
    public static ReadOnlySpan<byte> ArrowRightLeft => "\uE417"u8;

    /// <summary>Gauge: tire pressure.</summary>
    public static ReadOnlySpan<byte> Gauge => "\uE1BF"u8;

    /// <summary>Equilateral triangle (triangle): tow bar.</summary>
    public static ReadOnlySpan<byte> Triangle => "\uE192"u8;

    /// <summary>Exclamation mark in a triangle (triangle-alert): damage.</summary>
    public static ReadOnlySpan<byte> TriangleAlert => "\uE193"u8;

    /// <summary>Wrench: repaired.</summary>
    public static ReadOnlySpan<byte> Wrench => "\uE1B1"u8;

    /// <summary>Crossed-out power symbol: engine stalled.</summary>
    public static ReadOnlySpan<byte> PowerOff => "\uE209"u8;

    /// <summary>Check mark: confirm.</summary>
    public static ReadOnlySpan<byte> Check => "\uE06C"u8;

    /// <summary>Truck: goods of the vehicle.</summary>
    public static ReadOnlySpan<byte> Truck => "\uE194"u8;

    /// <summary>Warehouse: goods of a site.</summary>
    public static ReadOnlySpan<byte> Warehouse => "\uE3E6"u8;

    /// <summary>Infinity: a stock without limit.</summary>
    public static ReadOnlySpan<byte> Infinity => "\uE1E7"u8;

    /// <summary>Siren: rotating beacon.</summary>
    public static ReadOnlySpan<byte> Siren => "\uE2EF"u8;

    /// <summary>Links of a chain, apart (link-horizontal-broken): tracks over the wheels.</summary>
    public static ReadOnlySpan<byte> LinkBroken => "\uE19D"u8;

    /// <summary>Two links of a chain (link-2): attach a trailer.</summary>
    public static ReadOnlySpan<byte> Link => "\uE103"u8;

    /// <summary>The same, crossed out (link-2-off): detach it.</summary>
    public static ReadOnlySpan<byte> Unlink => "\uE104"u8;

    /// <summary>Right-angled triangle (triangle-right): loading ramps.</summary>
    public static ReadOnlySpan<byte> Ramp => "\uE4ED"u8;

    /// <summary>Lasso: straps.</summary>
    public static ReadOnlySpan<byte> Lasso => "\uE1CE"u8;

    /// <summary>Shipping container: goods of a trailer.</summary>
    public static ReadOnlySpan<byte> Container => "\uE4D5"u8;

    /// <summary>Drafting compass: blueprints.</summary>
    public static ReadOnlySpan<byte> DraftingCompass => "\uE527"u8;

    /// <summary>Painter's palette: the themes of the blueprints.</summary>
    public static ReadOnlySpan<byte> Palette => "\uE1DD"u8;

    /// <summary>Corners of a frame (maximize): full screen.</summary>
    public static ReadOnlySpan<byte> Maximize => "\uE112"u8;

    /// <summary>Corners turned inwards (minimize): out of the full screen.</summary>
    public static ReadOnlySpan<byte> Minimize => "\uE11A"u8;

    /// <summary>Two columns (columns-2): side by side.</summary>
    public static ReadOnlySpan<byte> Columns => "\uE098"u8;

    public static ReadOnlySpan<byte> Eye => "\uE0BA"u8;

    public static ReadOnlySpan<byte> EyeOff => "\uE0BB"u8;

    public static ReadOnlySpan<byte> ChevronDown => "\uE06D"u8;

    public static ReadOnlySpan<byte> ChevronRight => "\uE06F"u8;

    /// <summary>Merges the embedded icon font into the last added font. Call once, at startup.</summary>
    /// <param name="size">Size of the font merged into, in pixels.</param>
    public static void MergeInto(ImFontAtlasPtr atlas, float size)
    {
        var config = ImGui.ImFontConfig();
        config.MergeMode = true;
        config.FontDataOwnedByAtlas = true;
        config.GlyphMinAdvanceX = size; // Fixed width: icons line up.
        config.GlyphOffset = new Vector2(0f, 2f); // Lucide glyphs sit high on the baseline.
        UiFonts.AddEmbedded(atlas, "Fonts/lucide.ttf", size, config);
        config.Destroy();
    }
}

using Hexa.NET.ImGui;

namespace Slowtrip.App.Gui;

/// <summary>
/// Global zoom of every ImGui window: sizes, paddings and fonts scale together from the style
/// captured at construction. Fonts stay sharp: the renderer rebuilds glyphs at the new size.
/// </summary>
public sealed unsafe class UiScale
{
    public const float Min = 0.5f;
    public const float Max = 3f;
    public const float Step = 0.1f;

    private readonly ImGuiStyle _baseStyle;

    /// <summary>Snapshots the current style as the 100% reference. Call after the ImGui context and style exist.</summary>
    public UiScale() => _baseStyle = *ImGui.GetStyle().Handle;

    public float Scale { get; private set; } = 1f;

    public void ZoomIn() => Set(Scale + Step);

    public void ZoomOut() => Set(Scale - Step);

    public void Reset() => Set(1f);

    public void Set(float scale)
    {
        // Rounded so repeated steps do not drift (1.1 + 0.1 - 0.1 == 1.1).
        scale = MathF.Round(Math.Clamp(scale, Min, Max) / Step) * Step;
        if (scale == Scale)
        {
            return;
        }

        Scale = scale;
        var style = ImGui.GetStyle();
        *style.Handle = _baseStyle;
        style.ScaleAllSizes(scale);
        style.FontScaleMain = scale;
    }
}

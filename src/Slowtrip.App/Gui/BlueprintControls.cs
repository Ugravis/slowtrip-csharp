using System.Numerics;
using Hexa.NET.ImGui;
using Slowtrip.App.Localization;
using Slowtrip.Render.Holograms;
using Slowtrip.Vehicles.Display;

namespace Slowtrip.App.Gui;

/// <summary>Bar under the hologram: its views, what it does, how far it is taken apart. Allocation-free.</summary>
internal static class BlueprintControls
{
    private const float Quarter = MathF.PI * 0.5f;
    private const int Views = 5;

    /// <summary>Draws the bar, its bottom centre at <paramref name="bottom"/>. Returns its height.</summary>
    public static float Draw(ref BlueprintOptions options, HologramView view, VehicleBlueprint blueprint, Vector2 bottom, float width)
    {
        var height = 0f;
        ImGui.SetNextWindowPos(bottom, ImGuiCond.Always, new Vector2(0.5f, 1f));
        ImGui.SetNextWindowSize(new Vector2(width, 0f));
        ImGui.PushStyleColor(ImGuiCol.WindowBg, BlueprintColors.Panel);
        if (ImGui.Begin("###blueprint-controls"u8, BlueprintList.PanelFlags | ImGuiWindowFlags.AlwaysAutoResize))
        {
            // Plans show the front on the left, as the list does.
            View(view, TextId.BlueprintView3d, 0, HologramView.Default.X, HologramView.Default.Y, flat: false);
            View(view, TextId.BlueprintViewSide, 1, -Quarter, 0f, flat: true);
            View(view, TextId.BlueprintViewFront, 2, MathF.PI, 0f, flat: true);
            View(view, TextId.BlueprintViewTop, 3, -Quarter, -Quarter, flat: true);
            View(view, TextId.BlueprintViewUnder, 4, -Quarter, Quarter, flat: true);

            UiWidgets.Checkbox(UiText.Label(TextId.BlueprintTurn), ref options.Turning);
            Next();
            UiWidgets.Checkbox(UiText.Label(TextId.BlueprintDimensions), ref options.Dimensions);
            Next();
            UiWidgets.Checkbox(UiText.Label(TextId.BlueprintRun), ref options.Running);
            if (blueprint.Definition.Driveline.FourWheelDrive)
            {
                Next();
                UiWidgets.Checkbox(UiText.Label(TextId.HudFourWheelDrive), ref options.FourWheel);
            }

            var percent = options.Explode * 100f;
            UiWidgets.Slider(UiText.Label(TextId.BlueprintExplode), ref percent, 0f, 100f, "F0");
            options.Explode = percent * 0.01f;
            height = ImGui.GetWindowHeight();
        }

        ImGui.End();
        ImGui.PopStyleColor();
        return height;
    }

    private static void Next() => ImGui.SameLine(0f, UiTheme.Scaled(16f));

    private static void View(HologramView view, TextId name, int index, float yaw, float pitch, bool flat)
    {
        var active = flat
            ? view.Flatness > 0.5f && MathF.Abs(view.Pitch - pitch) < 0.3f && MathF.Abs(MathF.IEEERemainder(view.Yaw - yaw, MathF.Tau)) < 0.3f
            : view.Flatness <= 0.5f;
        if (UiWidgets.Segment(UiText.Label(name), active, index, Views))
        {
            view.Look(yaw, pitch, flat);
        }
    }
}

using System.Numerics;
using Hexa.NET.ImGui;
using Slowtrip.App.Localization;
using Slowtrip.Render.Holograms;
using Slowtrip.Vehicles.Definitions;
using Slowtrip.Vehicles.Display;

namespace Slowtrip.App.Gui;

/// <summary>The name of each kind of part shown, in a column on each side of the hologram, a line to the part. Allocation-free after construction.</summary>
internal sealed unsafe class BlueprintLabels
{
    /// <summary>What a column of names takes on each side of the hologram, unscaled.</summary>
    public const float Room = 185f;

    private const float Row = 20f; // Unscaled, as the ones below.
    private const float SwapSlack = 40f; // A part must be this far past the middle for its name to change side.
    private const float EaseRate = 10f; // Per second.

    private readonly Vector2[] _anchors = new Vector2[VehicleBlueprint.KindCount];
    private readonly float[] _heights = new float[VehicleBlueprint.KindCount]; // Shown, eased.
    private readonly bool[] _right = new bool[VehicleBlueprint.KindCount];
    private readonly bool[] _placed = new bool[VehicleBlueprint.KindCount];
    private readonly int[] _order = new int[VehicleBlueprint.KindCount];

    public void Reset() => Array.Clear(_placed);

    /// <param name="partner">What it is hitched to, named along with it; null for none.</param>
    /// <param name="kinds">Bit per kind to name.</param>
    public void Draw(ImDrawListPtr list, BlueprintStage stage, BlueprintStage? partner, ulong kinds, float explode)
    {
        var (min, max) = (stage.Min, stage.Max);
        var count = 0;
        var seen = 0UL;
        Gather(stage, kinds, explode, ref count, ref seen);
        if (partner != null)
        {
            Gather(partner, kinds, explode, ref count, ref seen);
        }

        // As many names on each side, wherever most parts are.
        var middle = count > 0 ? _anchors[_order[count / 2]].X : 0f;
        for (var i = 0; i < count; i++)
        {
            var kind = _order[i];
            var slack = _placed[kind] ? UiTheme.Scaled(SwapSlack) : 0f;
            var right = _right[kind] ? _anchors[kind].X > middle - slack : _anchors[kind].X > middle + slack;
            _placed[kind] &= right == _right[kind];
            _right[kind] = right;
        }

        Side(list, stage.Blueprint.Definition, count, right: false, min, max);
        Side(list, stage.Blueprint.Definition, count, right: true, min, max);
    }

    /// <summary>The first part of each kind not seen yet.</summary>
    private void Gather(BlueprintStage stage, ulong kinds, float explode, ref int count, ref ulong seen)
    {
        kinds &= ~stage.Absent;
        foreach (ref readonly var part in stage.Blueprint.Parts)
        {
            var bit = VehicleBlueprint.MaskOf(part.Kind);
            if ((seen & bit) != 0 || (kinds & bit) == 0 || !stage.View.Project(stage.CenterOf(part, explode), out var at))
            {
                continue;
            }

            seen |= bit; // The first of each kind.
            var kind = (int)part.Kind;
            _anchors[kind] = at;
            var place = count++;
            for (; place > 0 && _anchors[_order[place - 1]].X > at.X; place--) // Left to right: an insertion sort, on a handful.
            {
                _order[place] = _order[place - 1];
            }

            _order[place] = kind;
        }
    }

    private void Side(ImDrawListPtr list, VehicleDefinition d, int count, bool right, Vector2 min, Vector2 max)
    {
        // Top to bottom, as the parts.
        Span<int> column = stackalloc int[VehicleBlueprint.KindCount];
        var rows = 0;
        for (var i = 0; i < count; i++)
        {
            var kind = _order[i];
            if (_right[kind] != right)
            {
                continue;
            }

            var at = rows++;
            for (; at > 0 && _anchors[column[at - 1]].Y > _anchors[kind].Y; at--)
            {
                column[at] = column[at - 1];
            }

            column[at] = kind;
        }

        var row = MathF.Min(UiTheme.Scaled(Row), (max.Y - min.Y) / Math.Max(rows, 1));
        var ease = 1f - MathF.Exp(-EaseRate * ImGui.GetIO().DeltaTime);
        var next = min.Y;
        for (var i = 0; i < rows; i++)
        {
            var kind = column[i];
            // Level with its part if there is room, below the one before, above what is left.
            var y = Math.Clamp(_anchors[kind].Y - (row * 0.5f), next, MathF.Max(next, max.Y - ((rows - i) * row)));
            next = y + row;
            _heights[kind] = _placed[kind] ? _heights[kind] + ((y - _heights[kind]) * ease) : y;
            _placed[kind] = true;
            Label(list, d, (BlueprintPartKind)kind, _anchors[kind], new Vector2(right ? max.X : min.X, _heights[kind] + (row * 0.5f)), right);
        }
    }

    private static void Label(ImDrawListPtr list, VehicleDefinition d, BlueprintPartKind kind, Vector2 anchor, Vector2 at, bool right)
    {
        var name = UiText.Text(UiNames.BlueprintPart(d, kind));
        var color = ImGui.GetColorU32(new Vector4(BlueprintColors.Of(kind), 0.95f));
        var faint = ImGui.GetColorU32(new Vector4(BlueprintColors.Of(kind), 0.4f));
        fixed (byte* p = name)
        {
            var size = ImGui.CalcTextSize(p, p + name.Length);
            var inward = right ? -1f : 1f;
            var text = new Vector2(MathF.Round(right ? at.X - size.X : at.X), MathF.Round(at.Y - (size.Y * 0.5f)));
            var start = new Vector2(at.X + (inward * (size.X + UiTheme.Scaled(6f))), at.Y);
            var elbow = start + new Vector2(inward * UiTheme.Scaled(14f), 0f);
            list.AddLine(start, elbow, faint, UiTheme.Scaled(1f));
            list.AddLine(elbow, anchor, faint, UiTheme.Scaled(1f));
            list.AddCircleFilled(anchor, UiTheme.Scaled(2.5f), color, 10);
            list.AddText(text, color, p, p + name.Length);
        }
    }
}

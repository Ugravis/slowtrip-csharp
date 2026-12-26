using System.Numerics;
using Hexa.NET.ImGui;
using Slowtrip.Sim.Cargo;

namespace Slowtrip.App.Gui;

/// <summary>
/// A small picture of each kind of goods, in flat shaded facets lit from the top left: vector shapes, sharp at any scale.
/// Drawn into ImGui's own buffers: allocation-free.
/// </summary>
public static class CargoIcon
{
    private const float TextGap = 6f; // Unscaled, before what follows.

    /// <summary>Draws the picture at the cursor, centred on a line of <paramref name="lineHeight"/> pixels, the next item beside it.</summary>
    /// <param name="size">Of the picture, pixels. May be taller than the line.</param>
    public static void Draw(CargoKind kind, float size, float lineHeight)
    {
        var at = ImGui.GetCursorScreenPos();
        Draw(ImGui.GetWindowDrawList(), kind, InteractionPrompt.Round(at + new Vector2(0f, (lineHeight - size) * 0.5f)), size);
        ImGui.Dummy(new Vector2(size, lineHeight));
        ImGui.SameLine(0f, UiTheme.Scaled(TextGap));
    }

    /// <param name="at">Top left corner on the screen.</param>
    public static void Draw(ImDrawListPtr draw, CargoKind kind, Vector2 at, float size)
    {
        var pen = new Pen(draw, at, size);
        switch (kind)
        {
            case CargoKind.FoodCrate:
                FoodCrate(pen);
                break;
            case CargoKind.WaterCan:
                WaterCan(pen);
                break;
            case CargoKind.GasBottle:
                GasBottle(pen);
                break;
            case CargoKind.Bedding:
                Bedding(pen);
                break;
            case CargoKind.Tent:
                Tent(pen);
                break;
            case CargoKind.Generator:
                Generator(pen);
                break;
            case CargoKind.SupplyPallet:
                SupplyPallet(pen);
                break;
            case CargoKind.SpareParts:
                SpareParts(pen);
                break;
            case CargoKind.RockSamples:
                RockSamples(pen);
                break;
            default:
                Fuel(pen);
                break;
        }
    }

    /// <summary>Open wooden crate, apples showing.</summary>
    private static void FoodCrate(in Pen pen)
    {
        pen.Box(0.5f, 0.28f, 0.46f, 0.36f, 0x5C3B1C, 0xC98F4E, 0x94622F);
        pen.Ball(0.34f, 0.40f, 0.15f, 0xD9382E, 0xF58A78);
        pen.Ball(0.66f, 0.40f, 0.15f, 0x6DB33F, 0xB7E08A);
        pen.Ball(0.5f, 0.33f, 0.16f, 0xE8483A, 0xFFA08E);
        pen.Quad(0.04f, 0.46f, 0.5f, 0.64f, 0.5f, 1.0f, 0.04f, 0.82f, 0xC98F4E);
        pen.Quad(0.5f, 0.64f, 0.96f, 0.46f, 0.96f, 0.82f, 0.5f, 1.0f, 0x94622F);
        pen.Quad(0.04f, 0.61f, 0.5f, 0.79f, 0.5f, 0.84f, 0.04f, 0.66f, 0x7A4E24);
        pen.Quad(0.5f, 0.79f, 0.96f, 0.61f, 0.96f, 0.66f, 0.5f, 0.84f, 0x5C3B1C);
    }

    /// <summary>Blue jerrican: handle, cap, cross pressed into its side.</summary>
    private static void WaterCan(in Pen pen)
    {
        pen.Quad(0.40f, 0.05f, 0.74f, 0.02f, 0.74f, 0.09f, 0.40f, 0.12f, 0x1F6FB5);
        pen.Quad(0.40f, 0.06f, 0.48f, 0.06f, 0.48f, 0.26f, 0.40f, 0.26f, 0x1F6FB5);
        pen.Quad(0.66f, 0.04f, 0.74f, 0.04f, 0.74f, 0.24f, 0.66f, 0.24f, 0x17568F);
        pen.Quad(0.08f, 0.30f, 0.28f, 0.18f, 0.90f, 0.18f, 0.68f, 0.30f, 0x8FD0FF);
        pen.Quad(0.68f, 0.30f, 0.90f, 0.18f, 0.90f, 0.84f, 0.68f, 0.98f, 0x1B62A3);
        pen.Quad(0.08f, 0.30f, 0.68f, 0.30f, 0.68f, 0.98f, 0.08f, 0.98f, 0x3FA0EA);
        pen.Line(0.19f, 0.42f, 0.57f, 0.86f, 0.07f, 0x7CC4FA);
        pen.Line(0.57f, 0.42f, 0.19f, 0.86f, 0.07f, 0x7CC4FA);
        pen.Quad(0.18f, 0.10f, 0.34f, 0.10f, 0.34f, 0.25f, 0.18f, 0.25f, 0xF2F5F8);
        pen.Quad(0.28f, 0.10f, 0.34f, 0.10f, 0.34f, 0.25f, 0.28f, 0.25f, 0xB4BEC9);
    }

    /// <summary>Red cylinder with a domed top and a steel valve.</summary>
    private static void GasBottle(in Pen pen)
    {
        pen.Quad(0.38f, 0.04f, 0.62f, 0.04f, 0.62f, 0.24f, 0.38f, 0.24f, 0xC3CAD3);
        pen.Quad(0.52f, 0.04f, 0.62f, 0.04f, 0.62f, 0.24f, 0.52f, 0.24f, 0x7E8894);
        pen.Ellipse(0.5f, 0.88f, 0.30f, 0.10f, 0x8E1F1A);
        pen.Ellipse(0.5f, 0.34f, 0.30f, 0.16f, 0xF0705F);
        pen.Quad(0.20f, 0.34f, 0.80f, 0.34f, 0.80f, 0.88f, 0.20f, 0.88f, 0xD93A2F);
        pen.Quad(0.62f, 0.34f, 0.80f, 0.34f, 0.80f, 0.88f, 0.62f, 0.95f, 0xA3261F);
        pen.Quad(0.28f, 0.34f, 0.38f, 0.34f, 0.38f, 0.94f, 0.28f, 0.91f, 0xFF9A8A);
    }

    /// <summary>Rolled mattress seen from one end, two straps.</summary>
    private static void Bedding(in Pen pen)
    {
        pen.Ellipse(0.80f, 0.42f, 0.18f, 0.30f, 0x6A4BC4);
        pen.Quad(0.28f, 0.28f, 0.80f, 0.12f, 0.80f, 0.72f, 0.28f, 0.92f, 0x8A6BE0);
        pen.Quad(0.28f, 0.28f, 0.80f, 0.12f, 0.80f, 0.28f, 0.28f, 0.45f, 0xB9A3FA);
        pen.Quad(0.28f, 0.74f, 0.80f, 0.56f, 0.80f, 0.72f, 0.28f, 0.92f, 0x5F42B0);
        pen.Quad(0.54f, 0.20f, 0.61f, 0.18f, 0.61f, 0.79f, 0.54f, 0.82f, 0x2F2458);
        pen.Quad(0.76f, 0.13f, 0.83f, 0.12f, 0.83f, 0.71f, 0.76f, 0.74f, 0x2F2458);
        pen.Ellipse(0.28f, 0.60f, 0.22f, 0.32f, 0xDDD2FF);
        pen.Ellipse(0.28f, 0.60f, 0.15f, 0.22f, 0x8A6BE0);
        pen.Ellipse(0.28f, 0.60f, 0.10f, 0.15f, 0xDDD2FF);
        pen.Ellipse(0.28f, 0.60f, 0.045f, 0.07f, 0x5F42B0);
    }

    /// <summary>Orange ridge tent, its entrance open.</summary>
    private static void Tent(in Pen pen)
    {
        pen.Quad(0.34f, 0.18f, 0.72f, 0.06f, 0.99f, 0.68f, 0.66f, 0.94f, 0xC25A12);
        pen.Triangle(0.34f, 0.18f, 0.66f, 0.94f, 0.01f, 0.84f, 0xFF9A3D);
        pen.Triangle(0.34f, 0.40f, 0.47f, 0.91f, 0.20f, 0.87f, 0x4A2208);
        pen.Triangle(0.34f, 0.40f, 0.20f, 0.87f, 0.12f, 0.855f, 0xFFC48A); // Flap turned back.
    }

    /// <summary>Yellow housing with a vent and a carrying bar, on a dark base.</summary>
    private static void Generator(in Pen pen)
    {
        pen.Box(0.5f, 0.52f, 0.46f, 0.12f, 0x565D6A, 0x565D6A, 0x3E444F);
        pen.Box(0.5f, 0.20f, 0.44f, 0.36f, 0xFFE27A, 0xF5BE1E, 0xB98508);
        pen.Quad(0.60f, 0.63f, 0.86f, 0.53f, 0.86f, 0.58f, 0.60f, 0.68f, 0x3A2C08);
        pen.Quad(0.60f, 0.72f, 0.86f, 0.62f, 0.86f, 0.67f, 0.60f, 0.77f, 0x3A2C08);
        pen.Ball(0.27f, 0.62f, 0.09f, 0xD9382E, 0xFF9A8A);
        pen.Line(0.28f, 0.36f, 0.28f, 0.16f, 0.07f, 0x454B57);
        pen.Line(0.72f, 0.36f, 0.72f, 0.16f, 0.07f, 0x30343C);
        pen.Line(0.25f, 0.16f, 0.75f, 0.16f, 0.08f, 0x5D6574);
    }

    /// <summary>Wrapped load on a wooden pallet, held by an orange strap, as at the depot.</summary>
    private static void SupplyPallet(in Pen pen)
    {
        pen.Box(0.5f, 0.52f, 0.48f, 0.10f, 0xD9A566, 0xB98246, 0x80552A);
        pen.Box(0.5f, 0.06f, 0.42f, 0.44f, 0xE6EDF3, 0xB3C0CC, 0x7C8A98);
        pen.Quad(0.23f, 0.325f, 0.35f, 0.37f, 0.35f, 0.81f, 0.23f, 0.765f, 0xF08A24);
        pen.Quad(0.23f, 0.325f, 0.65f, 0.119f, 0.77f, 0.165f, 0.35f, 0.37f, 0xFFB45E);
    }

    /// <summary>Thick steel nut.</summary>
    private static void SpareParts(in Pen pen)
    {
        pen.Quad(0.03f, 0.40f, 0.265f, 0.66f, 0.265f, 0.94f, 0.03f, 0.68f, 0x9AA6B4);
        pen.Quad(0.265f, 0.66f, 0.735f, 0.66f, 0.735f, 0.94f, 0.265f, 0.94f, 0x77838F);
        pen.Quad(0.735f, 0.66f, 0.97f, 0.40f, 0.97f, 0.68f, 0.735f, 0.94f, 0x4E5863);
        pen.Quad(0.265f, 0.14f, 0.735f, 0.14f, 0.97f, 0.40f, 0.03f, 0.40f, 0xD5DDE6);
        pen.Quad(0.03f, 0.40f, 0.97f, 0.40f, 0.735f, 0.66f, 0.265f, 0.66f, 0xD5DDE6);
        pen.Quad(0.05f, 0.38f, 0.95f, 0.38f, 0.95f, 0.42f, 0.05f, 0.42f, 0xD5DDE6); // Over the seam.
        pen.Ellipse(0.5f, 0.40f, 0.25f, 0.155f, 0x8995A2);
        pen.Ellipse(0.5f, 0.42f, 0.21f, 0.12f, 0x23282F);
    }

    /// <summary>Faceted grey-brown rock with a pink crystal in it.</summary>
    private static void RockSamples(in Pen pen)
    {
        pen.Triangle(0.03f, 0.68f, 0.20f, 0.30f, 0.40f, 0.50f, 0xB5A89C);
        pen.Triangle(0.20f, 0.30f, 0.50f, 0.10f, 0.40f, 0.50f, 0xD8CEC4);
        pen.Quad(0.50f, 0.10f, 0.80f, 0.24f, 0.70f, 0.56f, 0.40f, 0.50f, 0xA39588);
        pen.Triangle(0.80f, 0.24f, 0.98f, 0.64f, 0.70f, 0.56f, 0x72665C);
        pen.Triangle(0.03f, 0.68f, 0.40f, 0.50f, 0.26f, 0.92f, 0x8D8076);
        pen.Quad(0.40f, 0.50f, 0.70f, 0.56f, 0.72f, 0.92f, 0.26f, 0.92f, 0x7A6E64);
        pen.Triangle(0.70f, 0.56f, 0.98f, 0.64f, 0.72f, 0.92f, 0x51483F);
        pen.Quad(0.44f, 0.58f, 0.52f, 0.44f, 0.56f, 0.62f, 0.50f, 0.76f, 0xFFB3D1);
        pen.Triangle(0.52f, 0.44f, 0.64f, 0.60f, 0.50f, 0.76f, 0xD9659A);
    }

    /// <summary>Amber drop.</summary>
    private static void Fuel(in Pen pen)
    {
        pen.Triangle(0.5f, 0.03f, 0.79f, 0.52f, 0.21f, 0.52f, 0xD9A21B);
        pen.Ellipse(0.5f, 0.64f, 0.32f, 0.32f, 0xD9A21B);
        pen.Ellipse(0.40f, 0.70f, 0.10f, 0.14f, 0xFFDD7A);
    }

    /// <summary>Draws in a square where 0,0 is the top left corner and 1,1 the bottom right one. Colours are 0xRRGGBB.</summary>
    internal readonly struct Pen(ImDrawListPtr draw, Vector2 at, float size)
    {
        private const float BoxSlope = 0.18f; // Half the height of the top of a box: its sides fall as much from its corners to its front.

        public void Triangle(float ax, float ay, float bx, float by, float cx, float cy, uint color) =>
            draw.AddTriangleFilled(P(ax, ay), P(bx, by), P(cx, cy), Abgr(color));

        /// <summary>Convex, corners in clockwise order.</summary>
        public void Quad(float ax, float ay, float bx, float by, float cx, float cy, float dx, float dy, uint color) =>
            draw.AddQuadFilled(P(ax, ay), P(bx, by), P(cx, cy), P(dx, dy), Abgr(color));

        public void Ellipse(float x, float y, float radiusX, float radiusY, uint color) =>
            draw.AddEllipseFilled(P(x, y), new Vector2(radiusX, radiusY) * size, Abgr(color));

        public void Line(float ax, float ay, float bx, float by, float thickness, uint color) =>
            draw.AddLine(P(ax, ay), P(bx, by), Abgr(color), thickness * size);

        /// <summary>Sphere: a disc with a glint.</summary>
        public void Ball(float x, float y, float radius, uint color, uint glint)
        {
            draw.AddCircleFilled(P(x, y), radius * size, Abgr(color));
            draw.AddCircleFilled(P(x - (radius * 0.3f), y - (radius * 0.35f)), radius * 0.4f * size, Abgr(glint));
        }

        /// <summary>Box seen from one corner, above: its top, its left side and its right side.</summary>
        /// <param name="x">Of the corner in front.</param>
        /// <param name="y">Of the corner behind, the highest.</param>
        public void Box(float x, float y, float halfWidth, float height, uint top, uint left, uint right)
        {
            var side = y + BoxSlope;
            var front = side + BoxSlope;
            Quad(x, y, x + halfWidth, side, x, front, x - halfWidth, side, top);
            Quad(x - halfWidth, side, x, front, x, front + height, x - halfWidth, side + height, left);
            Quad(x, front, x + halfWidth, side, x + halfWidth, side + height, x, front + height, right);
        }

        private Vector2 P(float x, float y) => at + (new Vector2(x, y) * size);

        private static uint Abgr(uint rgb) => 0xFF000000u | ((rgb & 0xFFu) << 16) | (rgb & 0xFF00u) | (rgb >> 16);
    }
}

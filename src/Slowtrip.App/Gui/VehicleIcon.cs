using System.Numerics;
using Hexa.NET.ImGui;
using Slowtrip.Vehicles.Definitions;

namespace Slowtrip.App.Gui;

/// <summary>
/// A small picture of each broad sort of vehicle, seen from the side and facing left, in the flat style of the goods
/// (<see cref="CargoIcon"/>). Allocation-free.
/// </summary>
public static class VehicleIcon
{
    private const float TextGap = 6f; // Unscaled, before what follows.
    private const uint Tire = 0x23282F;
    private const uint Hub = 0x9AA6B4;
    private const uint Glass = 0x9AD4F5;
    private const uint Frame = 0x4E5863;
    private const uint CycleFrame = 0x2FA7A0;
    private const uint MotorcycleBody = 0xD8432F;

    /// <summary>Draws the picture at the cursor, centred on a line of <paramref name="lineHeight"/> pixels, the next item beside it.</summary>
    public static void Draw(VehicleCategory category, float size, float lineHeight)
    {
        var at = ImGui.GetCursorScreenPos();
        var pen = new CargoIcon.Pen(ImGui.GetWindowDrawList(), InteractionPrompt.Round(at + new Vector2(0f, (lineHeight - size) * 0.5f)), size);
        switch (category)
        {
            case VehicleCategory.Car:
                pen.Quad(0.26f, 0.32f, 0.64f, 0.32f, 0.82f, 0.52f, 0.14f, 0.52f, 0xE8604F);
                pen.Quad(0.30f, 0.37f, 0.45f, 0.37f, 0.45f, 0.51f, 0.21f, 0.51f, Glass);
                pen.Quad(0.49f, 0.37f, 0.62f, 0.37f, 0.74f, 0.51f, 0.49f, 0.51f, Glass);
                pen.Quad(0.02f, 0.52f, 0.98f, 0.50f, 0.98f, 0.74f, 0.02f, 0.74f, 0xC93A2F);
                Wheel(pen, 0.24f, 0.75f, 0.13f);
                Wheel(pen, 0.76f, 0.75f, 0.13f);
                break;
            case VehicleCategory.Pickup:
                pen.Quad(0.28f, 0.24f, 0.56f, 0.24f, 0.60f, 0.48f, 0.20f, 0.48f, 0x6DB0EC);
                pen.Quad(0.31f, 0.29f, 0.52f, 0.29f, 0.54f, 0.47f, 0.25f, 0.47f, Glass);
                pen.Quad(0.01f, 0.47f, 0.99f, 0.47f, 0.99f, 0.70f, 0.01f, 0.70f, 0x2F7CC4);
                pen.Quad(0.63f, 0.42f, 0.99f, 0.42f, 0.99f, 0.48f, 0.63f, 0.48f, 0x1F5C96); // The bed's rail.
                Wheel(pen, 0.22f, 0.73f, 0.16f);
                Wheel(pen, 0.78f, 0.73f, 0.16f);
                break;
            case VehicleCategory.Van:
                pen.Quad(0.20f, 0.14f, 0.99f, 0.14f, 0.99f, 0.50f, 0.08f, 0.50f, 0xF2F4F7);
                pen.Quad(0.22f, 0.20f, 0.36f, 0.20f, 0.36f, 0.44f, 0.12f, 0.44f, Glass);
                pen.Quad(0.01f, 0.50f, 0.99f, 0.50f, 0.99f, 0.74f, 0.01f, 0.74f, 0xC7CFD9);
                pen.Quad(0.42f, 0.20f, 0.43f, 0.20f, 0.43f, 0.70f, 0.42f, 0.70f, Hub); // The sliding door.
                pen.Quad(0.66f, 0.20f, 0.67f, 0.20f, 0.67f, 0.70f, 0.66f, 0.70f, Hub);
                Wheel(pen, 0.20f, 0.76f, 0.13f);
                Wheel(pen, 0.78f, 0.76f, 0.13f);
                break;
            case VehicleCategory.Truck:
                pen.Quad(0.34f, 0.12f, 0.99f, 0.12f, 0.99f, 0.64f, 0.34f, 0.64f, 0xD5DDE6);
                pen.Quad(0.34f, 0.52f, 0.99f, 0.52f, 0.99f, 0.64f, 0.34f, 0.64f, 0xA9B4C0);
                pen.Quad(0.05f, 0.24f, 0.30f, 0.24f, 0.30f, 0.72f, 0.01f, 0.72f, 0xF5A623);
                pen.Quad(0.08f, 0.30f, 0.24f, 0.30f, 0.24f, 0.46f, 0.06f, 0.46f, Glass);
                pen.Quad(0.28f, 0.66f, 0.99f, 0.66f, 0.99f, 0.73f, 0.28f, 0.73f, Frame);
                Wheel(pen, 0.17f, 0.77f, 0.13f);
                Wheel(pen, 0.62f, 0.77f, 0.13f);
                Wheel(pen, 0.86f, 0.77f, 0.13f);
                break;
            case VehicleCategory.Tractor:
                pen.Quad(0.10f, 0.08f, 0.50f, 0.08f, 0.50f, 0.68f, 0.03f, 0.68f, 0x3FA66B);
                pen.Quad(0.14f, 0.20f, 0.34f, 0.20f, 0.34f, 0.40f, 0.09f, 0.40f, Glass);
                pen.Quad(0.03f, 0.56f, 0.50f, 0.56f, 0.50f, 0.72f, 0.02f, 0.72f, 0x2B7A4D);
                pen.Quad(0.50f, 0.62f, 0.98f, 0.62f, 0.98f, 0.70f, 0.50f, 0.70f, Frame);
                pen.Quad(0.62f, 0.54f, 0.90f, 0.54f, 0.94f, 0.61f, 0.58f, 0.61f, Hub); // The fifth wheel.
                Wheel(pen, 0.22f, 0.77f, 0.14f);
                Wheel(pen, 0.78f, 0.77f, 0.14f);
                break;
            case VehicleCategory.Cycle:
                pen.Ellipse(0.23f, 0.68f, 0.20f, 0.20f, Tire);
                pen.Ellipse(0.23f, 0.68f, 0.15f, 0.15f, Hub);
                pen.Ellipse(0.77f, 0.68f, 0.20f, 0.20f, Tire);
                pen.Ellipse(0.77f, 0.68f, 0.15f, 0.15f, Hub);
                pen.Line(0.23f, 0.68f, 0.33f, 0.28f, 0.05f, Frame); // Fork.
                pen.Line(0.32f, 0.38f, 0.50f, 0.70f, 0.06f, CycleFrame);
                pen.Line(0.32f, 0.36f, 0.62f, 0.38f, 0.05f, CycleFrame);
                pen.Line(0.50f, 0.70f, 0.64f, 0.28f, 0.05f, CycleFrame);
                pen.Line(0.50f, 0.70f, 0.77f, 0.68f, 0.04f, CycleFrame);
                pen.Line(0.62f, 0.40f, 0.77f, 0.68f, 0.04f, CycleFrame);
                pen.Line(0.55f, 0.27f, 0.72f, 0.27f, 0.06f, Frame); // Saddle.
                pen.Line(0.20f, 0.26f, 0.36f, 0.26f, 0.05f, Frame); // Bar.
                break;
            case VehicleCategory.Motorcycle: // Fat tires, an engine between them, a tank and a tail.
                pen.Line(0.50f, 0.62f, 0.80f, 0.70f, 0.07f, Frame); // Swingarm.
                Wheel(pen, 0.19f, 0.71f, 0.19f);
                Wheel(pen, 0.81f, 0.71f, 0.19f);
                pen.Line(0.19f, 0.71f, 0.34f, 0.27f, 0.06f, Hub); // Fork.
                pen.Quad(0.35f, 0.48f, 0.62f, 0.48f, 0.60f, 0.76f, 0.39f, 0.76f, Frame); // Engine.
                pen.Quad(0.30f, 0.30f, 0.56f, 0.27f, 0.62f, 0.48f, 0.33f, 0.50f, MotorcycleBody); // Tank.
                pen.Quad(0.56f, 0.36f, 0.97f, 0.24f, 0.95f, 0.33f, 0.62f, 0.48f, MotorcycleBody); // Tail.
                pen.Line(0.56f, 0.34f, 0.80f, 0.28f, 0.06f, Tire); // Saddle.
                pen.Line(0.26f, 0.22f, 0.42f, 0.24f, 0.06f, Tire); // Bar.
                break;
            case VehicleCategory.Tracked: // A hull and a cab over a long belt.
                pen.Quad(0.10f, 0.14f, 0.44f, 0.14f, 0.44f, 0.42f, 0.04f, 0.42f, 0xF2B632);
                pen.Quad(0.13f, 0.19f, 0.36f, 0.19f, 0.36f, 0.37f, 0.10f, 0.37f, Glass);
                pen.Quad(0.03f, 0.40f, 0.97f, 0.40f, 0.97f, 0.56f, 0.03f, 0.56f, 0xD79A1E);
                pen.Ellipse(0.17f, 0.69f, 0.16f, 0.16f, Tire);
                pen.Ellipse(0.83f, 0.69f, 0.16f, 0.16f, Tire);
                pen.Quad(0.17f, 0.53f, 0.83f, 0.53f, 0.83f, 0.85f, 0.17f, 0.85f, Tire);
                pen.Ellipse(0.17f, 0.69f, 0.09f, 0.09f, Hub);
                pen.Ellipse(0.39f, 0.73f, 0.07f, 0.07f, Hub);
                pen.Ellipse(0.61f, 0.73f, 0.07f, 0.07f, Hub);
                pen.Ellipse(0.83f, 0.69f, 0.09f, 0.09f, Hub);
                break;
            case VehicleCategory.Articulated: // A cab and a hood behind a low frame, on large wheels.
                pen.Quad(0.40f, 0.06f, 0.66f, 0.06f, 0.66f, 0.46f, 0.38f, 0.46f, 0xF2B632);
                pen.Quad(0.43f, 0.11f, 0.62f, 0.11f, 0.62f, 0.40f, 0.42f, 0.40f, Glass);
                pen.Quad(0.64f, 0.30f, 0.97f, 0.34f, 0.99f, 0.62f, 0.40f, 0.62f, 0xD79A1E);
                pen.Quad(0.20f, 0.30f, 0.32f, 0.30f, 0.36f, 0.64f, 0.08f, 0.64f, 0xF2B632);
                pen.Line(0.30f, 0.62f, 0.50f, 0.62f, 0.08f, Frame); // The hinge.
                Wheel(pen, 0.23f, 0.70f, 0.20f);
                Wheel(pen, 0.77f, 0.70f, 0.20f);
                break;
            default:
                pen.Quad(0.22f, 0.32f, 0.99f, 0.32f, 0.99f, 0.62f, 0.22f, 0.62f, 0xB98246);
                pen.Quad(0.22f, 0.32f, 0.99f, 0.32f, 0.99f, 0.39f, 0.22f, 0.39f, 0xD9A566);
                pen.Line(0.03f, 0.66f, 0.30f, 0.60f, 0.06f, Frame); // Drawbar.
                pen.Ellipse(0.04f, 0.65f, 0.04f, 0.04f, Hub);
                Wheel(pen, 0.64f, 0.72f, 0.16f);
                break;
        }

        ImGui.Dummy(new Vector2(size, lineHeight));
        ImGui.SameLine(0f, UiTheme.Scaled(TextGap));
    }

    private static void Wheel(in CargoIcon.Pen pen, float x, float y, float radius)
    {
        pen.Ellipse(x, y, radius, radius, Tire);
        pen.Ellipse(x, y, radius * 0.45f, radius * 0.45f, Hub);
    }
}

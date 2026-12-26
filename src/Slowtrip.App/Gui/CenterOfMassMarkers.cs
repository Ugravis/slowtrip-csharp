using System.Numerics;
using Hexa.NET.ImGui;
using Slowtrip.Render;
using Slowtrip.Render.Props;
using Slowtrip.Vehicles.Display;
using Slowtrip.Vehicles.Simulation;

namespace Slowtrip.App.Gui;

/// <summary>Centre of mass of the vehicles near: a flat disc seen through every part, behind the panels, as large as a ball there would look. Allocation-free.</summary>
public static class CenterOfMassMarkers
{
    private const float CycleRadius = 0.025f; // m: the usual one hides half of a bicycle.
    private const float FadeFrom = 40f; // m from the camera...
    private const float FadeTo = 60f; // ...where it is gone.

    public static void Draw(in Camera camera, ReadOnlySpan<Vehicle> vehicles, float alpha)
    {
        var draw = ImGui.GetBackgroundDrawList();
        var display = ImGui.GetIO().DisplaySize;
        var perMeter = display.Y * 0.5f / MathF.Tan(camera.FovY * 0.5f); // Points per metre, 1 m ahead.
        foreach (var vehicle in vehicles)
        {
            var point = vehicle.InterpolatePoint(vehicle.CenterOfMass, alpha);
            var distance = Vector3.Distance(point, camera.Position);
            var opacity = Math.Clamp((FadeTo - distance) / (FadeTo - FadeFrom), 0f, 1f);
            if (opacity > 0f && camera.Project(point, display, out var at))
            {
                draw.AddCircleFilled(at, (vehicle.IsCycle ? CycleRadius : VehicleBlueprint.CenterOfMassRadius) * perMeter / distance, ImGui.GetColorU32(new Vector4(MannequinMesh.DefaultColor, opacity)), 32);
            }
        }
    }
}

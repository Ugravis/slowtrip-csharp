using System.Numerics;
using Slowtrip.Vehicles.Simulation;

namespace Slowtrip.Render.Vehicles;

/// <summary>How the tire of a two-wheeler gives on the ground, as shown: soft, a good deal more than it really does, or it would hardly be seen.</summary>
/// <param name="Ground">A point of the ground under it, world space.</param>
/// <param name="Normal">Of the ground.</param>
/// <param name="Depth">How far it is squashed, m; 0 off the ground.</param>
/// <remarks>The default one is that of a tire never shown on the ground.</remarks>
internal readonly record struct TireSquash(Vector3 Ground, Vector3 Normal, float Depth)
{
    private const float Flat = 0.68f; // Of the height of the sidewall: how far it is squashed at the lowest pressure.
    private const float Touching = 0.004f; // m of real squash from which all of it shows: it comes in as the tire lands.
    private const float Bulge = 0.9f; // How much wider each side gets, for its depth...
    private const float BulgeHeight = 3f; // ...up to this many depths over the ground.

    /// <summary>What is added to the real squash of wheel <paramref name="i"/> of a two-wheeler, m: its hub is shown that much lower.</summary>
    public static float Extra(Vehicle vehicle, int i)
    {
        ref readonly var w = ref vehicle.Wheels[i];
        var wheel = vehicle.Definition.Axles[i / 2].Wheel;
        var left = MathF.Max(((wheel.Radius - wheel.RimFlangeRadius) * Flat) - w.TireDeflection, 0f);
        return w.InContact ? left * vehicle.Definition.Tire.Pressure.Softness(vehicle.TirePressure) * MathF.Min(w.TireDeflection / Touching, 1f) : 0f;
    }

    /// <summary>How much lower the whole two-wheeler is shown, m: the mean of both.</summary>
    public static float Lowered(Vehicle vehicle) => (Extra(vehicle, 0) + Extra(vehicle, 2)) * 0.5f;

    public static TireSquash Of(Vehicle vehicle, int i)
    {
        ref readonly var w = ref vehicle.Wheels[i];
        return w.InContact && !w.OnEdge && !vehicle.Fallen ? new TireSquash(w.ContactPoint, w.ContactNormal, w.TireDeflection + Extra(vehicle, i)) : new TireSquash(default, Vector3.UnitY, 0f);
    }

    /// <summary>Where a point of the round tire goes: up to the ground if it is under it, and outwards close to it.</summary>
    /// <param name="across">Its distance from the middle of the tread, m, to the right.</param>
    /// <param name="right">Unit axis of the wheel.</param>
    public Vector3 Shape(Vector3 point, float across, Vector3 right)
    {
        if (Depth <= 0f)
        {
            return point;
        }

        var over = Vector3.Dot(point - Ground, Normal);
        var near = Math.Clamp(1f - (over / (BulgeHeight * Depth)), 0f, 1f);
        point += right * (MathF.CopySign(MathF.Min(MathF.Abs(across) * 40f, 1f), across) * Bulge * Depth * near);
        return over < 0f ? point - (Normal * over) : point;
    }
}

using Slowtrip.Sim.Terrain;
using Slowtrip.Vehicles.Definitions;

namespace Slowtrip.Vehicles.Simulation;

/// <summary>Per-step inputs of <see cref="TireModel"/>, in the contact frame.</summary>
public struct TireInput
{
    public float Load;

    /// <summary>Ground velocity of the contact point along the wheel's heading, m/s.</summary>
    public float ForwardVelocity;

    /// <summary>Ground velocity of the contact point to the wheel's right, m/s.</summary>
    public float SideVelocity;

    public float DriveTorque;

    /// <summary>Brake torque available (service + parking), N·m, opposing spin.</summary>
    public float BrakeTorque;

    /// <summary>Spin inertia, reflected driveline included.</summary>
    public float Inertia;

    public float Radius;

    /// <summary>Share of the body's effective mass sideways at this contact, kg.</summary>
    public float SideMass;

    /// <summary>
    /// Most the contact patch damps at rest, N·s/m; 0 for no limit. A light trailer under a heavy load: damping made for the load
    /// alone would throw the trailer from side to side at each step.
    /// </summary>
    public float MostPatchDamping;

    /// <summary>Friction sideways, as a share of that lengthways: 1 but for the belts of a turning tracked vehicle.</summary>
    public float SideGrip;
}

/// <summary>A tire's grip coefficients at its current pressure on one kind of ground (see <see cref="TirePressure"/>).</summary>
public readonly struct TireGrip
{
    public float Friction { get; init; }

    public float LongitudinalStiffness { get; init; }

    public float LateralStiffness { get; init; }

    public float RollingResistance { get; init; }

    public static TireGrip At(TireDefinition tire, float pressure, SurfaceKind surface) => new()
    {
        Friction = tire.Friction * TirePressure.GripFactor(tire, pressure, surface),
        LongitudinalStiffness = tire.LongitudinalStiffness,
        LateralStiffness = tire.LateralStiffness * TirePressure.LateralFactor(tire, pressure),
        RollingResistance = tire.RollingResistance * TirePressure.RollingFactor(tire, pressure, surface),
    };
}

/// <summary>
/// Slip-based tire with a contact-patch spring at low speed.
/// <list type="bullet">
/// <item>Rolling: forces proportional to slip ratio and slip angle, capped by a friction circle
/// along the combined slip direction.</item>
/// <item>Slow or parked: the patch behaves as a stiff damped spring (static friction), so a braked
/// vehicle holds on a slope instead of creeping.</item>
/// <item>Wheel spin is integrated implicitly against the slip force, by <see cref="Driveline.Solve"/>
/// (wheels coupled by the driveline): stable at any step size.</item>
/// </list>
/// Pure arithmetic: allocation-free.
/// </summary>
public static class TireModel
{
    private const float ReferenceSpeed = 2f; // Below it slip is measured against this speed: no singularity at rest.
    private const float StaticBelow = 0.3f; // Patch spring only.
    private const float SlipAbove = 2f; // Slip model only.
    private const float PatchStiffnessPerNewton = 40f; // N/m per N of load: saturates after ~2 cm.
    private const float PatchDampingRatio = 0.7f;
    private const float Gravity = 9.81f;
    private const float BearingDrag = 5f; // N·m, wheel in the air.

    /// <summary>
    /// Spin terms of a wheel on the ground for the coming step; <see cref="Driveline.Solve"/> turns
    /// them into its spin. <paramref name="input"/>'s drive torque is not used: the driveline sets it.
    /// </summary>
    public static WheelSpin GroundSpin(in WheelState wheel, in TireInput input, in TireGrip tire) => new()
    {
        Omega0 = wheel.AngularVelocity,
        Inertia = input.Inertia,
        Radius = input.Radius,
        Stiffness = tire.LongitudinalStiffness * input.Load / MathF.Max(MathF.Abs(input.ForwardVelocity), ReferenceSpeed),
        ForwardVelocity = input.ForwardVelocity,
        Limit = tire.Friction * input.Load,
        Resist = input.BrakeTorque + (tire.RollingResistance * input.Load * input.Radius),
    };

    /// <summary>Spin terms of a wheel in the air: drive and brakes only.</summary>
    public static WheelSpin AirSpin(in WheelState wheel, float brakeTorque, float inertia) => new()
    {
        Omega0 = wheel.AngularVelocity,
        Inertia = inertia,
        Radius = 1f,
        Resist = brakeTorque + BearingDrag,
    };

    /// <summary>
    /// Updates the wheel's spin and patch state; returns the forces on the chassis at the contact.
    /// <paramref name="omega"/> and <paramref name="longitudinalForce"/>: spin and slip force solved
    /// by the driveline (<see cref="WheelSpin.Force"/>); <paramref name="input"/>'s drive torque is the
    /// torque the driveline delivered to this wheel.
    /// </summary>
    public static void Solve(ref WheelState wheel, in TireInput input, in TireGrip tire, float omega, float longitudinalForce, float dt, out float forceX, out float forceY)
    {
        var load = input.Load;
        var vx = input.ForwardVelocity;
        var vy = input.SideVelocity;
        var limit = tire.Friction * load;
        var patchK = PatchStiffnessPerNewton * load;
        var patchC = 2f * PatchDampingRatio * MathF.Sqrt(patchK * load / Gravity);
        patchC = input.MostPatchDamping > 0f ? MathF.Min(patchC, input.MostPatchDamping) : patchC;
        var speed = MathF.Sqrt((vx * vx) + (vy * vy));
        var blend = Math.Clamp((speed - StaticBelow) / (SlipAbove - StaticBelow), 0f, 1f);
        var fx = longitudinalForce;

        // Braked to a standstill: the patch spring holds, up to what the brakes and the tire can take.
        var locked = omega == 0f && input.BrakeTorque > 0f;
        if (locked && blend < 1f)
        {
            wheel.DeflectionX += vx * dt;
            var hold = MathF.Min(limit, (input.BrakeTorque + MathF.Abs(input.DriveTorque)) / input.Radius);
            var fs = Patch(ref wheel.DeflectionX, vx, patchK, patchC, hold);
            fx = Lerp(fs, fx, blend);
        }
        else
        {
            wheel.DeflectionX = 0f;
        }

        // Lateral: slip angle, capped so one step cannot reverse the side velocity.
        var slipAngle = MathF.Atan2(vy, MathF.Max(MathF.Abs(vx), ReferenceSpeed));
        var fy = -tire.LateralStiffness * load * slipAngle;
        var stop = MathF.Abs(vy) * input.SideMass / dt;
        fy = Math.Clamp(fy, -stop, stop);
        var sideLimit = limit * input.SideGrip;
        fy = input.SideGrip < 1f ? Math.Clamp(fy, -sideLimit, sideLimit) : fy;
        if (blend < 1f)
        {
            wheel.DeflectionY += vy * dt;
            var fs = Patch(ref wheel.DeflectionY, vy, patchK, patchC, sideLimit);
            fy = Lerp(fs, fy, blend);
        }
        else
        {
            wheel.DeflectionY = 0f;
        }

        // Friction circle: a sliding tire pushes against its slip direction, so a locked or spinning
        // wheel keeps side grip in proportion to its side slip instead of losing it all.
        var total = MathF.Sqrt((fx * fx) + (fy * fy));
        if (total > limit)
        {
            var scale = limit / total;
            fx *= scale;
            fy *= scale;
            wheel.DeflectionY = Math.Clamp(wheel.DeflectionY, -MathF.Abs(fy) / patchK, MathF.Abs(fy) / patchK);
        }

        wheel.AngularVelocity = omega;
        wheel.SlipVelocity = (omega * input.Radius) - vx;
        forceX = fx;
        forceY = fy;
    }

    /// <summary>Wheel in the air: takes the spin the driveline solved, no patch, no slip.</summary>
    public static void SpinFree(ref WheelState wheel, float omega)
    {
        wheel.AngularVelocity = omega;
        wheel.DeflectionX = 0f;
        wheel.DeflectionY = 0f;
        wheel.SlipVelocity = 0f;
    }

    /// <summary>Opposing torque: slows the spin, never reverses it.</summary>
    internal static float ApplyResistance(float omega, float decrease) =>
        MathF.Abs(omega) <= decrease ? 0f : omega - MathF.CopySign(decrease, omega);

    /// <summary>Damped spring on the patch deflection; slides (deflection clamped) past <paramref name="limit"/>.</summary>
    private static float Patch(ref float deflection, float velocity, float stiffness, float damping, float limit)
    {
        var force = (-stiffness * deflection) - (damping * velocity);
        if (MathF.Abs(force) > limit)
        {
            force = MathF.CopySign(limit, force);
            deflection = Math.Clamp(deflection, -limit / stiffness, limit / stiffness);
        }

        return force;
    }

    private static float Lerp(float a, float b, float t) => a + ((b - a) * t);
}
